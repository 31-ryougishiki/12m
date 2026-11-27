using System;
using System.Windows;
using System.Windows.Controls;

namespace ElymsPet
{
    public sealed partial class KnowledgeGraphPanel
    {
        private void OpenModuleDrawing(RepositoryModule module,Window owner)
        {
            if(module==null || graph==null || architecture==null)return;
            var drawing=new ModuleDrawing(Storage.Folder,archive.Slot.Id,graph,architecture,module);
            var dialog=new Window { Title="曳尔沐 · 模块关系图",Owner=owner,Width=1050,Height=780,
                MaxHeight=SystemParameters.WorkArea.Height,MaxWidth=SystemParameters.WorkArea.Width,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=Theme.Brush("#F5FAF8") };
            var statusText=Text("",14,"#365C52");
            ModuleDrawingResult current=null;
            var scope=new WorkScope(new DispatcherWorkScheduler(dialog.Dispatcher),message=>statusText.Text=message,true);
            var controls=new WrapPanel();
            var content=new Grid();
            var layout=new DockPanel { Margin=new Thickness(16) };
            var heading=Text(module.Title,23,"#23453E");
            var footer=Ui.Stack(controls,statusText);
            var fullscreen=new DiagramFullscreen(dialog);
            ModuleDrawingView view=null;
            Button generate=null,cancel=null;
            Action<bool> busy=running=>{
                generate.IsEnabled=!running&&!archive.IsDrawingPreview;
                cancel.Visibility=running?Visibility.Visible:Visibility.Collapsed;
                generate.Content=current==null?"判断并生成":"重新判断并生成";
            };
            Action show=delegate {
                if(view!=null){view.Dispose();view=null;}
                content.Children.Clear();
                if(current!=null&&current.Plan.Kind!="skip")
                {
                    view=new ModuleDrawingView(drawing,current);
                    view.FullscreenChanged+=expanded=>
                    {
                        fullscreen.Set(expanded);
                        heading.Visibility=footer.Visibility=expanded?Visibility.Collapsed:Visibility.Visible;
                        layout.Margin=new Thickness(expanded?0:16);
                    };
                    content.Children.Add(view);
                }
                else
                {
                    string reasoning=current==null?"曳尔沐会先阅读本模块的职责、节点和已有关系，决定是否绘图以及图的类型。":
                        "本模块无需绘图\n"+current.Plan.Reason+"\n"+current.Plan.Focus;
                    content.Children.Add(new ScrollViewer { Content=Text(reasoning,16,"#23453E") });
                }
                busy(false);
            };
            generate=Button("判断并生成",delegate {
                Func<ChatTurn[],ChatOutcome> artist;
                try { artist=archive.ModuleArtist(); }
                catch(InvalidOperationException ex){statusText.Text=ex.Message;return;}
                busy(true);
                statusText.Text="正在判断绘图必要性，适合绘图时将继续生成…";
                scope.Run(()=>drawing.Generate(artist),result=>{current=result;show();statusText.Text="已保存本版本的结果。";},
                    message=>{busy(false);statusText.Text=message+" 请重试。";});
            });
            controls.Children.Add(generate);
            cancel=Button("停止等待",delegate {scope.CancelPending();busy(false);statusText.Text="已停止本次等待。";});
            controls.Children.Add(cancel);
            try { if(!archive.IsDrawingPreview)current=drawing.Load(); }
            catch(Exception){statusText.Text="已保存的图无法读取，可重新生成。";}
            show();
            if(archive.IsDrawingPreview)statusText.Text="预览模式仅展示入口。";
            DockPanel.SetDock(heading,Dock.Top);
            layout.Children.Add(heading);
            DockPanel.SetDock(footer,Dock.Bottom);
            layout.Children.Add(footer);
            layout.Children.Add(content);
            dialog.Content=layout;
            dialog.Closed+=delegate { scope.Dispose();if(view!=null)view.Dispose(); };
            dialog.ShowDialog();
        }
    }
}
