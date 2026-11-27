using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ElymsPet
{
    internal sealed class GraphDiagramWindow : Window
    {
        private readonly DomainGraph graph;
        private readonly RepositoryMap map;
        private readonly Dictionary<string, DomainNode> nodes;
        private readonly StackPanel page = new StackPanel();
        private readonly ScrollViewer scroll = new ScrollViewer();
        private readonly WrapPanel crumbs = new WrapPanel();
        private readonly WorkScope layout;
        private readonly Grid surface = new Grid();
        private readonly DiagramFullscreen fullscreen;
        private ContentControl canvasHost;
        private HierarchyDiagramViewport canvasView;
        private readonly Action<string> openSource;
        private readonly Action<RepositoryModule,Window> openDrawing;

        internal GraphDiagramWindow(DomainGraph graph, RepositoryMap map, RepositoryModule module, DomainNode node, Action<string> openSource, Action<RepositoryModule,Window> openDrawing)
        {
            this.graph = graph;
            this.map = map;
            this.openSource = openSource;
            this.openDrawing = openDrawing;
            layout = new WorkScope(new DispatcherWorkScheduler(Dispatcher),null,true);
            Closed += delegate { layout.Dispose(); };
            nodes = graph.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            Title = "知识图谱 · 层级图解";
            Width = Math.Min(940, SystemParameters.WorkArea.Width);
            Height = Math.Min(760, SystemParameters.WorkArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Brush("#F5FAF8");
            var body = new DockPanel { Margin = new Thickness(22) };
            DockPanel.SetDock(crumbs, Dock.Top);
            body.Children.Add(crumbs);
            scroll.Content = page;
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            body.Children.Add(scroll);
            surface.Children.Add(new Border { Background=Background, Child=body });
            Content = surface;
            fullscreen = new DiagramFullscreen(this);
            PreviewKeyDown += (s, e) =>
            {
                if (fullscreen.Active && e.Key == System.Windows.Input.Key.Escape)
                {
                    ExpandCanvas(false);
                    e.Handled = true;
                }
            };
            ShowScope(module, node);
        }

        private static TextBlock Text(string value, double size)
        {
            return new TextBlock { Text=value, FontFamily=Theme.ReadingFont, FontSize=size,
                Foreground=Theme.Brush("#23453E"), TextWrapping=TextWrapping.Wrap, Margin=new Thickness(3,4,3,5) };
        }

        private static Button Chip(string title, Action action)
        {
            var button = Ui.Button(title, action, false);
            button.Content = Text(title, 14);
            button.Padding = new Thickness(9,3,9,3);
            button.Margin = new Thickness(2,3,2,3);
            button.Background = Theme.Brush("#E7F5EE");
            button.BorderBrush = Theme.Brush("#68A78E");
            return button;
        }

        private void ShowScope(RepositoryModule module, DomainNode node)
        {
            if (fullscreen.Active) { ExpandCanvas(false); }
            canvasHost = null;
            canvasView = null;
            layout.CancelPending();
            page.Children.Clear();
            crumbs.Children.Clear();
            crumbs.Children.Add(Chip(graph.Title, delegate { ShowScope(null,null); }));
            if (node != null) module = RepositoryArchitecture.Parent(map,node.Id);
            if (module != null)
            {
                foreach (var part in RepositoryArchitecture.Path(map,module.Id))
                {
                    crumbs.Children.Add(Text("›",16));
                    crumbs.Children.Add(Chip(part.Title, delegate { ShowScope(part,null); }));
                }
            }
            page.Children.Add(Text(node != null ? node.Title : module != null ? module.Title : graph.Title,24));
            if(module!=null && openDrawing!=null)
                page.Children.Add(Chip("曳尔沐 · 模块关系图",delegate { openDrawing(module,this); }));
            if (node != null) DrawPrinciple(node);
            else DrawLevel(module);
            scroll.ScrollToTop();
        }

        private Button Navigate(object item)
        {
            var module = item as RepositoryModule;
            if (module != null) return Chip(module.Title,delegate { ShowScope(module,null); });
            var node = (DomainNode)item;
            return Chip(node.Title,delegate { ShowScope(null,node); });
        }

        private void DrawLevel(RepositoryModule module)
        {
            page.Children.Add(Text(module == null ? graph.Description : module.Summary,15));
            var visible = new Dictionary<string,object>(StringComparer.Ordinal);
            var items = new List<object>();
            foreach (var child in RepositoryArchitecture.Children(map,module == null ? "" : module.Id))
            {
                items.Add(child);
                foreach (string id in RepositoryArchitecture.Members(map,child.Id)) visible[id] = child;
            }
            foreach (string id in module != null ? (IEnumerable<string>)module.Nodes : map == null ? nodes.Keys.AsEnumerable() : Enumerable.Empty<string>())
            {
                DomainNode member;
                if (!nodes.TryGetValue(id,out member)) continue;
                visible[id] = member;
                items.Add(member);
            }
            // Fold descendants onto the visible cards; keep distinct meanings and the original evidence.
            var groups = graph.Edges.Where(e => visible.ContainsKey(e.From) && visible.ContainsKey(e.To))
                .GroupBy(e => new { From=visible[e.From], To=visible[e.To], e.Label })
                .Where(g => g.Key.From != g.Key.To).ToList();
            page.Children.Add(Text("本层模块与节点",17));
            var links = groups.Select(g => new KnowledgeLink { From=Key(g.Key.From), To=Key(g.Key.To), Kind=g.Key.Label }).ToList();
            // Keep the same readable canvas limit as the main graph; all entries remain reachable below.
            bool showCanvas=items.Count>0 && items.Count<=80 && links.Count<=240;
            if (showCanvas)
            {
                var view = new KnowledgeGraphView { Links=links, Nodes=items.Select(item =>
                    new ArchiveItem { Id=Key(item), Title=TitleOf(item) }).ToList() };
                var host = new ContentControl { Content=Text("正在排列本层关系…",14) };
                page.Children.Add(host);
                var targets = items.ToDictionary(Key);
                layout.Run(delegate { return KnowledgeGraphLayout.Calculate(view); },
                    scene => AttachCanvas(host, FlowCanvas(scene,targets), scene.Nodes.Count > 12), error => host.Content=Text(error,14));
            }
            var children = new WrapPanel();
            if (showCanvas)
            {
                page.Children.Add(new Expander { Header="按名称浏览模块与节点", Content=children });
            }
            else
            {
                if(items.Count>0) page.Children.Add(Text("本层内容较多，按关系分组展示。选择模块可查看局部图。",14));
                page.Children.Add(children);
            }
            Batch(children,items,item=>children.Children.Add(Navigate(item)));
            if (groups.Count>0) page.Children.Add(Text("关系与依据",17));
            var relations = new StackPanel();
            page.Children.Add(relations);
            Batch(relations,groups,g=>Relation(relations,g.Key.From,g.Key.Label,g.Key.To,g));
            if (groups.Count == 0) page.Children.Add(Text("本层没有记录跨节点关系。可选择上方模块或节点继续阅读。",14));
        }

        private static string Key(object item)
        {
            var module=item as RepositoryModule;
            return module==null ? "n:"+((DomainNode)item).Id : "m:"+module.Id;
        }

        private static string TitleOf(object item)
        {
            var module=item as RepositoryModule;
            return module==null ? ((DomainNode)item).Title : module.Title;
        }

        private static void Batch<T>(Panel panel, List<T> items, Action<T> add)
        {
            int index=0;
            Action more=null;
            more=delegate {
                int end=Math.Min(index+24,items.Count);
                while(index<end) add(items[index++]);
                if(index>=items.Count) return;
                Button next=null;
                next=Chip("显示更多（剩余 "+(items.Count-index)+"）",delegate { panel.Children.Remove(next); more(); });
                panel.Children.Add(next);
            };
            more();
        }

        private void ExpandCanvas(bool expand)
        {
            if (expand == fullscreen.Active || canvasView == null) { return; }
            if (expand)
            {
                canvasHost.Content = null;
                surface.Children[0].Visibility = Visibility.Collapsed;
                surface.Children.Add(canvasView);
            }
            else
            {
                surface.Children.Remove(canvasView);
                surface.Children[0].Visibility = Visibility.Visible;
                canvasHost.Content = canvasView;
            }
            fullscreen.Set(expand);
            canvasView.SetExpanded(expand);
        }

        private void AttachCanvas(ContentControl host, Canvas scene, bool natural)
        {
            canvasHost = host;
            host.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            canvasView = new HierarchyDiagramViewport(scene, natural, delegate { ExpandCanvas(!fullscreen.Active); });
            host.Content = canvasView;
        }

        private Canvas FlowCanvas(KnowledgeGraphScene scene, Dictionary<string,object> targets)
        {
            const double sx=.63, sy=.50;
            var canvas=new Canvas { Width=scene.Width*sx, Height=scene.Height*sy, Background=Theme.Brush("#FBFEFC") };
            foreach(var edge in scene.Edges)
            {
                var points=new PointCollection(edge.Points.Select(p=>new Point(p.X*sx,p.Y*sy)));
                var ink=Theme.Brush("#488775");
                canvas.Children.Add(new Polyline { Points=points, Stroke=ink, StrokeThickness=1.5 });
                if(points.Count<2) continue;
                Point tip=points[points.Count-1];
                Vector direction=tip-points[points.Count-2];
                if(direction.Length>0)
                {
                    direction.Normalize();
                    var side=new Vector(-direction.Y,direction.X);
                    canvas.Children.Add(new Polygon { Fill=ink, Points=new PointCollection(new[]{tip,tip-direction*9+side*4,tip-direction*9-side*4}) });
                }
                var label=Text(edge.Link.Kind,13);
                label.Background=canvas.Background;
                label.MaxWidth=155;
                label.Measure(new Size(155,double.PositiveInfinity));
                Canvas.SetLeft(label,Math.Max(0,edge.Label.X*sx-label.DesiredSize.Width/2));
                Canvas.SetTop(label,Math.Max(0,edge.Label.Y*sy-label.DesiredSize.Height/2));
                canvas.Children.Add(label);
            }
            foreach(var position in scene.Nodes)
            {
                var button=Navigate(targets[position.Item.Id]);
                button.Margin=new Thickness(0);
                button.Width=KnowledgeGraphLayout.NodeWidth*sx;
                button.Height=KnowledgeGraphLayout.NodeHeight*sy;
                button.ToolTip=position.Item.Title;
                Canvas.SetLeft(button,position.X*sx);
                Canvas.SetTop(button,position.Y*sy);
                canvas.Children.Add(button);
            }
            return canvas;
        }

        private void Relation(Panel panel, object from, string label, object to, IEnumerable<DomainEdge> evidence)
        {
            var row = new Grid { Margin=new Thickness(0,3,0,3) };
            for (int i=0; i<3; i++) row.ColumnDefinitions.Add(new ColumnDefinition());
            row.Children.Add(Navigate(from));
            var arrow = Text("── "+label+" →",14);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrow.TextAlignment = TextAlignment.Center;
            Grid.SetColumn(arrow,1);
            row.Children.Add(arrow);
            var target = Navigate(to);
            Grid.SetColumn(target,2);
            row.Children.Add(target);
            panel.Children.Add(row);
            var details = new Expander { Header="关系依据", Margin=new Thickness(3,0,3,4) };
            details.Expanded += delegate
            {
                if (details.Content != null) return;
                details.Content = Text(string.Join("\n",evidence.Select(e =>
                    nodes[e.From].Title+" → "+nodes[e.To].Title+" · "+(string.IsNullOrWhiteSpace(e.Evidence)?"尚未附依据":e.Evidence))),14);
            };
            panel.Children.Add(details);
        }

        private void Stage(Panel stages, string label, string value, bool connected, string source=null)
        {
            if (connected) stages.Children.Add(new TextBlock { Text="↓", FontSize=20,
                HorizontalAlignment=HorizontalAlignment.Center, Foreground=Theme.Brush("#35866F") });
            var content = new StackPanel();
            content.Children.Add(Text(label,13));
            content.Children.Add(Text(value,16));
            if (RepositoryLearning.PinnedCode(source))
            {
                content.Children.Add(Chip("源码 · "+RepositoryLearning.CodeLocationLabel(source),delegate { openSource(source); }));
            }
            stages.Children.Add(new Border { Child=content, Padding=new Thickness(12,4,12,7),
                Background=Theme.Brush("#EFF9F3"), BorderBrush=Theme.Brush("#78AE96"),
                BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(5), Margin=new Thickness(2,3,2,3) });
        }

        private void DrawPrinciple(DomainNode node)
        {
            page.Children.Add(Text("模块原理",17));
            var stages = new StackPanel { Width = 720 };
            bool drawn = false;
            if (map != null)
            {
                foreach (var step in map.Journey.Where(s => s.NodeId == node.Id))
                {
                    stages.Children.Add(Text(step.Title+" · "+step.Boundary,15));
                    Stage(stages,"输入",step.Input,false);
                    Stage(stages,"处理",step.Summary,true);
                    Stage(stages,"输出",step.Output,true);
                    drawn = true;
                }
            }
            string[] parts = (node.Approach??"").Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries);
            string[] labels = { "输入：","计算：","输出：" };
            bool structured = parts.Length == 3 && Enumerable.Range(0,3).All(i =>
                parts[i].StartsWith(labels[i],StringComparison.Ordinal) && parts[i].Length > labels[i].Length);
            if (structured)
            {
                for (int i=0; i<3; i++) Stage(stages,labels[i].TrimEnd('：'),parts[i].Substring(labels[i].Length),i>0);
                drawn = true;
            }
            var guide = node.ReadingGuide;
            if (guide != null && NodeReadingGuide.Validate(guide)=="" && guide.SourceRevision==NodeReadingGuide.Revision(node))
            {
                stages.Children.Add(Text("已保存的辅助讲解 · 按阅读顺序",16));
                int i=0;
                foreach (var step in guide.Steps) Stage(stages,step.Original,step.Explanation, i++>0,step.CodeUrl);
                drawn = true;
            }
            if (!drawn)
            {
                Stage(stages,"节点说明",string.IsNullOrWhiteSpace(node.Summary)?"尚未填写":node.Summary,false);
                Stage(stages,"实现要点",string.IsNullOrWhiteSpace(node.Approach)?"尚未填写":node.Approach,false);
            }
            stages.Measure(new Size(stages.Width, double.PositiveInfinity));
            var scene = new Canvas { Width = stages.Width, Height = stages.DesiredSize.Height };
            scene.Children.Add(stages);
            var host = new ContentControl();
            page.Children.Add(host);
            AttachCanvas(host, scene, scene.Height > 900);
            foreach(string url in RepositoryLearning.CodeLocations(node))
            {
                page.Children.Add(Chip("源码 · "+RepositoryLearning.CodeLocationLabel(url),delegate { openSource(url); }));
            }
            if (!string.IsNullOrWhiteSpace(node.Code) || !string.IsNullOrWhiteSpace(node.Sources))
            {
                page.Children.Add(new Expander { Header="源码片段与来源", Content=new TextBox {
                    Text=(node.Code+"\n"+node.Sources).Trim(), IsReadOnly=true, TextWrapping=TextWrapping.Wrap,
                    FontFamily=Theme.ReadingFont, MaxHeight=260, VerticalScrollBarVisibility=ScrollBarVisibility.Auto } });
            }
            page.Children.Add(Text("直接关系",17));
            var edges = graph.Edges.Where(e => (e.From==node.Id || e.To==node.Id) && nodes.ContainsKey(e.From) && nodes.ContainsKey(e.To)).ToList();
            var relations=new StackPanel();
            page.Children.Add(relations);
            Batch(relations,edges,edge=>Relation(relations,nodes[edge.From],edge.Label,nodes[edge.To],new[]{edge}));
            if (edges.Count==0) page.Children.Add(Text("此节点暂无已记录的直接关系。",14));
        }
    }
}
