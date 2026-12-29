using System;
using System.Collections.Generic;
using System.Drawing;
using System.Text;

namespace DisplayControl
{
    // Turns screens off by taking them out of the Windows desktop: the monitor loses its signal and goes to
    // sleep, and wakes when it's put back. Works whatever the monitor supports. (Standby is the optional other way.)
    // Changes are never saved to Windows' display database, so a restart always brings every screen back.
    // Safe to call from any thread, but switching takes up to a few seconds: keep it off the UI thread.
    static class DisplayTopology
    {
        // A screen this app turned off, with what the panel needs to keep listing it.
        public class OffScreen
        {
            public string Id, Name;
            public Rectangle Bounds;
        }

        // An active screen: Id matches Screen2.Id, Device is the GDI name (\\.\DISPLAY1).
        public class Target
        {
            public string Id, Name, Device;
        }

        const uint OnlyActive = 2;                 // QDC_ONLY_ACTIVE_PATHS
        const uint Supplied = 0x20 | 0x80 | 0x400; // SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_APPLY | SDC_ALLOW_CHANGES
        const uint ExtendAll = 0x4 | 0x80;         // SDC_TOPOLOGY_EXTEND | SDC_APPLY
        const int InsufficientBuffer = 122;

        static readonly object gate = new object();
        static readonly List<OffScreen> off = new List<OffScreen>();
        static TopologyLayout full;                // the layout before the first screen was turned off
        static List<Target> fullTargets;
        static bool closing;

        public static List<Target> ActiveTargets()
        {
            lock (gate) return Describe(Query());
        }

        // Screens turned off by the app, either way. One that has come back by itself no longer counts.
        public static List<OffScreen> OffScreens()
        {
            lock (gate)
            {
                var active = Describe(Query());
                Sync(active);
                Standby.Sync(id => DeviceOf(active, id));
                var all = new List<OffScreen>(off);
                all.AddRange(Standby.Screens);
                return all;
            }
        }

        // keepWindows: use the monitor's standby command instead of taking the screen off the desktop.
        public static bool TurnOff(OffScreen screen, bool keepWindows, out string error)
        {
            lock (gate)
            {
                error = null;
                if (closing) { error = "Display Control is closing."; return false; }
                var layout = Query();
                var targets = Describe(layout);
                Sync(targets);
                var skip = new List<int>();
                int lit = 0;   // other screens someone can actually see
                for (int i = 0; i < targets.Count; i++)
                    if (Same(targets[i].Id, screen.Id)) skip.Add(i);
                    else if (!Standby.IsAsleep(targets[i].Id)) lit++;
                if (skip.Count == 0) { error = "Windows isn't using this screen."; return false; }
                if (lit == 0) { error = "It's the only screen that's on."; return false; }

                if (keepWindows)
                {
                    if (Standby.IsAsleep(screen.Id) || Standby.Sleep(screen, targets[skip[0]].Device)) return true;
                    error = "The monitor didn't accept the command.";
                    return false;
                }

                if (off.Count == 0) { full = layout; fullTargets = targets; }
                // Recorded first: if the app is killed right after the switch, the next start still knows.
                off.Add(screen);
                Remember();
                int result = Apply(layout.Without(skip));
                Log.Write("Turn off " + screen.Name + ": " + (result == 0 ? "done" : "error " + result));
                if (result == 0) return true;
                off.Remove(screen);
                Remember();
                error = "Windows refused (error " + result + ").";
                return false;
            }
        }

        // A screen that doesn't come back stays on the list, so it can be tried again.
        public static bool TurnOn(string id, out string error)
        {
            lock (gate)
            {
                error = null;
                var active = Describe(Query());
                Sync(active);
                if (Standby.IsAsleep(id))
                {
                    if (Standby.Wake(id, DeviceOf(active, id))) return true;
                    error = "It didn't confirm waking up. If it stays dark, press its power button.";
                    return false;
                }
                if (Find(id) == null) return true;   // already back
                bool ok = Restore(off.FindAll(o => !Same(o.Id, id)).ConvertAll(o => o.Id), new[] { id });
                Log.Write("Turn on " + id + ": " + (ok ? "done" : "Windows can't find it"));
                if (!ok) error = "Windows can't find it. Check its cable and power button.";
                return ok;
            }
        }

        // Everything back on: "Turn all screens on", and before the app closes (nothing can be turned off after that).
        public static bool RestoreAll(bool appClosing)
        {
            lock (gate)
            {
                if (appClosing) closing = true;
                var active = Describe(Query());
                Sync(active);
                bool ok = true;
                foreach (var t in active)
                {
                    if (t.Id == null) continue;
                    // When the user asks, also wake monitors that use standby but claim to be on: some always do.
                    if (Standby.IsAsleep(t.Id)) ok &= Standby.Wake(t.Id, t.Device);
                    else if (!appClosing && Settings.Current.For(t.Id).KeepWindows) Standby.Wake(t.Id, t.Device);
                }
                if (off.Count > 0) ok &= Restore(new List<string>(), off.ConvertAll(o => o.Id));
                bool allBack = ok && Standby.Screens.Count == 0;
                Log.Write("Turn all screens on: " + (allBack ? "done" : "some didn't confirm"));
                return allBack;
            }
        }

        // The app was closed by force while screens were off: bring them back. Returns true if there were any.
        public static bool RecoverAfterCrash()
        {
            lock (gate)
            {
                var ids = Settings.Current.TurnedOff;
                var sleeping = Settings.Current.InStandby;
                if (ids.Count == 0 && sleeping.Count == 0) return false;
                if (!AllActive(ids))
                {
                    int result = Native.SetDisplayConfig(0, null, 0, null, ExtendAll);
                    Log.Write("Screens were left off last time; turning them on, result " + result);
                    if (result != 0) return true;   // keep the record and try again next time
                }
                Remember();
                var active = Describe(Query());
                foreach (var id in sleeping) Standby.Wake(id, DeviceOf(active, id));
                return true;
            }
        }

        // Puts back the original layout minus the screens that stay off. Falls back to extending across every
        // connected screen when Windows refuses, or when a screen was plugged in since and isn't in that layout.
        static bool Restore(List<string> stayOff, ICollection<string> wanted)
        {
            var skip = new List<int>();
            for (int i = 0; i < fullTargets.Count; i++) if (stayOff.Exists(x => Same(x, fullTargets[i].Id))) skip.Add(i);
            bool known = true;
            foreach (var t in Describe(Query())) if (!fullTargets.Exists(f => Same(f.Id, t.Id))) known = false;

            int result = known ? Apply(full.Without(skip)) : -1;
            bool ok = result == 0 && AllActive(wanted);
            if (!ok)
            {
                Log.Write("Saved layout not usable (" + result + "), extending to all screens");
                result = Native.SetDisplayConfig(0, null, 0, null, ExtendAll);
                if (result != 0) Log.Write("Extend failed, error " + result);
                ok = AllActive(wanted);
            }
            Sync(Describe(Query()));
            return ok;
        }

        static bool AllActive(ICollection<string> ids)
        {
            var active = Describe(Query());
            foreach (var id in ids) if (!active.Exists(t => Same(t.Id, id))) return false;
            return true;
        }

        static void Sync(List<Target> active)
        {
            if (off.RemoveAll(o => active.Exists(t => Same(t.Id, o.Id))) > 0) Remember();
        }

        static void Remember()
        {
            Settings.Current.TurnedOff = off.ConvertAll(o => o.Id);
            Settings.Current.Save();
        }

        static string DeviceOf(List<Target> active, string id)
        {
            var t = active.Find(x => Same(x.Id, id));
            return t == null ? null : t.Device;
        }

        static OffScreen Find(string id) { return off.Find(o => Same(o.Id, id)); }
        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        static int Apply(TopologyLayout l)
        {
            return Native.SetDisplayConfig((uint)l.Count, l.Paths, (uint)l.ModeCount, l.Modes, Supplied);
        }

        static TopologyLayout Query()
        {
            for (int attempt = 0; ; attempt++)
            {
                uint paths, modes;
                int e = Native.GetDisplayConfigBufferSizes(OnlyActive, out paths, out modes);
                if (e != 0) throw new InvalidOperationException("Reading the display layout failed, error " + e);
                var p = new byte[paths * TopologyLayout.PathSize];
                var m = new byte[modes * TopologyLayout.ModeSize];
                e = Native.QueryDisplayConfig(OnlyActive, ref paths, p, ref modes, m, IntPtr.Zero);
                if (e == InsufficientBuffer && attempt < 5) continue;   // a screen appeared between the two calls
                if (e != 0) throw new InvalidOperationException("Reading the display layout failed, error " + e);
                Array.Resize(ref p, (int)paths * TopologyLayout.PathSize);
                Array.Resize(ref m, (int)modes * TopologyLayout.ModeSize);
                return new TopologyLayout(p, m);
            }
        }

        static List<Target> Describe(TopologyLayout l)
        {
            var list = new List<Target>();
            for (int i = 0; i < l.Count; i++)
            {
                int path = i * TopologyLayout.PathSize;
                // DISPLAYCONFIG_TARGET_DEVICE_NAME: friendly name at 36, device path at 164.
                var target = Info(2, 420, l.Paths, path + 20);
                // DISPLAYCONFIG_SOURCE_DEVICE_NAME: GDI name at 20.
                var source = Info(1, 84, l.Paths, path);
                list.Add(new Target
                {
                    Id = target == null ? null : Monitors.ToInstancePrefix(Text(target, 164, 256)),
                    Name = target == null ? null : Text(target, 36, 128),
                    Device = source == null ? null : Text(source, 20, 64)
                });
            }
            return list;
        }

        // The request header is type, size, then the adapter and screen number copied from the path.
        static byte[] Info(int type, int size, byte[] paths, int at)
        {
            var b = new byte[size];
            BitConverter.GetBytes(type).CopyTo(b, 0);
            BitConverter.GetBytes(size).CopyTo(b, 4);
            Buffer.BlockCopy(paths, at, b, 8, 12);
            return Native.DisplayConfigGetDeviceInfo(b) == 0 ? b : null;
        }

        static string Text(byte[] b, int at, int bytes)
        {
            string s = Encoding.Unicode.GetString(b, at, bytes);
            int end = s.IndexOf('\0');
            return end >= 0 ? s.Substring(0, end) : s;
        }
    }
}
