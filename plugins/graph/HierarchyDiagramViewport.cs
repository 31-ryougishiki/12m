using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ElymsPet
{
    internal sealed class HierarchyDiagramViewport : DockPanel
    {
        private readonly Canvas viewport = new Canvas { ClipToBounds = true, Background = Theme.Brush("#FBFEFC") };
        private readonly Canvas scene;
        private readonly MatrixTransform camera = new MatrixTransform();
        private readonly Button expand;
        private bool automatic = true, natural, expanded;

        public HierarchyDiagramViewport(Canvas scene, bool natural, Action toggleFullscreen)
        {
            this.scene = scene;
            this.natural = natural;
            var toolbar = new WrapPanel();
            var original = new CheckBox { Content = "原始尺寸", IsChecked = natural, VerticalAlignment = VerticalAlignment.Center };
            original.Click += delegate { this.natural = original.IsChecked == true; Fit(); };
            toolbar.Children.Add(original);
            toolbar.Children.Add(Ui.Button("复位", delegate { Fit(); }, false));
            expand = Ui.Button("全屏", toggleFullscreen, false);
            toolbar.Children.Add(expand);
            toolbar.Children.Add(new TextBlock { Text = "双击全屏 · Ctrl + 滚轮缩放 · 拖动平移", VerticalAlignment = VerticalAlignment.Center });
            SetDock(toolbar, Dock.Bottom);
            Children.Add(toolbar);
            Children.Add(viewport);
            scene.RenderTransform = camera;
            viewport.Children.Add(scene);
            viewport.SizeChanged += delegate { if (automatic) { Fit(); } };
            viewport.PreviewMouseWheel += Wheel;
            new DiagramPointerGestures(viewport, () => true, toggleFullscreen, delta =>
            {
                automatic = false;
                var matrix = camera.Matrix;
                matrix.Translate(delta.X, delta.Y);
                camera.Matrix = matrix;
            });
            SetExpanded(false);
        }

        public void SetExpanded(bool full)
        {
            expanded = full;
            expand.Content = full ? "退出全屏" : "全屏";
            Height = full ? double.NaN : Math.Min(480, Math.Max(200, scene.Height + 40));
            Fit();
        }

        private void Fit()
        {
            automatic = true;
            if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) { return; }
            double scale = natural ? 1 : Math.Min(expanded ? 8 : 1, Math.Min(viewport.ActualWidth / scene.Width, viewport.ActualHeight / scene.Height));
            camera.Matrix = new Matrix(scale, 0, 0, scale, Math.Max(0, (viewport.ActualWidth - scene.Width * scale) / 2),
                Math.Max(0, (viewport.ActualHeight - scene.Height * scale) / 2));
        }

        private void Wheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) { return; }
            var matrix = camera.Matrix;
            double next = Math.Max(Math.Min(.05, matrix.M11), Math.Min(8, matrix.M11 * Math.Pow(1.2, e.Delta / 120.0)));
            Point anchor = e.GetPosition(viewport);
            matrix.ScaleAt(next / matrix.M11, next / matrix.M11, anchor.X, anchor.Y);
            camera.Matrix = matrix;
            automatic = false;
            e.Handled = true;
        }

    }
}
