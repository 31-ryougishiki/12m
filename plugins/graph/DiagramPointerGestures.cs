using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace ElymsPet
{
    internal sealed class DiagramPointerGestures
    {
        private readonly FrameworkElement viewport;
        private readonly Func<bool> enabled;
        private readonly Action toggleFullscreen;
        private readonly Action<Vector> pan;
        private readonly DispatcherTimer clickTimer;
        private bool tracking, dragging;
        private Point down, previous;
        private Button pressed, pending;

        public DiagramPointerGestures(FrameworkElement viewport, Func<bool> enabled, Action toggleFullscreen, Action<Vector> pan)
        {
            this.viewport = viewport;
            this.enabled = enabled;
            this.toggleFullscreen = toggleFullscreen;
            this.pan = pan;
            viewport.PreviewMouseDown += Down;
            viewport.PreviewMouseMove += Move;
            viewport.PreviewMouseLeftButtonUp += Up;
            viewport.LostMouseCapture += delegate { tracking = false; dragging = false; pressed = null; };
            // Defer pointer navigation for the OS double-click interval. Keyboard and automation
            // still invoke the original button directly.
            clickTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime) };
            clickTimer.Tick += delegate
            {
                clickTimer.Stop();
                var target = pending;
                pending = null;
                if (target != null && target.IsLoaded && target.IsEnabled) { target.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            };
            viewport.Unloaded += delegate { clickTimer.Stop(); pending = null; };
        }

        private static DependencyObject Parent(DependencyObject element)
        {
            return element is Visual ? VisualTreeHelper.GetParent(element) : LogicalTreeHelper.GetParent(element);
        }

        private void Down(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton != MouseButton.Left || !enabled()) { return; }
            var source = e.OriginalSource as DependencyObject;
            for (var current = source; current != null && current != viewport; current = Parent(current))
            {
                if (current is ScrollBar) { return; }
            }
            e.Handled = true;
            clickTimer.Stop();
            pending = null;
            if (e.ClickCount == 2) { toggleFullscreen(); return; }
            down = previous = e.GetPosition(viewport);
            DependencyObject hit = source;
            while (hit != null && hit != viewport && !(hit is Button))
            {
                hit = Parent(hit);
            }
            pressed = hit as Button;
            dragging = false;
            tracking = viewport.CaptureMouse();
        }

        private void Move(object sender, MouseEventArgs e)
        {
            if (!tracking || !viewport.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) { return; }
            Point point = e.GetPosition(viewport);
            if (!dragging && Math.Abs(point.X - down.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(point.Y - down.Y) < SystemParameters.MinimumVerticalDragDistance) { return; }
            dragging = true;
            pan(point - previous);
            previous = point;
            e.Handled = true;
        }

        private void Up(object sender, MouseButtonEventArgs e)
        {
            if (!tracking || !viewport.IsMouseCaptured) { return; }
            pending = dragging ? null : pressed;
            viewport.ReleaseMouseCapture();
            if (pending != null) { clickTimer.Start(); }
            e.Handled = true;
        }
    }
}
