using System;
using System.Drawing;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DisplayControl
{
    // Shared setup for the WPF windows. Windows Forms still runs the message loop, tray icon and wizards.
    static class Ui
    {
        // Windows 11 22H2 and later can put a see-through material behind a window.
        public static readonly bool HasBackdrop = Environment.OSVersion.Version.Build >= 22621;

        public static bool Animations { get { return SystemParameters.ClientAreaAnimation; } }

        public static void Init(Action<Exception> report)
        {
            if (Application.Current != null) return;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { e.Handled = true; report(e.Exception); };
            app.ThemeMode = ThemeMode.System;   // the built-in Windows 11 theme; follows light/dark and the accent colour
            app.Resources["MotionFast"] = new Duration(TimeSpan.FromMilliseconds(Animations ? 150 : 0));
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/DisplayControl;component/Styles.xaml") });
        }

        // Rounded corners, and acrylic behind the window like Windows' own flyouts. Solid background elsewhere.
        // WPF's theme code sets its own backdrop, so call this again after a theme change.
        public static void DressFlyout(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            if (h == IntPtr.Zero) return;
            Set(h, Native.DwmDarkMode, Theme.Dark ? 1 : 0);
            Set(h, Native.DwmCorners, 2 /* round */);
            if (HasBackdrop && !SystemParameters.HighContrast)
            {
                w.Background = System.Windows.Media.Brushes.Transparent;
                HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = Colors.Transparent;
                var all = new Native.MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                Native.DwmExtendFrameIntoClientArea(h, ref all);
                Set(h, Native.DwmBackdrop, 3 /* acrylic, for short-lived windows */);
            }
            else w.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "SolidBackgroundFillColorBaseBrush");
        }

        // Dark title bar for the Windows Forms wizards.
        public static void DressForm(System.Windows.Forms.Form f)
        {
            f.HandleCreated += delegate { Set(f.Handle, Native.DwmDarkMode, Theme.Dark ? 1 : 0); };
        }

        public static void Cloak(Window w, bool on) { Set(new WindowInteropHelper(w).Handle, Native.DwmCloak, on ? 1 : 0); }

        // Older Windows ignores attributes it doesn't know, which is what we want.
        public static void Set(IntPtr hwnd, int attribute, int value) { Native.DwmSetWindowAttribute(hwnd, attribute, ref value, 4); }

        // Fades in while moving up into place.
        public static void Enter(FrameworkElement e, double distance, int ms)
        {
            if (!Animations) return;
            var move = new TranslateTransform(0, distance);
            e.RenderTransform = move;
            var time = new Duration(TimeSpan.FromMilliseconds(ms));
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(distance, 0, time) { EasingFunction = ease });
            e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        }

        // Where the panel opens, in real pixels: next to the notification area, on whichever screen and edge the
        // taskbar is.
        public static System.Drawing.Point PlaceFlyout(Rectangle bounds, Rectangle work, System.Drawing.Point anchor, System.Drawing.Size size, int margin)
        {
            int x, y;
            if (work.Top > bounds.Top) { x = anchor.X - size.Width / 2; y = work.Top + margin; }                           // taskbar at the top
            else if (work.Left > bounds.Left) { x = work.Left + margin; y = anchor.Y - size.Height / 2; }                  // left
            else if (work.Right < bounds.Right) { x = work.Right - size.Width - margin; y = anchor.Y - size.Height / 2; }  // right
            else { x = work.Right - size.Width - margin; y = work.Bottom - size.Height - margin; }                         // bottom or auto-hide
            x = Math.Max(work.Left + margin, Math.Min(x, work.Right - size.Width - margin));
            y = Math.Max(work.Top + margin, Math.Min(y, work.Bottom - size.Height - margin));
            return new System.Drawing.Point(x, y);
        }
    }
}
