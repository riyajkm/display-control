using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace DisplayControl
{
    // The "keep windows in place" way to turn a screen off: the monitor's own standby command. It opens its own
    // monitor handle for each command, because Screen2's handles are replaced on every detection.
    // Every call is made by DisplayTopology while it holds its lock.
    static class Standby
    {
        class Asleep
        {
            public DisplayTopology.OffScreen Screen;
            public DateTime Since;
        }

        static readonly List<Asleep> asleep = new List<Asleep>();

        public static List<DisplayTopology.OffScreen> Screens { get { return asleep.ConvertAll(a => a.Screen); } }

        public static bool IsAsleep(string id) { return asleep.Exists(a => Same(a.Screen.Id, id)); }

        public static bool Sleep(DisplayTopology.OffScreen screen, string device)
        {
            Remember(screen.Id, true);   // first, so a start after a crash still knows to wake it
            // Repeated, since a monitor that has only just woken up often misses commands for a few seconds.
            bool ok = WithMonitor(device, h =>
            {
                for (int i = 0; i < 5; i++)
                {
                    if (i > 0) Thread.Sleep(700);
                    if (Native.SetVCPFeature(h, Vcp.Power, Vcp.PowerOff)) return true;
                    Log.Write(screen.Name + ": standby command " + (i + 1) + "/5 failed, error 0x" + Marshal.GetLastWin32Error().ToString("X"));
                }
                return false;
            });
            Log.Write(screen.Name + ": standby " + (ok ? "done" : "failed"));
            if (ok) asleep.Add(new Asleep { Screen = screen, Since = DateTime.UtcNow });
            else Remember(screen.Id, false);
            return ok;
        }

        // True once the monitor confirms it's on. Repeated, since a sleeping monitor often misses the first command.
        // Unconfirmed screens stay on the list, so waking can be tried again.
        public static bool Wake(string id, string device)
        {
            bool ok = device != null && WithMonitor(device, h =>
            {
                for (int i = 0; i < 4; i++)
                {
                    if (i > 0) Thread.Sleep(500);
                    if (!Native.SetVCPFeature(h, Vcp.Power, Vcp.PowerOn)) continue;
                    Thread.Sleep(300);
                    if (IsOn(h)) return true;
                }
                return false;
            });
            Log.Write(id + ": standby wake " + (ok ? "done" : "not confirmed"));
            if (ok) Forget(id);
            return ok;
        }

        // Someone pressed the monitor's own button: it's on again. Monitors can still answer "on" for a few
        // seconds after the standby command, so recent ones are left alone.
        public static void Sync(Func<string, string> deviceOf)
        {
            foreach (var a in asleep.ToArray())
            {
                string device = deviceOf(a.Screen.Id);
                if (device == null || (DateTime.UtcNow - a.Since).TotalSeconds < 10) continue;
                if (WithMonitor(device, IsOn)) { Log.Write(a.Screen.Name + ": is on again"); Forget(a.Screen.Id); }
            }
        }

        static bool IsOn(IntPtr h)
        {
            uint cur, max;
            return Native.GetVCPFeatureAndVCPFeatureReply(h, Vcp.Power, IntPtr.Zero, out cur, out max) && (cur & 0xFF) == Vcp.PowerOn;
        }

        static bool WithMonitor(string device, Func<IntPtr, bool> work)
        {
            IntPtr found = IntPtr.Zero;
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr a, IntPtr b, IntPtr c)
            {
                var mi = new Native.MONITORINFOEX { cbSize = Marshal.SizeOf(typeof(Native.MONITORINFOEX)) };
                if (Native.GetMonitorInfo(h, ref mi) && mi.szDevice == device) found = h;
                return true;
            }, IntPtr.Zero);
            uint count;
            if (found == IntPtr.Zero || !Native.GetNumberOfPhysicalMonitorsFromHMONITOR(found, out count) || count != 1) return false;
            var phys = new Native.PHYSICAL_MONITOR[1];
            if (!Native.GetPhysicalMonitorsFromHMONITOR(found, 1, phys)) return false;
            try { return work(phys[0].hPhysicalMonitor); }
            finally { Native.DestroyPhysicalMonitor(phys[0].hPhysicalMonitor); }
        }

        static void Forget(string id)
        {
            asleep.RemoveAll(a => Same(a.Screen.Id, id));
            Remember(id, false);
        }

        // A new list each time: Settings may be saving the old one on another thread.
        static void Remember(string id, bool on)
        {
            var list = Settings.Current.InStandby.FindAll(x => !Same(x, id));
            if (on) list.Add(id);
            Settings.Current.InStandby = list;
            Settings.Current.Save();
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
    }
}
