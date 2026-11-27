using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace CodeVisualization
{
    [DataContract]
    public sealed class RelationReport
    {
        [DataMember(Name = "schemaVersion")] public int SchemaVersion = 1;
        [DataMember(Name = "tool")] public ToolInfo Tool = new ToolInfo();
        [DataMember(Name = "source")] public SourceInfo Source = new SourceInfo();
        [DataMember(Name = "scope")] public ScopeInfo Scope = new ScopeInfo();
        [DataMember(Name = "nodes")] public List<GraphNode> Nodes = new List<GraphNode>();
        [DataMember(Name = "edges")] public List<GraphEdge> Edges = new List<GraphEdge>();
        [DataMember(Name = "diagnostics")] public ReportDiagnostics Diagnostics = new ReportDiagnostics();
    }

    [DataContract]
    public sealed class ToolInfo
    {
        [DataMember(Name = "name")] public string Name = "Roslyn semantic model";
        [DataMember(Name = "version")] public string Version = "2.10.0";
    }

    [DataContract]
    public sealed class SourceInfo
    {
        [DataMember(Name = "path")] public string Path = "src/PetServices.cs";
        [DataMember(Name = "sha256")] public string Sha256;
    }

    [DataContract]
    public sealed class ScopeInfo
    {
        [DataMember(Name = "type")] public string Type = "ElymsPet.PetServices";
        [DataMember(Name = "member")] public string Member = ".ctor";
    }

    [DataContract]
    public sealed class GraphNode
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "label")] public string Label;
    }

    [DataContract]
    public sealed class GraphEdge
    {
        [DataMember(Name = "id")] public string Id;
        [DataMember(Name = "from")] public string From;
        [DataMember(Name = "to")] public string To;
        [DataMember(Name = "kind")] public string Kind;
        [DataMember(Name = "path")] public string Path;
        [DataMember(Name = "line")] public int Line;
        [DataMember(Name = "endLine")] public int EndLine;
        [DataMember(Name = "expression")] public string Expression;
        [DataMember(Name = "parameter")] public string Parameter = "";
        [DataMember(Name = "scope")] public string Scope;
        [DataMember(Name = "isService")] public bool IsService;
        [DataMember(Name = "assignedMember")] public string AssignedMember = "";
        [DataMember(Name = "constructor")] public string Constructor = "";
        [DataMember(Name = "arguments")] public List<ArgumentInfo> Arguments = new List<ArgumentInfo>();
    }

    [DataContract]
    public sealed class ArgumentInfo
    {
        [DataMember(Name = "parameter")] public string Parameter;
        [DataMember(Name = "parameterType")] public string ParameterType;
        [DataMember(Name = "expression")] public string Expression;
        [DataMember(Name = "symbolKind")] public string SymbolKind;
        [DataMember(Name = "symbol")] public string Symbol;
    }

    [DataContract]
    public sealed class ReportDiagnostics
    {
        [DataMember(Name = "errorCount")] public int ErrorCount;
        [DataMember(Name = "warningCount")] public int WarningCount;
        [DataMember(Name = "deferredCreationsExcluded")] public int DeferredCreationsExcluded;
        [DataMember(Name = "sourceFileCount")] public int SourceFileCount;
        [DataMember(Name = "referenceCount")] public int ReferenceCount;
        [DataMember(Name = "serviceCreationCount")] public int ServiceCreationCount;
        [DataMember(Name = "immediateCreationCount")] public int ImmediateCreationCount;
        [DataMember(Name = "messages")] public List<string> Messages = new List<string>();
    }

    public static class ExtractRelations
    {
        public static int Main(string[] arguments)
        {
            if (arguments.Length != 3)
            {
                Console.Error.WriteLine("Expected repository root, reference manifest and JSON output path.");
                return 2;
            }

            try
            {
                RelationReport report = Extract(arguments[0], arguments[1]);
                string output = Path.GetFullPath(arguments[2]);
                Directory.CreateDirectory(Path.GetDirectoryName(output));
                string temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    using (FileStream stream = File.Create(temporary))
                    {
                        new DataContractJsonSerializer(typeof(RelationReport)).WriteObject(stream, report);
                    }
                    if (File.Exists(output))
                    {
                        File.Replace(temporary, output, null);
                    }
                    else
                    {
                        File.Move(temporary, output);
                    }
                }
                finally
                {
                    if (File.Exists(temporary))
                    {
                        File.Delete(temporary);
                    }
                }
                Console.WriteLine("Resolved {0} immediate creations, {1} service creations, {2} supplied dependencies.",
                    report.Diagnostics.ImmediateCreationCount, report.Diagnostics.ServiceCreationCount,
                    report.Edges.Count(edge => edge.Kind == "supplies"));
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static RelationReport Extract(string repository, string referenceManifest)
        {
            string root = Path.GetFullPath(repository);
            string inputPath = Path.Combine(root, "src", "PetServices.cs");
            string[] files = Directory.GetFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);
            var trees = new List<SyntaxTree>();
            byte[] inputBytes = null;
            foreach (string file in files)
            {
                byte[] bytes = File.ReadAllBytes(file);
                if (String.Equals(file, inputPath, StringComparison.OrdinalIgnoreCase))
                {
                    inputBytes = bytes;
                }
                using (var stream = new MemoryStream(bytes, false))
                {
                    SourceText source = SourceText.From(stream, Encoding.UTF8);
                    trees.Add(CSharpSyntaxTree.ParseText(source,
                        new CSharpParseOptions(LanguageVersion.CSharp5), file));
                }
            }

            var references = new List<MetadataReference>();
            foreach (string reference in File.ReadAllLines(referenceManifest, Encoding.UTF8))
            {
                if (!String.IsNullOrWhiteSpace(reference))
                {
                    references.Add(MetadataReference.CreateFromFile(reference));
                }
            }
            CSharpCompilation compilation = CSharpCompilation.Create("CodeVisualizationInspection", trees,
                references, new CSharpCompilationOptions(OutputKind.WindowsApplication));
            var report = new RelationReport();
            report.Source.Sha256 = HashBytes(inputBytes);
            report.Diagnostics.SourceFileCount = files.Length;
            report.Diagnostics.ReferenceCount = references.Count;
            List<Diagnostic> diagnostics = compilation.GetDiagnostics().ToList();
            report.Diagnostics.ErrorCount = diagnostics.Count(item => item.Severity == DiagnosticSeverity.Error);
            report.Diagnostics.WarningCount = diagnostics.Count(item => item.Severity == DiagnosticSeverity.Warning);
            if (report.Diagnostics.ErrorCount > 0)
            {
                string errors = String.Join(Environment.NewLine, diagnostics
                    .Where(item => item.Severity == DiagnosticSeverity.Error).Select(item => item.ToString()));
                throw new InvalidOperationException("Semantic compilation failed:" + Environment.NewLine + errors);
            }

            SyntaxTree targetTree = trees.Single(tree => String.Equals(tree.FilePath, inputPath, StringComparison.OrdinalIgnoreCase));
            SemanticModel model = compilation.GetSemanticModel(targetTree);
            ConstructorDeclarationSyntax constructor = targetTree.GetRoot().DescendantNodes()
                .OfType<ConstructorDeclarationSyntax>().Single(node => node.Identifier.ValueText == "PetServices");
            IMethodSymbol constructorSymbol = model.GetDeclaredSymbol(constructor);
            string ownerId = constructorSymbol.ContainingType.ToDisplayString();
            var nodeIds = new HashSet<string>(StringComparer.Ordinal);
            AddNode(report, nodeIds, constructorSymbol.ContainingType);
            foreach (ObjectCreationExpressionSyntax creation in constructor.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
            {
                // These delegate bodies execute later, when a repository needs its demo value.
                if (creation.Ancestors().TakeWhile(node => node != constructor)
                    .Any(node => node is AnonymousFunctionExpressionSyntax))
                {
                    report.Diagnostics.DeferredCreationsExcluded++;
                    continue;
                }
                IMethodSymbol method = model.GetSymbolInfo(creation).Symbol as IMethodSymbol;
                if (method == null)
                {
                    throw new InvalidOperationException("Unresolved constructor at " + creation.GetLocation());
                }
                INamedTypeSymbol type = method.ContainingType;
                AddNode(report, nodeIds, type);
                GraphEdge edge = CreateEdge(report, ownerId, type.ToDisplayString(), "creates", creation, "constructor");
                edge.Constructor = method.ToDisplayString();
                AssignmentExpressionSyntax assignment = creation.Parent as AssignmentExpressionSyntax;
                if (assignment != null && assignment.Right == creation)
                {
                    ISymbol member = model.GetSymbolInfo(assignment.Left).Symbol;
                    edge.AssignedMember = member == null ? assignment.Left.ToString() : member.ToDisplayString();
                    IFieldSymbol field = member as IFieldSymbol;
                    edge.IsService = field != null && field.ContainingType.Equals(constructorSymbol.ContainingType);
                }
                foreach (ArgumentSyntax argument in creation.ArgumentList.Arguments)
                {
                    int index = creation.ArgumentList.Arguments.IndexOf(argument);
                    IParameterSymbol parameter = argument.NameColon == null
                        ? method.Parameters[Math.Min(index, method.Parameters.Length - 1)]
                        : method.Parameters.Single(item => item.Name == argument.NameColon.Name.Identifier.ValueText);
                    ISymbol argumentSymbol = model.GetSymbolInfo(argument.Expression).Symbol;
                    edge.Arguments.Add(new ArgumentInfo
                    {
                        Parameter = parameter.Name,
                        ParameterType = parameter.Type.ToDisplayString(),
                        Expression = argument.Expression.ToString(),
                        SymbolKind = argumentSymbol == null ? "expression" : argumentSymbol.Kind.ToString(),
                        Symbol = argumentSymbol == null ? "" : argumentSymbol.ToDisplayString()
                    });
                    INamedTypeSymbol dependency = SuppliedType(argument.Expression, model, constructorSymbol.ContainingType);
                    if (dependency == null)
                    {
                        continue;
                    }
                    AddNode(report, nodeIds, dependency);
                    string supplyScope = argument.Expression is ObjectCreationExpressionSyntax ? "nested-construction" : "argument";
                    if (argumentSymbol is IMethodSymbol)
                    {
                        supplyScope = "method-group";
                    }
                    GraphEdge supply = CreateEdge(report, type.ToDisplayString(), dependency.ToDisplayString(),
                        "supplies", argument, supplyScope);
                    supply.Parameter = parameter.Name;
                }
                report.Diagnostics.ImmediateCreationCount++;
                if (edge.IsService)
                {
                    report.Diagnostics.ServiceCreationCount++;
                }
            }
            report.Diagnostics.Messages.Add("Only the PetServices constructor is indexed. Repository<T> factory bodies are outside this scope.");
            report.Diagnostics.Messages.Add("Supplies edges describe arguments passed to constructors. Delegate bodies and runtime invocation are outside this scope.");
            report.Diagnostics.Messages.Add("Predicates, plugin reflection and post-construction assignments require a wider analysis.");
            return report;
        }

        private static INamedTypeSymbol SuppliedType(ExpressionSyntax expression, SemanticModel model, INamedTypeSymbol owner)
        {
            ObjectCreationExpressionSyntax creation = expression as ObjectCreationExpressionSyntax;
            if (creation != null)
            {
                return model.GetTypeInfo(creation).Type as INamedTypeSymbol;
            }
            ISymbol symbol = model.GetSymbolInfo(expression).Symbol;
            IFieldSymbol field = symbol as IFieldSymbol;
            if (field != null && field.ContainingType.Equals(owner))
            {
                return field.Type as INamedTypeSymbol;
            }
            MemberAccessExpressionSyntax member = expression as MemberAccessExpressionSyntax;
            if (symbol is IMethodSymbol && member != null)
            {
                field = model.GetSymbolInfo(member.Expression).Symbol as IFieldSymbol;
                if (field != null && field.ContainingType.Equals(owner))
                {
                    return field.Type as INamedTypeSymbol;
                }
            }
            return null;
        }

        private static GraphEdge CreateEdge(RelationReport report, string from, string to, string kind, SyntaxNode syntax, string scope)
        {
            FileLinePositionSpan location = syntax.GetLocation().GetLineSpan();
            var edge = new GraphEdge
            {
                Id = "roslyn-" + (report.Edges.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                From = from,
                To = to,
                Kind = kind,
                Path = report.Source.Path,
                Line = location.StartLinePosition.Line + 1,
                EndLine = location.EndLinePosition.Line + 1,
                Expression = syntax.ToString(),
                Scope = scope
            };
            report.Edges.Add(edge);
            return edge;
        }

        private static void AddNode(RelationReport report, HashSet<string> ids, INamedTypeSymbol type)
        {
            string id = type.ToDisplayString();
            if (ids.Add(id))
            {
                report.Nodes.Add(new GraphNode { Id = id, Label = type.Name });
            }
        }

        private static string HashBytes(byte[] bytes)
        {
            using (SHA256 algorithm = SHA256.Create())
            {
                return BitConverter.ToString(algorithm.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
            }
        }
    }
}
