using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DisplayControl
{
    // Per-monitor settings, keyed by Screen2.Id.
    class MonitorSettings
    {
        // Raw MCCS capabilities string; cached because fetching it takes over a second.
        public string Capabilities { get; set; }

        // Brightness-matching curve: pairs of [shared level, this monitor's %], from the match wizard.
        public List<int[]> Curve { get; set; }
        public List<int[]> SoftCurve { get; set; }   // the same while it's dimmed in software

        // Colour matching (white balance), -50..50 each. 0/0 = untouched.
        public int Warmth { get; set; }
        public int Tint { get; set; }

        // What the monitor had before colour matching first changed it, so Reset can put it back.
        public int? OriginalPreset { get; set; }
        public int[] OriginalGains { get; set; }
        public int[] GainMax { get; set; }

        // True once we've seen the monitor ignore RGB gain writes; it then gets software colour instead.
        public bool GainsUnsupported { get; set; }

        // Shortcut that turns this screen off and on. null = not assigned yet, "" = the user cleared it.
        public string Hotkey { get; set; }

        // Turn off with the monitor's own standby command, so Windows leaves its windows where they are.
        public bool KeepWindows { get; set; }

        // Darken the picture in software, for a monitor that doesn't answer or ignores brightness commands. Screens
        // Windows can't control at all always work this way.
        public bool SoftDim { get; set; }
        public bool UsedDdc { get; set; }    // it has answered over DDC/CI, so if it stops, that's probably temporary
        public int? DimLevel { get; set; }   // last software brightness, 0-100
    }

    class Settings
    {
        public bool FirstRunDone { get; set; }
        public bool FollowLaptop { get; set; }
        public bool MatchBrightness { get; set; } = true;
        public bool MoveTogether { get; set; } = true;   // one slider moves every screen
        public bool CheckUpdates { get; set; } = true;
        public DateTime? LastUpdateCheck { get; set; }   // UTC, successful ones only
        public string NotifiedUpdate { get; set; }       // the version the user has already had a notification about
        public string AllOnHotkey { get; set; }   // null = not assigned yet, "" = cleared

        // Screens currently off because of this app, so a start after a crash can turn them back on.
        public List<string> TurnedOff { get; set; } = new List<string>();   // removed from the desktop
        public List<string> InStandby { get; set; } = new List<string>();   // sent the standby command

        public Dictionary<string, MonitorSettings> Monitors { get; set; } = new Dictionary<string, MonitorSettings>(StringComparer.OrdinalIgnoreCase);

        static readonly string FilePath = Path.Combine(AppInfo.DataFolder, "settings.json");
        static readonly object gate = new object();
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        public static readonly Settings Current = Load();

        public MonitorSettings For(string id)
        {
            lock (gate)
            {
                MonitorSettings m;
                if (!Monitors.TryGetValue(id ?? "", out m)) { m = new MonitorSettings(); Monitors[id ?? ""] = m; }
                return m;
            }
        }

        static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath));
                    if (s != null)
                    {
                        s.TurnedOff = s.TurnedOff ?? new List<string>();
                        s.InStandby = s.InStandby ?? new List<string>();
                        s.Monitors = new Dictionary<string, MonitorSettings>(s.Monitors ?? new Dictionary<string, MonitorSettings>(), StringComparer.OrdinalIgnoreCase);
                        foreach (var id in new List<string>(s.Monitors.Keys)) if (s.Monitors[id] == null) s.Monitors.Remove(id);
                        return s;
                    }
                }
            }
            catch (Exception e) { Log.Write("Settings unreadable, starting fresh: " + e.Message); }
            return new Settings();
        }

        // Safe to call from any thread. Writes to a temp file first so a crash can't leave half a file.
        public void Save()
        {
            lock (gate)
            {
                try
                {
                    Directory.CreateDirectory(AppInfo.DataFolder);
                    string tmp = FilePath + ".tmp";
                    File.WriteAllText(tmp, JsonSerializer.Serialize(this, Options));
                    File.Move(tmp, FilePath, true);
                }
                catch (Exception e) { Log.Write("Couldn't save settings: " + e.Message); }
            }
        }
    }
}
