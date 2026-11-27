using System;
using System.IO;
using System.Threading;

namespace ElymsPet
{
    internal static class ModuleDrawingTests
    {
        private static ChatOutcome Reply<T>(T value)
        {
            return new ChatOutcome { Ok=true,Text=GraphEditing.Json(value) };
        }
        private static void Check(bool value,string name)
        {
            if(!value)throw new Exception("Module drawing: "+name);
            Console.WriteLine("PASS module drawing: "+name);
        }
        internal static void Run(string root)
        {
            var graph=new DomainGraph { Id="test", Title="主题" };
            var module=new RepositoryModule { Id="mod",Title="缓存",Repository="repo",Summary="按 token 索引读缓存" };
            var map=new RepositoryMap();
            graph.Nodes.Add(new DomainNode{Id="a",Title="读取",Code="lookup(token)"});
            module.Nodes.Add("a");
            map.Modules.Add(module);
            var drawing=new ModuleDrawing(root,"slot",graph,map,module);
            var plan=new DrawingPlan {Kind="flowchart",Reason="解释索引读取",Focus="输入和缓存"};
            var data=new ModuleDrawingResult {
                Nodes=new[]{new DrawingNode{Id="query",Label="<读>",Ref="M"},new DrawingNode{Id="cache",Label="缓存",Ref="N1"}},
                Edges=new[]{new DrawingEdge{From="query",To="cache",Label="索引",Ref="M,N1",Basis="lookup(token)"}}
            };
            foreach(string kind in new[]{"flowchart","sequenceDiagram","stateDiagram-v2"})
            {
                int calls=0;
                plan.Kind=kind;
                var result=drawing.Generate(turns=>{
                    Check(turns[1].Content.Contains("lookup(token)"),"scoped evidence reaches each stage");
                    return ++calls==1?Reply(plan):Reply(data);
                });
                string code=ModuleDrawing.Mermaid(result);
                Check(calls==2 && code.StartsWith(kind,StringComparison.Ordinal)&&!code.Contains("<读>"),"two stages and encoded "+kind);
                Check(drawing.Load().Plan.Kind==kind,"saved result readable");
            }
            byte[] previous=File.ReadAllBytes(drawing.FilePath);
            int stage=0;
            data.Edges[0].Ref="outside";
            try
            {
                drawing.Generate(turns=>++stage==1?Reply(plan):Reply(data));
                throw new Exception("Invalid reference accepted.");
            }
            catch(InvalidDataException ex){Check(ex.Message.Contains("依据"),"rejected out-of-scope evidence");}
            Check(stage==3 && Convert.ToBase64String(previous)==Convert.ToBase64String(File.ReadAllBytes(drawing.FilePath)),"invalid correction preserves complete result");
            stage=0;
            data.Edges[0].Ref="N1";
            data.Edges[0].Basis="unrelated source excerpt";
            try
            {
                drawing.Generate(turns=>++stage==1?Reply(plan):Reply(data));
                throw new Exception("Unrelated excerpt accepted.");
            }
            catch(InvalidDataException ex)
            {
                Check(ex.Message.Contains("原文") && stage==3,"edge quote must occur in its own material");
            }
            stage=0;
            var repaired=drawing.Generate(turns=>{
                stage++;
                if(stage==1)return Reply(plan);
                if(stage==3)
                {
                    Check(turns[1].Content.Contains("@Q1 [N1] lookup(token)"),"repair offers only real source passages");
                    data.Edges[0].Basis="@Q1";
                }
                return Reply(data);
            });
            Check(repaired.Edges[0].Basis=="lookup(token)", "repair saves the selected original passage");
            using(var cancellation=new CancellationTokenSource())
            {
                stage=0;
                try
                {
                    NetworkCancellation.Run(cancellation.Token,()=>drawing.Generate(turns=>{stage++;cancellation.Cancel();return Reply(plan);}));
                    throw new Exception("Cancellation ignored.");
                }
                catch(OperationCanceledException){Check(cancellation.IsCancellationRequested,"explicit cancellation observed");}
                Check(stage==1,"cancellation after plan prevents drawing call");
            }
            stage=0;plan.Kind="skip";
            Check(drawing.Generate(turns=>{
                stage++;
                Check(turns[1].Content.Contains("只看缓存的命中条件"),"sample feedback reaches the planning request");
                return Reply(plan);
            },"只看缓存的命中条件").Plan.Kind=="skip"&&stage==1,"skip saves reason without a drawing call");
            try
            {
                drawing.Generate(turns=>new ChatOutcome{Ok=true,Text=GraphEditing.Json(plan),Truncated=true});
                throw new Exception("Truncation ignored.");
            }
            catch(InvalidDataException ex){Check(ex.Message.Contains("完整"),"rejected incomplete response");}
            module.Summary+="新版";
            Check(new ModuleDrawing(root,"slot",graph,map,module).Load()==null,"changed input invalidates module cache");
        }
    }
}
