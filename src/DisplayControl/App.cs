using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace DisplayControl
{
    class App : ApplicationContext
    {
        const string RunKey = Lifecycle.RunKey;
        const string RunName = Lifecycle.RunName;
        const string OldRunName = "BrightnessControl";   // the app's name before 1.0.1
        const string StartupTaskId = "DisplayControlStartup";   // must match Package.appxmanifest
        const string RepoUrl = "https://github.com/riyajkm/display-control";
        const string DownloadUrl = RepoUrl + "/releases/latest";

        readonly NotifyIcon tray;
        readonly Control ui = new Control();   // never shown; background threads use it to get back to this one
        readonly FlyoutWindow panel;
        readonly TrayMenu menu = new TrayMenu();
        SettingsWindow settings;               // null while closed
        readonly System.Windows.Forms.Timer refreshDelay = new System.Windows.Forms.Timer();
        List<Screen2> screens = new List<Screen2>();
        readonly Hotkeys hotkeys = new Hotkeys();
        readonly System.Windows.Forms.Timer recheck = new System.Windows.Forms.Timer { Interval = 5000 };
        readonly List<ToolStripItem> powerItems = new List<ToolStripItem>();
        bool switching;                  // a screen is being turned off or on
        Action afterDetect;              // an on/off request that arrived during detection
        string hotkeysApplied;
        bool editingHotkeys;
        bool detecting, detectAgain, wizardOpen;   // wizardOpen covers both match wizards

        public readonly Updater Updates = new Updater();
        readonly System.Windows.Forms.Timer updateTimer = new System.Windows.Forms.Timer { Interval = 60000 };
        bool updateBalloon;              // the notification on screen is about an update

        public App()
        {
            IntPtr forceHandle = ui.Handle;   // create it now, so BeginInvoke works from the start
            Dimmer.Init(ui);
            Ui.Init(e => { Log.Write("Unexpected error: " + e); NotifyError(); });
            panel = new FlyoutWindow { PowerClicked = TogglePower, Going = Going, SoftDimClicked = s => SetSoftDim(s, true), SettingsClicked = OpenSettings, UpdateClicked = InstallUpdate };

            menu.Items.Add("Open", null, delegate { ShowPanel(Cursor.Position); });
            menu.Items.Add(new ToolStripSeparator { Name = "power" });   // screens go below this; see UpdatePowerMenu
            menu.Items.Add("Turn all screens on", null, delegate { TurnAllOn(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Settings", null, delegate { OpenSettings(); });
            menu.Items.Add("Exit", null, delegate { ExitThread(); });
            menu.Opening += delegate { UpdatePowerMenu(); };

            tray = new NotifyIcon
            {
                Icon = MakeIcon(),
                Text = "Display Control",
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) Toggle(); };

            tray.BalloonTipClicked += delegate { if (updateBalloon) { updateBalloon = false; OpenSettings(); settings.ShowAbout(); } };
            tray.BalloonTipClosed += delegate { updateBalloon = false; };

            Updates.Changed = delegate
            {
                panel.ShowUpdate(Updates.Available == null ? null : Updates.Available.Version.ToString());
                if (settings != null) settings.UpdateChanged();
            };
            // First a minute after starting, so it never slows down signing in; then hourly looks at whether a day has passed.
            bool first = true;
            updateTimer.Tick += delegate
            {
                updateTimer.Interval = 3600000;
                if (first && Updater.Supported) Updater.CleanUp();
                var last = Settings.Current.LastUpdateCheck;
                bool due = first || last == null || Math.Abs((DateTime.UtcNow - last.Value).TotalHours) >= 24;
                first = false;
                if (due) LookForUpdate();
            };
            if (Updater.Supported) updateTimer.Start();

            refreshDelay.Tick += delegate { refreshDelay.Stop(); RefreshScreens(); };
            SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            LaptopWatcher.Changed += OnLaptopChanged;
            // Monitors need a few seconds after waking before they answer brightness reads.
            recheck.Tick += delegate { recheck.Stop(); foreach (var s in screens) if (!s.Off) s.Refresh(); };
            MigrateStartup();
            if (Settings.Current.FollowLaptop) LaptopWatcher.Start();
            RefreshScreens();
        }

        // Background work gets back to the UI thread here. Work still running when the app closes has nothing left
        // to update, so it's dropped.
        void OnUi(MethodInvoker action)
        {
            try { ui.BeginInvoke(action); }
            catch (InvalidOperationException) { }   // the app has just closed
        }

        async void LookForUpdate()
        {
            if (!Settings.Current.CheckUpdates || !await Updates.Check()) return;
            string version = Updates.Available.Version.ToString();
            if (Settings.Current.NotifiedUpdate == version) return;   // once is enough; the panel keeps showing it
            Settings.Current.NotifiedUpdate = version;
            Settings.Current.Save();
            updateBalloon = true;
            tray.ShowBalloonTip(10000, "Display Control " + version + " is available", "Click here to update.", ToolTipIcon.Info);
        }

        public async void InstallUpdate()
        {
            if (Updates.Available == null) return;
            if (wizardOpen) { tray.ShowBalloonTip(5000, "Finish matching first", "Then choose Update again.", ToolTipIcon.Info); return; }
            if (!Updater.Installed) { OpenInBrowser(DownloadUrl); return; }   // unzipped copy: nothing for the setup to replace
            OpenSettings();
            settings.ShowAbout();   // shows the progress
            await Updates.Install(() => !wizardOpen);
        }

        // An unexpected error was caught and logged. Say so once per run; the app keeps working.
        bool errorShown;
        public void NotifyError()
        {
            if (errorShown) return;
            errorShown = true;
            OnUi(delegate
            {
                tray.ShowBalloonTip(6000, "Display Control hit a problem",
                    "It's still running. Details are in the detection log (Settings > General > Detection log).", ToolTipIcon.Warning);
            });
        }

        // "DisplayControl.exe --exit" (the installer, before updating): close cleanly, which also removes
        // software colour adjustments. Called on any thread.
        public void ExitFromSignal()
        {
            OnUi(delegate { Log.Write("Closing on request"); ExitThread(); });
        }

        // "DisplayControl.exe --uninstall": put matched colours back on every monitor, remove the startup
        // entry, then close once the monitors have finished restoring (at most ~20 s). Called on any thread.
        public void UninstallFromSignal()
        {
            OnUi(delegate
            {
                panel.Hide();
                Lifecycle.RemoveStartup();
                if (screens.Exists(s => s.Off))
                {
                    // Colours can only be put back on a screen that's on and has had time to wake up.
                    SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
                    refreshDelay.Stop();
                    WakeEverything();
                    Thread.Sleep(4000);
                    Monitors.Release(screens);
                    screens = Monitors.Detect();
                    foreach (var s in screens) s.LoadCapabilities();
                }
                Lifecycle.ResetAllColours(screens);
                var started = DateTime.Now;
                var wait = new System.Windows.Forms.Timer { Interval = 250 };
                wait.Tick += delegate
                {
                    if (!Lifecycle.AllIdle(screens) && (DateTime.Now - started).TotalSeconds < 20) return;
                    wait.Stop();
                    ExitThread();
                };
                wait.Start();
            });
        }

        // Called (on any thread) when someone starts the app while it's already running.
        public void ShowFromOtherInstance()
        {
            OnUi(delegate { ShowPanel(TrayCorner()); });
        }

        static Point TrayCorner()
        {
            var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            return new Point(b.Right - 1, b.Bottom - 1);
        }

        // Display changes arrive in bursts (plug-in, resolution, sleep); detect once things settle.
        void OnDisplaySettingsChanged(object sender, EventArgs e)
        {
            OnUi(delegate { ScheduleRefresh(800); });
        }

        // Monitors take a few seconds to answer DDC/CI after the PC wakes up.
        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Resume) OnUi(delegate { ScheduleRefresh(4000); });
        }

        // Light/dark theme switched in Windows settings.
        void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color && e.Category != UserPreferenceCategory.Accessibility) return;
            OnUi(delegate
            {
                bool changed = Theme.Refresh();
                // After WPF's theme code, which puts its own background on every window.
                panel.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, (Action)delegate { Ui.DressFlyout(panel); });
                if (!changed) return;
                var old = tray.Icon;
                tray.Icon = MakeIcon();
                old.Dispose();
            });
        }

        void OnLaptopChanged(int value)
        {
            if (!Settings.Current.FollowLaptop) return;
            OnUi(delegate { panel.FollowLaptop(value); });
        }

        void ScheduleRefresh(int ms)
        {
            refreshDelay.Stop();
            refreshDelay.Interval = ms;
            refreshDelay.Start();
        }

        // Detection does slow DDC/CI reads, so it runs on the thread pool. Old handles are released first
        // so the old and new handles never talk to the same monitor at once.
        bool crashChecked;
        int lookAgain;   // detections repeated for a screen that could be controlled before
        public void RefreshScreens()
        {
            if (detecting || wizardOpen || switching) { detectAgain = true; return; }
            detecting = true;
            Monitors.Release(screens);
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Screen2> found;
                bool recovered = false;
                if (!crashChecked)
                {
                    crashChecked = true;
                    try { recovered = DisplayTopology.RecoverAfterCrash(); }
                    catch (Exception e) { Log.Write("Couldn't check for screens left off: " + e.Message); }
                }
                try { found = Monitors.Detect(); }
                catch (Exception e) { Log.Write("Detection failed: " + e); found = new List<Screen2>(); }
                OnUi(delegate
                {
                    try
                    {
                        var before = screens;
                        screens = KeepOrder(found, before);
                        foreach (var s in screens)
                        {
                            var old = before.Find(b => string.Equals(b.Id, s.Id, StringComparison.OrdinalIgnoreCase));
                            if (old != null) s.TakeOver(old);
                            bool ignored = s.Unresponsive;
                            s.StatusChanged += x =>
                            {
                                if (x.Unresponsive == ignored) return;
                                ignored = x.Unresponsive;
                                OnUi(delegate { if (settings != null) settings.Refresh(); });   // it offers software dimming then
                            };
                        }
                        bool lost = screens.Exists(s => s.Kind == "None" && !s.Soft && !s.Off);
                        if (!lost) lookAgain = 0;
                        else if (lookAgain++ < 3) ScheduleRefresh(5000);
                        foreach (var s in screens) s.LoadCapabilities();
                        ApplyHotkeys();
                        Dimmer.Sync(screens);
                        ColorBalance.ReapplySoftware(screens);   // gamma ramps don't survive display changes
                        panel.Build(screens);
                        panel.Move();
                        if (settings != null) settings.Refresh();
                        tray.Text = "Display Control - " + screens.Count + " screen" + (screens.Count == 1 ? "" : "s");
                    }
                    finally { detecting = false; }   // an error here must not stop all later detection
                    if (recovered) recheck.Start();
                    RescueIfAllDark();
                    var waiting = afterDetect;
                    afterDetect = null;
                    if (waiting != null) waiting();
                    if (!switching) MarkSwitch(null, false);   // the request turned out to be impossible
                    if (detectAgain) { detectAgain = false; RefreshScreens(); }
                    else if (!Settings.Current.FirstRunDone) FirstRun();
                });
            });
        }

        // Show the panel once so people can see where the app went, and point at the tray icon.
        void FirstRun()
        {
            Settings.Current.FirstRunDone = true;
            Settings.Current.Save();
            ShowPanel(TrayCorner());
            tray.ShowBalloonTip(8000, "Display Control is running",
                "Click the monitor icon in the taskbar to control your screens. Don't see it? Click ^ next to the clock and drag it onto the taskbar.",
                ToolTipIcon.Info);
        }

        // Screens keep their place in the panel when one is turned off and on; new ones go last.
        static List<Screen2> KeepOrder(List<Screen2> found, List<Screen2> before)
        {
            Func<Screen2, int> place = s =>
            {
                int i = before.FindIndex(b => string.Equals(b.Id, s.Id, StringComparison.OrdinalIgnoreCase));
                return i < 0 ? int.MaxValue : i;
            };
            return found.OrderBy(place).ToList();
        }

        string switchId;     // the screen being switched, "*" for all, null for none
        bool switchTo;

        void MarkSwitch(string id, bool on)
        {
            if (switchId == id && switchTo == on) return;
            switchId = id;
            switchTo = on;
            RefreshWindows();
        }

        // Where a screen's switch is heading (true = on), or null when it isn't being switched.
        public bool? Going(Screen2 s)
        {
            if (switchId == null || s.TargetId == null) return null;
            if (switchId == "*") return s.Off ? true : (bool?)null;
            return string.Equals(switchId, s.TargetId, StringComparison.OrdinalIgnoreCase) ? switchTo : (bool?)null;
        }

        // Panel button, tray menu and hotkey all come here.
        // Returns false when nothing will happen, so the switch that was clicked can go back.
        public bool TogglePower(Screen2 clicked)
        {
            string id = clicked.TargetId;
            if (id == null || switching || wizardOpen) return false;
            if (detecting)
            {
                afterDetect = delegate { TogglePower(clicked); };
                MarkSwitch(id, clicked.Off);
                return true;
            }
            var s = screens.Find(x => string.Equals(x.TargetId, id, StringComparison.OrdinalIgnoreCase));
            if (s == null) return false;
            if (!s.Off && screens.FindAll(x => !x.Off).Count < 2)
            {
                tray.ShowBalloonTip(4000, "Screen left on", s.Name + " is the only screen that's on.", ToolTipIcon.Info);
                return false;
            }

            bool turnOn = s.Off, keepWindows = s.CanStandby && Settings.Current.For(id).KeepWindows;
            var record = new DisplayTopology.OffScreen { Id = id, Name = s.BaseName, Bounds = s.Bounds };
            MarkSwitch(id, turnOn);
            Switch(delegate
            {
                string error;
                bool ok;
                try { ok = turnOn ? DisplayTopology.TurnOn(id, out error) : DisplayTopology.TurnOff(record, keepWindows, out error); }
                catch (Exception e) { Log.Write("Switching " + s.Name + " failed: " + e); ok = false; error = e.Message; }
                return delegate
                {
                    if (ok) s.Off = !turnOn;
                    if (!ok) tray.ShowBalloonTip(6000, "Couldn't turn " + (turnOn ? "on " : "off ") + s.Name, error, ToolTipIcon.Warning);
                };
            });
            return true;
        }

        // The way back if anything is dark, so unlike TogglePower it also works while a wizard is open.
        void TurnAllOn()
        {
            if (switching) return;
            MarkSwitch("*", true);
            if (detecting) { afterDetect = TurnAllOn; return; }
            Switch(delegate
            {
                bool ok = false;
                try { ok = DisplayTopology.RestoreAll(false); }
                catch (Exception e) { Log.Write("Turning all screens on failed: " + e); }
                return delegate
                {
                    if (ok) foreach (var s in screens) s.Off = false;
                    else tray.ShowBalloonTip(6000, "Some screens didn't come back", "Check their cables and power buttons, or press Win+P and choose Extend.", ToolTipIcon.Warning);
                };
            });
        }

        // Runs one switch at a time in the background. work must not throw; what it returns runs on the UI thread.
        void Switch(Func<Action> work)
        {
            switching = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                var finish = work();
                OnUi(delegate
                {
                    switching = false;
                    detectAgain = false;   // covered by the refresh below
                    ScheduleRefresh(800);
                    recheck.Stop();
                    recheck.Start();
                    finish();
                    MarkSwitch(null, false);
                });
            });
        }

        // Before closing: nobody should be left with a dark screen and no app to turn it on.
        static void WakeEverything()
        {
            try { DisplayTopology.RestoreAll(true); }
            catch (Exception e) { Log.Write("Turning screens back on failed: " + e); }
        }

        // The last lit screen was unplugged or switched off by hand while the others were off: bring them back.
        // Once only, until a screen is lit again, so a monitor that won't wake can't cause a loop.
        bool rescued;
        void RescueIfAllDark()
        {
            bool dark = screens.Count > 0 && screens.TrueForAll(s => s.Off);
            if (dark && !rescued) { Log.Write("No screen is on; turning all on"); TurnAllOn(); }
            rescued = dark;
        }

        // New screens get the next free Ctrl+Alt+number, left to right.
        void ApplyHotkeys()
        {
            if (editingHotkeys) return;
            var switchable = screens.FindAll(s => s.TargetId != null);
            bool useful = switchable.Count > 1 || switchable.Exists(s => s.Off);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in switchable) used.Add(Settings.Current.For(s.TargetId).Hotkey ?? "");
            bool assigned = false;
            if (useful && Settings.Current.AllOnHotkey == null) { Settings.Current.AllOnHotkey = Hotkeys.NextDefault(used, 0, 0); assigned = true; }
            used.Add(Settings.Current.AllOnHotkey ?? "");
            if (switchable.Count > 1)
                foreach (var s in switchable.OrderBy(x => x.Bounds.Left).ThenBy(x => x.Bounds.Top))
                {
                    var m = Settings.Current.For(s.TargetId);
                    if (m.Hotkey != null) continue;
                    m.Hotkey = Hotkeys.NextDefault(used, 1, 9);
                    used.Add(m.Hotkey);
                    assigned = true;
                }
            if (assigned) Settings.Current.Save();

            var wanted = new List<KeyValuePair<string, Action>>();
            if (useful)
            {
                wanted.Add(new KeyValuePair<string, Action>(Settings.Current.AllOnHotkey, TurnAllOn));
                foreach (var s in switchable)
                {
                    var screen = s;
                    wanted.Add(new KeyValuePair<string, Action>(Settings.Current.For(s.TargetId).Hotkey, delegate { TogglePower(screen); }));
                }
            }
            // Detection runs often; only touch the shortcuts (and only warn) when something changed.
            string key = string.Join("|", switchable.Select(s => s.TargetId + "=" + Settings.Current.For(s.TargetId).Hotkey)) + "|" + Settings.Current.AllOnHotkey + "|" + useful;
            if (key == hotkeysApplied) return;
            hotkeysApplied = key;
            var refused = hotkeys.Apply(wanted);
            if (refused.Count > 0)
                tray.ShowBalloonTip(6000, "Hotkey not available", string.Join(", ", refused) + " is used by another app. Choose a different one under Settings > Hotkeys.", ToolTipIcon.Warning);
        }

        // While a new shortcut is being typed in Settings, so pressing a current one doesn't switch a screen.
        public void PauseHotkeys()
        {
            editingHotkeys = true;
            hotkeys.Clear();
            hotkeysApplied = null;
        }

        public void ResumeHotkeys()
        {
            if (!editingHotkeys) return;
            editingHotkeys = false;
            ApplyHotkeys();
        }

        public bool TryHotkeys(string keys) { return keys == "" || hotkeys.IsFree(keys); }

        public List<Screen2> Screens { get { return screens; } }

        public void OpenSettings()
        {
            if (settings == null)
            {
                settings = new SettingsWindow(this);
                settings.Closed += delegate { settings = null; };
                settings.Show();
            }
            if (settings.WindowState == System.Windows.WindowState.Minimized) settings.WindowState = System.Windows.WindowState.Normal;
            settings.Activate();
        }

        void RefreshWindows()
        {
            panel.Refresh();
            if (settings != null) settings.Refresh();
        }

        void UpdatePowerMenu()
        {
            foreach (var i in powerItems) { menu.Items.Remove(i); i.Dispose(); }
            powerItems.Clear();
            int at = menu.Items.IndexOfKey("power") + 1, on = screens.FindAll(s => !s.Off).Count;
            foreach (var s in screens)
            {
                if (s.TargetId == null) continue;
                var screen = s;
                var item = new ToolStripMenuItem((s.Off ? "Turn on " : "Turn off ") + s.Name.Replace("&", "&&"), null, delegate { TogglePower(screen); });
                item.ShortcutKeyDisplayString = Settings.Current.For(s.TargetId).Hotkey;
                item.Enabled = s.Off || on > 1;
                menu.Items.Insert(at++, item);
                powerItems.Add(item);
            }
        }

        void Toggle()
        {
            if (panel.IsVisible) { panel.Hide(); return; }
            // Clicking the tray icon while open hides the panel (via Deactivate) just before this runs;
            // treat that click as "close" rather than reopening.
            if ((DateTime.Now - panel.LastHidden).TotalMilliseconds < 300) return;
            ShowPanel(Cursor.Position);
        }

        void ShowPanel(Point anchor)
        {
            // Re-read every screen: picks up monitors that weren't answering and brightness changed elsewhere.
            if (!detecting)
            {
                foreach (var s in screens) if (!s.Off) s.Refresh();
                if (screens.Exists(s => s.Off && s.Kind == "DDC")) ScheduleRefresh(300);   // in standby: its own button may have woken it
                ColorBalance.ReapplySoftware(screens);   // in case other software (or Night Light) replaced it
            }
            panel.ShowAt(anchor);
        }

        public void SetMatch(bool on)
        {
            Settings.Current.MatchBrightness = on;
            Settings.Current.Save();
            panel.Refresh();
        }

        // Offered for monitors that don't answer or ignore brightness commands.
        public static bool OffersSoftDim(Screen2 s)
        {
            if (s.Off || s.TargetId == null || !string.Equals(s.Id, s.TargetId, StringComparison.OrdinalIgnoreCase)) return false;
            if (s.Kind == "None") return Settings.Current.For(s.Id).UsedDdc;   // not dimmed automatically, so there's a choice
            return s.Kind == "DDC" && (s.Soft || !s.Responding || s.Unresponsive);
        }

        public void SetSoftDim(Screen2 s, bool on)
        {
            var m = Settings.Current.For(s.Id);
            m.SoftDim = on;
            m.DimLevel = null;   // start at full brightness, not at a level from long ago
            Settings.Current.Save();
            RefreshScreens();
        }

        public void SetFollow(bool on)
        {
            Settings.Current.FollowLaptop = on;
            Settings.Current.Save();
            if (on) LaptopWatcher.Start();
            else LaptopWatcher.Stop();
        }

        // The wizards need screens that answer. While they're being looked up or switched, open the wizard after that.
        bool WaitForScreens(MethodInvoker wizard)
        {
            if (Updates.Installing)
            {
                tray.ShowBalloonTip(5000, "Display Control is updating", "Match your screens after it has restarted.", ToolTipIcon.Info);
                return true;
            }
            if (!detecting && !switching && !refreshDelay.Enabled) return false;
            if (afterDetect == null) afterDetect = delegate { OnUi(wizard); };
            return true;
        }

        public void RunWizard()
        {
            if (wizardOpen || WaitForScreens(RunWizard) || !MatchWizard.CanRun(screens)) return;
            panel.Hide();
            wizardOpen = true;
            using (var w = new MatchWizard(screens)) { Ui.DressForm(w); w.ShowDialog(); }
            wizardOpen = false;
            RefreshWindows();
            if (detectAgain) { detectAgain = false; RefreshScreens(); }
        }

        public void RunColorWizard()
        {
            if (wizardOpen || WaitForScreens(RunColorWizard) || !ColorWizard.CanRun(screens)) return;
            panel.Hide();
            wizardOpen = true;
            using (var w = new ColorWizard(screens)) { Ui.DressForm(w); w.ShowDialog(); }
            wizardOpen = false;
            RefreshWindows();
            // Re-detecting releases the monitors, which drops queued work - give colour restores time to finish.
            if (detectAgain) { detectAgain = false; ScheduleRefresh(8000); }
        }

        public void ResetColours()
        {
            // A screen that's off can't be put back now; keep its values so it can be reset once it's on.
            foreach (var s in screens) if (!s.Off) ColorBalance.Reset(s);
            var skipped = screens.FindAll(s => s.Off && Lifecycle.HasColour(s));
            if (skipped.Count > 0)
                tray.ShowBalloonTip(5000, "Some colours not reset", "Turn on " + string.Join(", ", skipped.Select(s => s.Name)) + " and choose Reset colours again.", ToolTipIcon.Info);
        }

        // Notepad first: the .log file association is sometimes broken (opening it silently does nothing).
        // Then the association, then File Explorer with the file selected.
        public void OpenLog()
        {
            if (!File.Exists(Log.FilePath)) Log.Write("Log created");
            string quoted = "\"" + Log.FilePath + "\"";
            var attempts = new[]
            {
                new ProcessStartInfo("notepad.exe", quoted) { UseShellExecute = true },
                new ProcessStartInfo(Log.FilePath) { UseShellExecute = true },
                new ProcessStartInfo("explorer.exe", "/select," + quoted) { UseShellExecute = true }
            };
            Exception last = null;
            foreach (var start in attempts)
            {
                try { Process.Start(start); return; }
                catch (Exception e) { last = e; }
            }
            MessageBox.Show("Couldn't open " + Log.FilePath + "\n\n" + last.Message, "Display Control");
        }

        public static void OpenProjectPage() { OpenInBrowser(RepoUrl); }

        static void OpenInBrowser(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception e) { Log.Write("Couldn't open the project page: " + e.Message); }
        }

        // Someone who had "Start with Windows" on under the old name keeps it, pointing at this exe.
        static void MigrateStartup()
        {
            if (AppInfo.IsPackaged) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null || k.GetValue(OldRunName) == null) return;
                    k.DeleteValue(OldRunName, false);
                    k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    Log.Write("Start with Windows moved to the new name");
                }
            }
            catch (Exception e) { Log.Write("Couldn't move Start with Windows: " + e.Message); }
        }

        // Packaged (Store) builds use the manifest's StartupTask, which shows up in Settings > Apps > Startup.
        // The plain exe uses the classic Run key.
        public async Task<bool> StartsWithWindows()
        {
            try
            {
                if (AppInfo.IsPackaged)
                {
                    var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                    return task.State == Windows.ApplicationModel.StartupTaskState.Enabled || task.State == Windows.ApplicationModel.StartupTaskState.EnabledByPolicy;
                }
                else
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue(RunName) != null;
                }
            }
            catch (Exception e) { Log.Write("Startup state unavailable: " + e.Message); return false; }
        }

        public async Task<bool> ToggleStartup()
        {
            try
            {
                if (AppInfo.IsPackaged)
                {
                    var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
                    if (task.State == Windows.ApplicationModel.StartupTaskState.Enabled) task.Disable();
                    else
                    {
                        var state = await task.RequestEnableAsync();
                        if (state == Windows.ApplicationModel.StartupTaskState.DisabledByUser)
                            MessageBox.Show("Starting with Windows was turned off in Settings. Turn it back on under Settings > Apps > Startup.", "Display Control");
                    }
                }
                else
                {
                    using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                    {
                        if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                        else k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    }
                }
            }
            catch (Exception e) { Log.Write("Couldn't change startup: " + e.Message); }
            return await StartsWithWindows();
        }

        // Sun icon, white on a dark taskbar and near-black on a light one.
        static Icon MakeIcon()
        {
            var color = Theme.TaskbarDark ? Color.White : Color.FromArgb(28, 28, 28);
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.Clear(Color.Transparent);
                    using (var pen = new Pen(color, 2.6f) { LineJoin = LineJoin.Round })
                    using (var b = new SolidBrush(color))
                    {
                        // Monitor outline with a stand, and a small sun on the screen.
                        g.DrawRectangle(pen, 2.3f, 3.3f, 27.4f, 18.4f);
                        g.FillRectangle(b, 14.5f, 21.5f, 3f, 4.5f);
                        g.FillRectangle(b, 9f, 26f, 14f, 2.6f);
                        g.FillEllipse(b, 12f, 8.5f, 8f, 8f);
                        using (var ray = new Pen(color, 1.8f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                            for (int i = 0; i < 8; i++)
                            {
                                double a = i * Math.PI / 4;
                                g.DrawLine(ray, 16 + (float)Math.Cos(a) * 6f, 12.5f + (float)Math.Sin(a) * 6f,
                                                16 + (float)Math.Cos(a) * 7.2f, 12.5f + (float)Math.Sin(a) * 7.2f);
                            }
                    }
                }
                IntPtr h = bmp.GetHicon();
                var icon = (Icon)Icon.FromHandle(h).Clone();
                Native.DestroyIcon(h);
                return icon;
            }
        }

        protected override void ExitThreadCore()
        {
            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            LaptopWatcher.Changed -= OnLaptopChanged;
            LaptopWatcher.Stop();
            panel.Hide();
            if (settings != null) settings.Close();
            hotkeys.Dispose();
            refreshDelay.Stop();
            updateTimer.Stop();
            recheck.Stop();
            WakeEverything();
            ColorBalance.RemoveSoftware(screens);
            Dimmer.Clear();
            tray.Visible = false;
            tray.Dispose();
            Monitors.Release(screens);
            base.ExitThreadCore();
        }
    }
}
