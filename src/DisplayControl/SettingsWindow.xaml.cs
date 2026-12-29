using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace DisplayControl
{
    // Everything that used to be in the long tray menu. Changes apply straight away; there's no Save button.
    partial class SettingsWindow : Window
    {
        readonly App app;

        public SettingsWindow(App app)
        {
            this.app = app;
            InitializeComponent();
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(this);
            Closed += delegate { app.ResumeHotkeys(); };
            Nav.SelectionChanged += delegate { ShowPage(true); };
            Nav.SelectedIndex = 0;
        }

        // The screens or their state changed.
        public void Refresh()
        {
            if (Keyboard.FocusedElement is KeyBox) return;   // don't pull the box away while a hotkey is being typed
            ShowPage(false);
        }

        public void ShowAbout() { Nav.SelectedIndex = Nav.Items.Count - 1; }

        public void UpdateChanged() { if (Heading.Text == "About") ShowPage(false); }

        void ShowPage(bool moved)
        {
            var item = Nav.SelectedItem as ListBoxItem;
            if (item == null) return;
            double at = Scroll.VerticalOffset;
            // The page is rebuilt, so put keyboard focus back on the same control afterwards. A switch that's busy can't
            // take it yet; the refresh when it's done gives it back.
            var focused = Keyboard.FocusedElement as FrameworkElement;
            if (moved) focus = null;
            else if (focused != null && Rows.IsAncestorOf(focused)) focus = NameOf(focused);
            else if (focused != null && focused != this) focus = null;
            Heading.Text = (string)item.Content;
            Rows.Children.Clear();
            switch (Heading.Text)
            {
                case "Screens": Screens(); break;
                case "Hotkeys": HotkeyRows(); break;
                case "Matching": MatchingRows(); break;
                case "General": General(); break;
                case "About": About(); break;
            }
            if (focus != null && IsActive)
                foreach (var row in Rows.Children.OfType<Border>())
                    foreach (var c in ((Panel)row.Child).Children.OfType<Control>())
                        if (NameOf(c) == focus && c.IsEnabled) c.Focus();
            Scroll.ScrollToVerticalOffset(moved ? 0 : at);
            if (moved && IsVisible) Ui.Enter(Rows, 12, 150);
        }

        string focus;   // name of the control that should have keyboard focus

        static string NameOf(FrameworkElement e)
        {
            string name = AutomationProperties.GetName(e);
            return name != "" ? name : e is Button ? ((Button)e).Content as string : null;
        }

        void Screens()
        {
            int on = app.Screens.FindAll(s => !s.Off).Count;
            foreach (var s in app.Screens)
            {
                var screen = s;
                ToggleButton power = null;
                if (s.TargetId != null)
                {
                    bool? going = app.Going(s);
                    power = Switch(s.Name + " on or off", going ?? !s.Off, null);
                    power.IsEnabled = going == null && (s.Off || on > 1);
                    if (going == null && !power.IsEnabled) { power.ToolTip = "The last screen that's on can't be turned off"; ToolTipService.SetShowOnDisabled(power, true); }
                    power.Click += delegate { if (!app.TogglePower(screen)) ShowPage(false); };
                }
                string state = s.Off ? "Off"
                    : s.Soft ? "Dimmed in software: darkens the picture, not the screen's light"
                    : s.Kind == "WMI" ? "Laptop screen, controlled through Windows"
                    : !s.Controllable ? "Can't reach this screen's brightness control right now"
                    : !s.Responding ? "Not answering. Check DDC/CI is on in the monitor's menu"
                    : "Controlled over the display cable (DDC/CI)";
                Row(s.Kind == "WMI" ? "\uE7F8" : "\uE7F4", s.Name, state, power);
                if (App.OffersSoftDim(s))
                    Row("", "Dim in software", "For a monitor that doesn't answer or ignores brightness changes",
                        Switch("Dim " + s.Name + " in software", s.Soft, v => app.SetSoftDim(screen, v)));
                if (s.CanStandby && s.TargetId != null)
                {
                    var m = Settings.Current.For(s.TargetId);
                    Row("", "Keep windows in place when off", "Uses " + s.Name + "'s own standby. If it doesn't wake, press its power button.",
                        Switch("Keep windows in place when " + s.Name + " is off", m.KeepWindows, v => { m.KeepWindows = v; Settings.Current.Save(); }));
                }
            }
            Row("\uE72C", "Look for screens again", "If a screen is missing or not answering", Push("Refresh", app.RefreshScreens));
        }

        void HotkeyRows()
        {
            var switchable = app.Screens.FindAll(s => s.TargetId != null);
            foreach (var s in switchable)
            {
                var m = Settings.Current.For(s.TargetId);
                KeyRow("\uE7F4", s.Name, "Turn off or on", () => m.Hotkey, v => m.Hotkey = v);
            }
            KeyRow("\uE7E8", "Turn all screens on", "Use this if a screen stays dark", () => Settings.Current.AllOnHotkey, v => Settings.Current.AllOnHotkey = v);
            Rows.Children.Add(new TextBlock { Style = (Style)FindResource("Caption"), Text = "Click a box and press the keys you want, including Ctrl or Alt. Press Delete to clear it.", Margin = new Thickness(2, 10, 0, 0) });
        }

        void KeyRow(string icon, string title, string detail, Func<string> get, Action<string> set)
        {
            var box = new KeyBox { Text = Show(get()), Width = 170, HorizontalContentAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(box, "Hotkey for " + title);
            var caption = Row(icon, title, detail, box);
            // Released while a box is in use, so pressing a current shortcut reaches it instead of switching a screen.
            box.GotKeyboardFocus += delegate { app.PauseHotkeys(); };
            box.LostKeyboardFocus += delegate { app.ResumeHotkeys(); };
            box.Pressed = keys =>
            {
                string old = get(), problem = keys == "" ? null : Problem(keys, old);
                if (problem == null)
                {
                    set(keys);
                    if (!app.TryHotkeys(keys)) { set(old); problem = keys + " is used by another app."; }
                    else Settings.Current.Save();
                }
                box.Text = Show(get());
                caption.Text = problem ?? detail;
                caption.SetResourceReference(TextBlock.ForegroundProperty, problem == null ? "TextFillColorSecondaryBrush" : "SystemFillColorCautionBrush");
            };
        }

        static string Show(string keys) { return string.IsNullOrEmpty(keys) ? "None" : keys; }

        string Problem(string keys, string current)
        {
            if (string.Equals(keys, current, StringComparison.OrdinalIgnoreCase)) return null;
            if (string.Equals(Settings.Current.AllOnHotkey, keys, StringComparison.OrdinalIgnoreCase)) return keys + " already turns all screens on.";
            foreach (var s in app.Screens)
                if (s.TargetId != null && string.Equals(Settings.Current.For(s.TargetId).Hotkey, keys, StringComparison.OrdinalIgnoreCase)) return keys + " is already used for " + s.Name + ".";
            if (!Hotkeys.IsSafe(keys)) return keys + " may be used inside your apps. Use Ctrl+Alt with a key, or add Shift.";
            return Hotkeys.TypesCharacter(keys) ? keys + " types a character on your keyboard." : null;
        }

        void MatchingRows()
        {
            var several = app.Screens.FindAll(s => s.Controllable && !s.Off).Count > 1;
            var match = Switch("Match brightness across screens", Settings.Current.MatchBrightness, v => app.SetMatch(v));
            match.IsEnabled = several;
            Row("\uE706", "Match brightness across screens", "One level looks equally bright on every screen, once calibrated", match);
            Row("", "Calibrate brightness", "Line up a grey square on each screen by eye", Push("Calibrate", app.RunWizard, MatchWizard.CanRun(app.Screens)));
            bool laptop = app.Screens.Exists(s => s.Kind == "WMI");
            if (laptop)
            {
                var follow = Switch("Follow laptop brightness", Settings.Current.FollowLaptop, v => app.SetFollow(v));
                follow.IsEnabled = several;
                Row("\uE7F8", "Follow laptop brightness", "Other screens follow the laptop's brightness keys", follow);
            }
            Row("\uE790", "Match colours", "Make white look the same on every screen", Push("Match", app.RunColorWizard, ColorWizard.CanRun(app.Screens)));
            Row("", "Reset colours", "Put every screen's colours back as they were", Push("Reset", app.ResetColours, app.Screens.Exists(Lifecycle.HasColour)));
        }

        async void General()
        {
            var start = Switch("Start with Windows", false, null);
            start.IsEnabled = false;
            Row("\uE7E8", "Start with Windows", "Keeps hotkeys and matched colours working after you sign in", start);
            Row("\uE8A5", "Detection log", "What each screen answered. Useful when asking for help", Push("Open", app.OpenLog));
            if (Updater.Supported)
                Row("\uE896", "Check for updates", "Looks on GitHub once a day and tells you when there's a new version",
                    Switch("Check for updates", Settings.Current.CheckUpdates, v => { Settings.Current.CheckUpdates = v; Settings.Current.Save(); }));
            start.IsChecked = await app.StartsWithWindows();
            start.IsEnabled = true;
            start.Click += async delegate
            {
                start.IsEnabled = false;
                start.IsChecked = await app.ToggleStartup();
                start.IsEnabled = true;
            };
        }

        void About()
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
            var updates = app.Updates;
            Button button = null;
            if (Updater.Supported)
            {
                button = updates.Available != null ? Push("Update", app.InstallUpdate) : Push("Check now", async () => await updates.Check());
                button.IsEnabled = !updates.Busy;
            }
            Row("\uE7F4", "Display Control " + version.ToString(3), Updater.Supported && updates.Status != "" ? updates.Status : "Brightness, colour and power for every screen", button);
            Row("\uE72E", "Private", Updater.Supported ? "Collects no data. Goes online only to look for updates" : "Collects no data and never goes online by itself", null);
            Row("\uE774", "Project page", "Guides, updates and help, in your browser", Push("Open", App.OpenProjectPage));
        }

        // One settings card. Returns its small text, so a row can show a problem there.
        TextBlock Row(string icon, string title, string detail, FrameworkElement control)
        {
            var panel = new DockPanel { LastChildFill = true };
            var glyph = new TextBlock { Style = (Style)FindResource("Glyph"), Text = icon, Width = 20 };
            DockPanel.SetDock(glyph, Dock.Left);
            panel.Children.Add(glyph);
            if (control != null)
            {
                control.VerticalAlignment = VerticalAlignment.Center;
                control.Margin = new Thickness(16, 0, 0, 0);
                DockPanel.SetDock(control, Dock.Right);
                panel.Children.Add(control);
            }
            var caption = new TextBlock { Style = (Style)FindResource("Caption"), Text = detail };
            var words = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { Style = (Style)FindResource("Body"), Text = title, TextTrimming = TextTrimming.CharacterEllipsis });
            words.Children.Add(caption);
            panel.Children.Add(words);
            Rows.Children.Add(new Border { Style = (Style)FindResource("Card"), Padding = new Thickness(16, 12, 16, 12), Margin = new Thickness(0, 0, 0, 4), MinHeight = 64, Child = panel });
            return caption;
        }

        ToggleButton Switch(string name, bool on, Action<bool> changed)
        {
            var t = new ToggleButton { Style = (Style)FindResource("Switch"), IsChecked = on };
            AutomationProperties.SetName(t, name);
            if (changed != null) t.Click += delegate { changed(t.IsChecked == true); };
            return t;
        }

        static Button Push(string text, Action click, bool enabled = true)
        {
            var b = new Button { Content = text, MinWidth = 100, IsEnabled = enabled };
            b.Click += delegate { click(); };
            return b;
        }

        // Shows the shortcut that was pressed instead of typing characters. "" means clear.
        class KeyBox : TextBox
        {
            public Action<string> Pressed;

            public KeyBox()
            {
                IsReadOnly = true;
                IsReadOnlyCaretVisible = false;
                ContextMenu = null;
                SetResourceReference(StyleProperty, typeof(TextBox));
            }

            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                var mods = Keyboard.Modifiers;
                if (key == Key.F4 && mods == ModifierKeys.Alt) return;
                if ((mods & (ModifierKeys.Control | ModifierKeys.Alt)) == 0)
                {
                    if (key == Key.Delete || key == Key.Back) { e.Handled = true; Pressed(""); }
                    return;   // Tab keeps working
                }
                e.Handled = true;
                var keys = (System.Windows.Forms.Keys)KeyInterop.VirtualKeyFromKey(key);
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt || key == Key.LeftShift || key == Key.RightShift) return;
                if ((mods & ModifierKeys.Control) != 0) keys |= System.Windows.Forms.Keys.Control;
                if ((mods & ModifierKeys.Alt) != 0) keys |= System.Windows.Forms.Keys.Alt;
                if ((mods & ModifierKeys.Shift) != 0) keys |= System.Windows.Forms.Keys.Shift;
                string text = Hotkeys.Format(keys);
                if (text != null) Pressed(text);
            }
        }
    }
}
