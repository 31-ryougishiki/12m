using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Web.WebView2.Wpf;

namespace ElymsPet
{
    public sealed class ModuleDrawingView : Grid, IDisposable
    {
        private readonly ModuleDrawing drawing;
        private readonly ModuleDrawingResult result;
        private WebView2 viewer;
        private bool disposed;
        public event Action<bool> FullscreenChanged;

        public ModuleDrawingView(ModuleDrawing drawing, ModuleDrawingResult result)
        {
            this.drawing = drawing;
            this.result = result;
            Children.Add(new TextBlock { Text = "正在绘制关系图…", Margin = new Thickness(12) });
            Loaded += LoadDiagram;
        }

        private async void LoadDiagram(object sender, RoutedEventArgs args)
        {
            Loaded -= LoadDiagram;
            string directory = Path.GetDirectoryName(Path.GetDirectoryName(drawing.FilePath));
            try
            {
                string file = await Task.Run(delegate
                {
                    string key = ArchiveCloudCodec.Hash(Encoding.UTF8.GetBytes(drawing.FilePath + GraphEditing.Json(result)));
                    string path = Path.Combine(directory, "inline", key + ".html");
                    ModuleDrawingHtml.Write(path, drawing, result, true);
                    return path;
                });
                if (disposed) { return; }
                var page = new Uri(file);
                viewer = new WebView2
                {
                    CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(directory, "viewer-profile") },
                    AllowExternalDrop = false
                };
                Children.Add(viewer);
                await viewer.EnsureCoreWebView2Async();
                if (disposed) { return; }
                var core = viewer.CoreWebView2;
                core.Settings.AreHostObjectsAllowed = false;
                core.Settings.IsWebMessageEnabled = true;
                core.Settings.AreDefaultContextMenusEnabled = false;
                core.Settings.AreDevToolsEnabled = false;
                core.Settings.IsZoomControlEnabled = false;
                core.WebMessageReceived += (s, e) =>
                {
                    if (disposed || FullscreenChanged == null || !string.Equals(e.Source, page.AbsoluteUri, StringComparison.OrdinalIgnoreCase)) { return; }
                    // The local viewer can request only these two window presentation changes.
                    if (e.WebMessageAsJson == "\"expand-diagram\"") { FullscreenChanged(true); }
                    else if (e.WebMessageAsJson == "\"restore-diagram\"") { FullscreenChanged(false); }
                };
                core.NavigationStarting += (s, e) => { e.Cancel = !string.Equals(e.Uri, page.AbsoluteUri, StringComparison.OrdinalIgnoreCase); };
                core.NewWindowRequested += (s, e) => { e.Handled = true; };
                core.NavigationCompleted += (s, e) =>
                {
                    if (!disposed && !e.IsSuccess) { ShowSource("未能载入本地关系图。"); }
                };
                core.Navigate(page.AbsoluteUri);
            }
            catch (Exception)
            {
                if (!disposed) { ShowSource("内嵌绘图组件启动失败。请检查 Microsoft Edge WebView2 Runtime。"); }
            }
        }

        private void ShowSource(string message)
        {
            // Keep the diagram available for copying even on machines without the runtime.
            Children.Clear();
            var content = new DockPanel { Margin = new Thickness(12) };
            var notice = new TextBlock { Text = message + " 下方为 Mermaid 源码。", TextWrapping = TextWrapping.Wrap };
            DockPanel.SetDock(notice, Dock.Top);
            content.Children.Add(notice);
            content.Children.Add(new TextBox { Text = ModuleDrawing.Mermaid(result), IsReadOnly = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto });
            Children.Add(content);
        }

        public void Dispose()
        {
            disposed = true;
            Loaded -= LoadDiagram;
            if (viewer != null) { viewer.Dispose(); }
        }
    }
}
