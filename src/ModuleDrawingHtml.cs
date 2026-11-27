using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;

namespace ElymsPet
{
    public static class ModuleDrawingHtml
    {
        private static readonly object gate=new object();
        private static void Asset(string directory,string resource)
        {
            string path=Path.Combine(directory,resource);
            if(File.Exists(path))return;
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                using(var input=typeof(ModuleDrawingHtml).Assembly.GetManifestResourceStream(resource))
                using(var output=File.Create(temp))input.CopyTo(output);
                try { File.Move(temp,path); } catch(IOException) { if(!File.Exists(path))throw; }
            }
            finally { if(File.Exists(temp))File.Delete(temp); }
        }
        public static void Write(string path,ModuleDrawing drawing,ModuleDrawingResult result)
        {
            Write(path,drawing,result,false);
        }
        public static void Write(string path,ModuleDrawing drawing,ModuleDrawingResult result,bool embedded)
        {
            string directory=Path.GetDirectoryName(Path.GetFullPath(path));
            Directory.CreateDirectory(directory);
            Func<string,string> escape=WebUtility.HtmlEncode;
            var html=new StringBuilder("<!doctype html><html lang='zh-CN'><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; connect-src 'none'\"><title>");
            html.Append(escape(drawing.Title)).Append("</title><style>body{max-width:1160px;margin:2rem auto;padding:0 1rem;color:#183b34;font:16px/1.6 system-ui}#canvas{overflow:auto;background:#f5faf7}svg{min-width:min(100%,650px)}#natural:checked~#canvas svg{max-width:none!important;width:var(--diagram-width)!important;height:auto!important}h1{margin-bottom:.3em}#canvas{padding:12px 0}details{margin:.6rem 0}summary{cursor:pointer}pre{white-space:pre-wrap}li{margin:.5rem 0}body.embedded{margin:.4rem auto}body.embedded #canvas{text-align:center}body.embedded #canvas svg{display:block;margin:auto;min-width:0;width:min(100%,var(--diagram-width))!important;max-height:calc(100vh - 74px)}body.embedded #natural:checked~#canvas svg{max-height:none}body.embedded #canvas.interactive{position:relative;overflow:hidden;padding:0;touch-action:none;user-select:none;cursor:grab}body.embedded #canvas.interactive:active{cursor:grabbing}body.embedded #canvas.expanded{position:fixed;inset:0;z-index:1;width:100vw!important;height:100vh!important}#reset-view{margin:0 .5rem}</style>");
            if(embedded)html.Append("<body class=embedded>");
            else html.Append("<h1>").Append(escape(drawing.Title)).Append("</h1><p>").Append(escape(result.Plan.Kind=="skip"?"本模块无需绘图":"绘图方案 · "+result.Plan.Kind)).Append("</p><p>").Append(escape(result.Plan.Focus)).Append("</p>");
            if(result.Plan.Kind=="skip")html.Append("<p>").Append(escape(result.Plan.Reason)).Append("</p>");
            if(result.Plan.Kind!="skip")
            {
                lock(gate){Asset(directory,"mermaid-11.4.0.min.js");Asset(directory,"Mermaid-LICENSE.txt");}
                html.Append("<input type=checkbox id=natural><label for=natural> 原始尺寸</label>");
                if(embedded)html.Append("<button type=button id=reset-view>复位</button><small>双击全屏 · Ctrl + 滚轮缩放 · 拖动平移</small>");
                html.Append("<div id=canvas aria-live=polite>正在绘制…</div><details><summary>选图理由</summary>");
                if(embedded)html.Append("<p>").Append(escape(result.Plan.Focus)).Append("</p>");
                html.Append("<p>").Append(escape(result.Plan.Reason)).Append("</p></details><details><summary>Mermaid 源码</summary><pre id=source>").Append(escape(ModuleDrawing.Mermaid(result))).Append("</pre></details><details><summary>模型采用的资料</summary><ul>");
                foreach(var n in result.Nodes)html.Append("<li>").Append(escape(n.Label+" ← "+n.Ref+" · "+drawing.Reference(n.Ref))).Append("</li>");
                foreach(var e in result.Edges)html.Append("<li>").Append(escape(result.Nodes.First(n=>n.Id==e.From).Label+" → "+result.Nodes.First(n=>n.Id==e.To).Label+" · "+e.Label+" ["+e.Ref+"] "+e.Basis)).Append("</li>");
                html.Append("</ul></details><script src='mermaid-11.4.0.min.js'></script><script>");
                if(embedded)
                {
                    using(var reader=new StreamReader(typeof(ModuleDrawingHtml).Assembly.GetManifestResourceStream("mermaid-viewport.js")))
                    {
                        html.AppendLine(reader.ReadToEnd());
                    }
                }
                html.Append("(async()=>{const c=document.getElementById('canvas');try{mermaid.initialize({startOnLoad:false,securityLevel:'strict',theme:'forest',flowchart:{htmlLabels:false}});const r=await mermaid.render('moduleSvg',document.getElementById('source').textContent);c.innerHTML=r.svg;const svg=c.querySelector('svg');c.style.setProperty('--diagram-width',svg.viewBox.baseVal.width+'px');if(document.body.classList.contains('embedded'))enableDiagramGestures(c,svg);c.dataset.rendered='yes'}catch(e){c.textContent='绘图失败，请展开 Mermaid 源码查看。';c.dataset.rendered='error'}})()</script>");
            }
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temp,html.Append("</html>").ToString(),new UTF8Encoding(false));
                lock(gate){if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}
            }
            finally {if(File.Exists(temp))File.Delete(temp);}
        }
    }
}
