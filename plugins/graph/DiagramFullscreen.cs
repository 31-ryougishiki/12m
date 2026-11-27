using System;
using System.Windows;
using System.Windows.Interop;

namespace ElymsPet
{
    internal sealed class DiagramFullscreen
    {
        private readonly Window window;
        private WindowState state;
        private WindowStyle style;
        private ResizeMode resizeMode;
        private Rect bounds;
        private double maxWidth, maxHeight;
        public bool Active { get; private set; }

        public DiagramFullscreen(Window window)
        {
            this.window = window;
        }

        public void Set(bool active)
        {
            if (active == Active) { return; }
            Active = active;
            if (active)
            {
                var monitor = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(window).Handle).Bounds;
                var transform = PresentationSource.FromVisual(window).CompositionTarget.TransformFromDevice;
                state = window.WindowState;
                bounds = window.RestoreBounds;
                style = window.WindowStyle;
                resizeMode = window.ResizeMode;
                maxWidth = window.MaxWidth;
                maxHeight = window.MaxHeight;
                window.WindowState = WindowState.Normal;
                window.WindowStyle = WindowStyle.None;
                window.ResizeMode = ResizeMode.NoResize;
                window.MaxWidth = window.MaxHeight = double.PositiveInfinity;
                var origin = transform.Transform(new Point(monitor.Left, monitor.Top));
                var size = transform.Transform(new Vector(monitor.Width, monitor.Height));
                window.Left = origin.X;
                window.Top = origin.Y;
                window.Width = size.X;
                window.Height = size.Y;
            }
            else
            {
                window.WindowStyle = style;
                window.ResizeMode = resizeMode;
                window.MaxWidth = maxWidth;
                window.MaxHeight = maxHeight;
                window.Left = bounds.Left;
                window.Top = bounds.Top;
                window.Width = bounds.Width;
                window.Height = bounds.Height;
                window.WindowState = state;
            }
        }
    }
}
