using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DisplayControl
{
    // Software dimming for screens whose brightness can't be controlled: a black, see-through window over the whole
    // screen that clicks pass through. If the app closes or crashes, the windows go with it.
    static class Dimmer
    {
        const double Darkest = 0.8;   // at 0%; never fully black, so the screen can always be read

        static readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>(StringComparer.OrdinalIgnoreCase);   // by GDI device
        static Control ui;
        static Timer upkeep;
        static bool unsaved;

        public static double Opacity(int level) { return (100 - Math.Max(0, Math.Min(100, level))) / 100.0 * Darkest; }

        // Without this (the --uninstall run has no UI) nothing is dimmed.
        public static void Init(Control uiThread)
        {
            ui = uiThread;
            upkeep = new Timer { Interval = 1000 };
            upkeep.Tick += delegate
            {
                if (unsaved) { unsaved = false; Settings.Current.Save(); }
                foreach (var l in layers.Values) l.Place();   // other always-on-top windows may have covered it
                if (layers.Count == 0) upkeep.Stop();
            };
        }

        // The level a screen was last dimmed to. A monitor remembers its own; here the app has to.
        public static int LevelOf(string id) { return Math.Max(0, Math.Min(100, Settings.Current.For(id).DimLevel ?? 100)); }

        // From any thread.
        public static void Set(Screen2 s, int level)
        {
            Settings.Current.For(s.Id).DimLevel = level;
            string device = s.Device;
            var target = ui;
            if (target == null || string.IsNullOrEmpty(device)) return;
            try { target.BeginInvoke((MethodInvoker)delegate { unsaved = true; Show(device, level); upkeep.Start(); }); }
            catch (InvalidOperationException) { }   // the app has just closed
        }

        // After a detection (UI thread): layers for exactly the screens that are dimmed in software and on.
        public static void Sync(List<Screen2> screens)
        {
            var wanted = screens.FindAll(s => s.Soft && !s.Off && !string.IsNullOrEmpty(s.Device));
            foreach (var device in layers.Keys.ToList())
                if (!wanted.Exists(s => string.Equals(s.Device, device, StringComparison.OrdinalIgnoreCase))) Remove(device);
            foreach (var s in wanted) Show(s.Device, LevelOf(s.Id));
        }

        public static void Clear()
        {
            if (upkeep != null) upkeep.Stop();
            foreach (var device in layers.Keys.ToList()) Remove(device);
            if (unsaved) { unsaved = false; Settings.Current.Save(); }
        }

        static void Show(string device, int level)
        {
            if (level >= 100) { Remove(device); return; }
            Layer l;
            if (!layers.TryGetValue(device, out l)) layers[device] = l = new Layer(device);
            l.Opacity = Opacity(level);
            l.Place();
            upkeep.Start();
        }

        static void Remove(string device)
        {
            Layer l;
            if (!layers.TryGetValue(device, out l)) return;
            layers.Remove(device);
            l.Dispose();
        }

        class Layer : Form
        {
            readonly string device;

            public Layer(string device)
            {
                this.device = device;
                AutoScaleMode = AutoScaleMode.None;
                FormBorderStyle = FormBorderStyle.None;
                StartPosition = FormStartPosition.Manual;
                ShowInTaskbar = false;
                BackColor = Color.Black;
                Text = "Display Control dimming";
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x8 | 0x20 | 0x80 | 0x80000 | 0x8000000;   // topmost, click-through, no Alt+Tab, layered, never active
                    return p;
                }
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                Native.SetProp(Handle, "NonRudeHWND", (IntPtr)1);     // or the taskbar takes it for a full-screen app and hides
                Native.SetWindowDisplayAffinity(Handle, 0x11);        // keep it out of screenshots and screen sharing
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == 0x7E /* WM_DISPLAYCHANGE */) Place();
            }

            // Covers its screen exactly. Windows moves windows off a screen that goes away, so hide it then: it would
            // darken a different screen.
            public void Place()
            {
                var area = BoundsOf(device);
                if (area.IsEmpty) { if (Visible) Hide(); return; }
                if (!Visible) { Bounds = area; Show(); }
                Native.SetWindowPos(Handle, (IntPtr)(-1) /* topmost */, area.Left, area.Top, area.Width, area.Height, 0x10 /* don't activate */);
            }
        }

        static Rectangle BoundsOf(string device)
        {
            var found = Rectangle.Empty;
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr a, IntPtr b, IntPtr c)
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (Native.GetMonitorInfo(h, ref mi) && string.Equals(mi.szDevice, device, StringComparison.OrdinalIgnoreCase))
                    found = Rectangle.FromLTRB(mi.rcLeft, mi.rcTop, mi.rcRight, mi.rcBottom);
                return true;
            }, IntPtr.Zero);
            return found;
        }
    }
}
