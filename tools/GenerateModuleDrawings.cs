using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using ElymsPet;

internal static class GenerateModuleDrawings
{
    private static int Main(string[] args)
    {
        if(args.Length<3||args.Length>5)throw new ArgumentException("Expected topic ID, report directory, concurrency, optional module IDs and optional review focus.");
        int workers=int.Parse(args[2]);
        if(workers<1||workers>6)throw new ArgumentOutOfRangeException("workers");
        var book=ArchiveStore.Load();
        var slot=ArchiveStore.Active(book);
        var graph=slot.DomainGraphs.Single(g=>g.Id==args[0]);
        var map=RepositoryArchitecture.Build(graph);
        if(map==null)throw new InvalidDataException("该专题没有有效模块树。");
        var complete=ModuleDrawingModel.Create(Storage.Load());
        string directory=Path.GetFullPath(args[1]);
        Directory.CreateDirectory(directory);
        var reports=new ConcurrentDictionary<string,string>();
        var modules=map.Modules.Where(m=>args.Length==3||args[3].Split(',').Contains(m.Id)).ToList();
        if(modules.Count==0||args.Length>=4&&modules.Count!=args[3].Split(',').Distinct().Count())throw new ArgumentException("Unknown module ID.");
        if(args.Length==5&&modules.Count!=1)throw new ArgumentException("Review focus requires a single module.");
        Parallel.ForEach(modules,new ParallelOptions{MaxDegreeOfParallelism=workers},module=>{
            try
            {
                var drawing=new ModuleDrawing(Storage.Folder,slot.Id,graph,map,module);
                var result=args.Length==5?drawing.Generate(complete,args[4]):drawing.Load()??drawing.Generate(complete);
                string file=Path.Combine(directory,ArchiveCloudCodec.Hash(System.Text.Encoding.UTF8.GetBytes(module.Id))+".html");
                ModuleDrawingHtml.Write(file,drawing,result);
                reports[module.Id]=result.Plan.Kind;
                Console.WriteLine("{0} {1}",module.Id,result.Plan.Kind);
            }
            catch(Exception error)
            {
                reports[module.Id]="failed";
                Console.WriteLine("{0} FAILED {1}: {2}",module.Id,error.GetType().Name,ChatText.Clip(error.Message,160));
            }
        });
        int skipped=reports.Values.Count(kind=>kind=="skip");
        int failed=reports.Values.Count(kind=>kind=="failed");
        var html=new StringBuilder("<!doctype html><html lang=zh-CN><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><title>模块关系图</title>");
        html.Append("<style>body{font:16px/1.55 system-ui;color:#183b34;background:#f8faf8;max-width:950px;margin:2rem auto;padding:0 1rem}h1{line-height:1.25}ul{list-style:none;padding:0;border-top:1px solid #c4d8cb}li{display:flex;justify-content:space-between;gap:12px;align-items:baseline;border-bottom:1px solid #d6e3db;padding:.65rem 0}li small{white-space:nowrap;color:#456558}a{color:#195942;text-underline-offset:3px}</style><h1>");
        html.Append(WebUtility.HtmlEncode(graph.Title)).Append("</h1><p>")
            .Append(modules.Count).Append(" 个模块 · ").Append(modules.Count-skipped-failed)
            .Append(" 张关系图 · ").Append(skipped).Append(" 个模块有跳过理由");
        if(failed>0)html.Append(" · ").Append(failed).Append(" 个模块生成失败");
        html.Append("</p>");
        foreach(var repository in modules.GroupBy(m=>m.Repository))
        {
            html.Append("<h2>").Append(WebUtility.HtmlEncode(repository.Key)).Append("</h2><ul>");
            foreach(var module in repository.OrderBy(m=>RepositoryArchitecture.PathLabel(map,m.Id),StringComparer.Ordinal))
            {
                string title=WebUtility.HtmlEncode(RepositoryArchitecture.PathLabel(map,module.Id));
                string file=ArchiveCloudCodec.Hash(Encoding.UTF8.GetBytes(module.Id))+".html";
                string kind=reports[module.Id];
                html.Append("<li>");
                if(kind=="failed")html.Append(title);
                else html.Append("<a href=\"").Append(file).Append("\">").Append(title).Append("</a>");
                string label;
                switch(kind)
                {
                    case "flowchart": label="流程图"; break;
                    case "sequenceDiagram": label="时序图"; break;
                    case "stateDiagram-v2": label="状态图"; break;
                    case "skip": label="阅读建议"; break;
                    default: label="生成失败"; break;
                }
                html.Append("<small>").Append(label).Append("</small></li>");
            }
            html.Append("</ul>");
        }
        File.WriteAllText(Path.Combine(directory,"index.html"),html.Append("</html>").ToString(),new UTF8Encoding(false));
        return reports.Values.Any(v=>v=="failed")?1:0;
    }
}
