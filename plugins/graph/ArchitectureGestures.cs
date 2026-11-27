using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ElymsPet
{
    public sealed partial class KnowledgeGraphPanel
    {
        private readonly TranslateTransform architecturePan = new TranslateTransform();
        private readonly TextBlock graphGestureHint = Text("",12,"#5B6781");
        private const string OverviewHint = "双击图面全屏 · Ctrl + 滚轮缩放 · 左键拖动平移 · 单击查看 · Shift + 拖动选择文字";
        private bool IsArchitectureOverview { get { return architecture != null && architectureMode == "overview"; } }

        private bool OverviewPointerEnabled()
        {
            return IsArchitectureOverview && (Keyboard.Modifiers & ModifierKeys.Shift) == 0;
        }

        private bool OverviewPointerSource(DependencyObject source)
        {
            return OverviewPointerEnabled() && Within(source,viewport);
        }

        private void UpdateOverviewGestures()
        {
            viewport.SetValue(ReadingZoom.LocalControlWheelProperty,IsArchitectureOverview);
            graphGestureHint.Text = IsArchitectureOverview ? OverviewHint :
                "滚轮缩放 · 拖动空白平移 · 单击查看 · 双击编辑节点 · 拖选文字 Ctrl+C · 右键复制全文 · 对话同步当前图谱";
            if (!IsArchitectureOverview || architectureHome)
            {
                architecturePan.X = architecturePan.Y = 0;
            }
        }

        private void PanOverview(Vector delta)
        {
            architecturePan.X += delta.X;
            architecturePan.Y += delta.Y;
            RequestFullscreenPosition();
        }

        private void ZoomOverviewAt(Point at, int delta)
        {
            Point anchor = viewport.TranslatePoint(at,canvas);
            double next = Math.Max(.05,Math.Min(8,scale.ScaleX * Math.Pow(1.2,delta / 120.0)));
            scale.ScaleX = scale.ScaleY = next;
            viewport.UpdateLayout();
            PanOverview(at - canvas.TranslatePoint(anchor,viewport));
        }

        private void ToggleOverviewFullscreen()
        {
            if (IsFullscreen) { ExitFullscreen(); }
            else { EnterFullscreen(true); }
        }

        private void FitOverview()
        {
            if (scene == null || scene.Width <= 0 || scene.Height <= 0) { return; }
            architecturePan.X = architecturePan.Y = 0;
            double fit = Math.Min(viewport.ViewportWidth / scene.Width,viewport.ViewportHeight / scene.Height);
            scale.ScaleX = scale.ScaleY = Math.Max(.05,Math.Min(8,fit));
            viewport.ScrollToHome();
            viewport.UpdateLayout();
            Point center = canvas.TranslatePoint(new Point(scene.Width / 2,scene.Height / 2),viewport);
            PanOverview(new Point(viewport.ViewportWidth / 2,viewport.ViewportHeight / 2) - center);
        }
    }
}
