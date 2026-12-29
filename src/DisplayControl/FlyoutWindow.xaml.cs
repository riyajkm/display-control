using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DisplayControl
{
    // The panel opened from the tray icon.
    partial class FlyoutWindow : Window
    {
        class Preset
        {
            public string Name, Icon;
            public int Level;
            public Button Tile;
        }

        readonly Preset[] presets =
        {
            new Preset { Name = "Night", Icon = "\uE708", Level = 20 },
            new Preset { Name = "Evening", Icon = "\uEC8A", Level = 45 },
            new Preset { Name = "Day", Icon = "\uE706", Level = 75 },
            new Preset { Name = "Max", Icon = "\uE945", Level = 100 }
        };

        readonly List<ScreenCard> cards = new List<ScreenCard>();
        readonly HashSet<string> expanded = new HashSet<string>();
        List<Screen2> screens = new List<Screen2>();
        IntPtr handle;
        System.Drawing.Point? anchor;   // where it was opened, in real pixels

        public DateTime LastHidden = DateTime.MinValue;
        public Func<Screen2, bool> PowerClicked;
        public Func<Screen2, bool?> Going;
        public Action<Screen2> SoftDimClicked;
        public Action SettingsClicked, UpdateClicked;

        public FlyoutWindow()
        {
            InitializeComponent();
            foreach (var p in presets)
            {
                var preset = p;
                p.Tile = new Button { Style = (Style)FindResource("Tile"), Content = p.Icon };
                AutomationProperties.SetName(p.Tile, p.Name + ", " + p.Level + "%");
                p.Tile.Click += delegate { SetAll(preset.Level); };
                var label = new TextBlock { Style = (Style)FindResource("Caption"), Text = p.Name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
                var cell = new StackPanel { Margin = new Thickness(4, 0, 4, 0) };
                cell.Children.Add(p.Tile);
                cell.Children.Add(label);
                Tiles.Children.Add(cell);
            }
            Together.IsChecked = Settings.Current.MoveTogether;
            Together.Click += delegate { Settings.Current.MoveTogether = Together.IsChecked == true; Settings.Current.Save(); };
            Gear.Click += delegate { Hide(); if (SettingsClicked != null) SettingsClicked(); };
            UpdateButton.Click += delegate { Hide(); if (UpdateClicked != null) UpdateClicked(); };
            Deactivated += delegate { if (IsVisible) Hide(); };
            IsVisibleChanged += delegate { if (!IsVisible) LastHidden = DateTime.Now; };
            Loaded += delegate { Ui.DressFlyout(this); };
            System.Windows.Forms.Integration.ElementHost.EnableModelessKeyboardInterop(this);

            handle = new WindowInteropHelper(this).EnsureHandle();
            HwndSource.FromHwnd(handle).AddHook(Hook);
            Ui.DressFlyout(this);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            // Esc closes the panel, unless it's closing an open list.
            var combo = Keyboard.FocusedElement as DependencyObject;
            while (combo != null && !(combo is ComboBox)) combo = ItemsControl.ItemsControlFromItemContainer(combo);
            if (e.Key == Key.Escape && (combo == null || !((ComboBox)combo).IsDropDownOpen)) { Hide(); e.Handled = true; }
            base.OnPreviewKeyDown(e);
        }

        public void Build(List<Screen2> found)
        {
            screens = found;
            // Detection runs while people use the panel, so a screen that's still there keeps its card: a drag, an open
            // list and keyboard focus all carry on.
            var before = new List<ScreenCard>(cards);
            foreach (var c in before) c.Screen.StatusChanged -= OnStatus;
            cards.Clear();
            Message.Text = "No screens found. Open Settings and choose Refresh.";
            Message.Visibility = screens.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            int controllable = 0;
            foreach (var s in screens)
            {
                if (s.Controllable || s.Off) controllable++;
                string id = s.Id;
                var card = before.Find(c => c.Screen.Id == id && c.Screen.Kind == s.Kind);
                if (card != null) card.Attach(s);
                else
                {
                    card = new ScreenCard(s) { Changed = OnMoved, PowerClicked = PowerClicked, Going = Going, SoftDimClicked = SoftDimClicked, LastOn = () => screens.FindAll(x => !x.Off).Count < 2 };
                    card.Expanded = open => { if (open) expanded.Add(id); else expanded.Remove(id); };
                    card.Display(s.Brightness);
                }
                cards.Add(card);
            }
            foreach (var c in cards)
            {
                c.Screen.StatusChanged += OnStatus;
                c.Update();
                if (expanded.Contains(c.Screen.Id) && !c.Open) c.ShowExtras(true);
            }
            bool same = before.Count == cards.Count;
            for (int i = 0; same && i < cards.Count; i++) same = before[i] == cards[i];
            if (!same)
            {
                Cards.Children.Clear();
                foreach (var c in cards) Cards.Children.Add(c);
            }
            Tiles.Visibility = controllable > 0 ? Visibility.Visible : Visibility.Collapsed;
            Together.Visibility = TogetherLabel.Visibility = controllable > 1 ? Visibility.Visible : Visibility.Collapsed;
            MarkPreset();
        }

        // null hides the line.
        public void ShowUpdate(string version)
        {
            UpdateCard.Visibility = version == null ? Visibility.Collapsed : Visibility.Visible;
            UpdateText.Text = "Version " + version + " is available";
            AutomationProperties.SetName(UpdateButton, "Update to version " + version);
        }

        // State changed without a new detection: a switch finished, matching was turned on, settings changed.
        public void Refresh()
        {
            Together.IsChecked = Settings.Current.MoveTogether;
            foreach (var c in cards) c.Update();
            MarkPreset();
        }

        void OnStatus(Screen2 s)
        {
            Dispatcher.BeginInvoke((Action)delegate
            {
                var card = cards.Find(c => c.Screen == s);
                if (card == null) return;
                card.Update();
                if (expanded.Contains(s.Id) && !card.Open) card.ShowExtras(true);   // its settings have just loaded
                MarkPreset();
            });
        }

        // With Move together on, one slider sets a shared level and each screen gets its own % for it.
        void OnMoved(ScreenCard moved)
        {
            if (Settings.Current.MoveTogether)
            {
                int level = Matching.ToLevel(Matching.CurveFor(moved.Screen), moved.Value);
                foreach (var c in cards) if (c != moved) c.Push(Matching.ToPercent(Matching.CurveFor(c.Screen), level));
            }
            MarkPreset();
        }

        public void SetAll(int level)
        {
            foreach (var c in cards) c.Push(Matching.ToPercent(Matching.CurveFor(c.Screen), level));
            MarkPreset();
        }

        // The laptop screen changed by itself (keys, adaptive brightness): bring the other screens along.
        public void FollowLaptop(int percent)
        {
            var laptop = cards.Find(c => c.Screen.Kind == "WMI");
            if (laptop == null) return;
            laptop.Screen.Brightness = percent;
            laptop.Display(percent);
            int level = Matching.ToLevel(Matching.CurveFor(laptop.Screen), percent);
            foreach (var c in cards) if (c != laptop) c.Push(Matching.ToPercent(Matching.CurveFor(c.Screen), level));
            MarkPreset();
        }

        void MarkPreset()
        {
            var on = cards.FindAll(c => c.CanSet);
            foreach (var p in presets)
            {
                bool match = on.Count > 0 && on.TrueForAll(c => Math.Abs(c.Value - Matching.ToPercent(Matching.CurveFor(c.Screen), p.Level)) <= 1);
                p.Tile.Tag = match ? "on" : null;
                AutomationProperties.SetItemStatus(p.Tile, match ? "selected" : "");
            }
        }

        public void ShowAt(System.Drawing.Point at)
        {
            anchor = at;
            var screen = System.Windows.Forms.Screen.FromPoint(at);
            // Many screens, or a small one: scroll instead of running off the top.
            Scroll.MaxHeight = Math.Max(200, screen.WorkingArea.Height * 96.0 / DpiAt(at) - 48 - 24);
            // Hidden from view until it has moved to the right screen and drawn itself at that screen's scaling.
            Ui.Cloak(this, true);
            Show();
            Ui.DressFlyout(this);
            Move();
            Activate();
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, (Action)delegate
            {
                Ui.Enter(Root, 24, 180);
                Ui.Cloak(this, false);
            });
        }

        // After a screen came or went while the panel is open.
        public void Move()
        {
            if (anchor != null) Native.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x4 | 0x10 /* keep size, order and focus; Hook picks the place */);
        }

        // Every move or resize goes through here first, so the panel stays pinned to its corner as it grows.
        IntPtr Hook(IntPtr hwnd, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg != 0x46 /* WM_WINDOWPOSCHANGING */ || anchor == null) return IntPtr.Zero;
            var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
            var size = new System.Drawing.Size(pos.cx, pos.cy);
            if ((pos.flags & 0x1 /* SWP_NOSIZE */) != 0)
            {
                Native.RECT r;
                Native.GetWindowRect(hwnd, out r);
                size = new System.Drawing.Size(r.Right - r.Left, r.Bottom - r.Top);
            }
            if (size.Width <= 0 || size.Height <= 0) return IntPtr.Zero;
            var screen = System.Windows.Forms.Screen.FromPoint(anchor.Value);
            var at = Ui.PlaceFlyout(screen.Bounds, screen.WorkingArea, anchor.Value, size, (int)Math.Round(12 * DpiAt(anchor.Value) / 96.0));
            pos.x = at.X;
            pos.y = at.Y;
            pos.flags &= ~0x2u;   // SWP_NOMOVE
            Marshal.StructureToPtr(pos, l, false);
            return IntPtr.Zero;
        }

        static int DpiAt(System.Drawing.Point p)
        {
            uint x, y;
            var monitor = Native.MonitorFromPoint(new Native.POINT { X = p.X, Y = p.Y }, 2 /* nearest */);
            return Native.GetDpiForMonitor(monitor, 0, out x, out y) == 0 && x > 0 ? (int)x : 96;
        }
    }
}
