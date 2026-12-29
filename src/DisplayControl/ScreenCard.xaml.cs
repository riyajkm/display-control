using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayControl
{
    // One screen in the panel: on/off switch, brightness, and the settings its monitor supports.
    partial class ScreenCard : UserControl
    {
        public Screen2 Screen;                         // replaced after each detection; see Attach
        public Action<ScreenCard> Changed;             // the user moved the brightness slider
        public Func<Screen2, bool> PowerClicked;
        public Func<Screen2, bool?> Going;             // where a switch in progress is heading; null when there is none
        public Action<Screen2> SoftDimClicked;
        public Func<bool> LastOn;                      // true when this is the only screen that's on
        public Action<bool> Expanded;

        bool setting;      // a slider is being moved by code
        bool extrasBuilt;
        int edits;         // counts the user's changes to the extra settings, so a slow read can't undo one
        uint contrastMax = 100;

        public ScreenCard(Screen2 screen)
        {
            InitializeComponent();
            Attach(screen);
            if (screen.Kind == "WMI") Icon.Text = "\uE7F8";   // laptop

            Level.ValueChanged += delegate
            {
                ShowNumber();
                if (setting) return;
                Screen.Set(Value);
                if (Changed != null) Changed(this);
            };
            Wheel(Level);
            Wheel(Contrast);
            Power.Click += delegate
            {
                if (PowerClicked != null) PowerClicked(Screen);
                Update();   // back to its real position if nothing is going to happen
            };
            SoftDim.Click += delegate { if (SoftDimClicked != null) SoftDimClicked(Screen); };
            More.Click += delegate { ShowExtras(!Open); if (Expanded != null) Expanded(Open); };
            // Status changes are ignored during a drag; catch up once it ends.
            Level.LostMouseCapture += delegate { Dispatcher.BeginInvoke((Action)Update); };
        }

        // Also called when the same screen has been looked up again.
        public void Attach(Screen2 screen)
        {
            Screen = screen;
            Title.Text = screen.Name;
            Title.ToolTip = screen.Name;
            AutomationProperties.SetName(Level, screen.Name + " brightness");
            AutomationProperties.SetName(Contrast, screen.Name + " contrast");
            AutomationProperties.SetName(Colour, screen.Name + " colour preset");
            AutomationProperties.SetName(Input, screen.Name + " input source");
            if (Open) ReadExtras();
        }

        public int Value { get { return (int)Math.Round(Level.Value); } }
        public bool CanSet { get { return Screen.Controllable && !Screen.Off; } }
        public bool Open { get { return Extras.Visibility == Visibility.Visible; } }

        // Move the slider without telling the monitor.
        public void Display(int percent)
        {
            setting = true;
            Level.Value = percent;
            setting = false;
            ShowNumber();
        }

        // Move the slider and set the monitor (presets, Move together).
        public void Push(int percent)
        {
            if (!CanSet) return;
            Display(percent);
            Screen.Set(percent);
        }

        void ShowNumber() { Number.Text = Screen.Responding ? Value.ToString() : "–"; }

        // Bring everything in line with the screen's current state.
        public void Update()
        {
            bool off = Screen.Off;
            Title.SetResourceReference(TextBlock.ForegroundProperty, off ? "TextFillColorSecondaryBrush" : "TextFillColorPrimaryBrush");
            State.Visibility = off ? Visibility.Visible : Visibility.Collapsed;
            BrightnessRow.Visibility = off ? Visibility.Collapsed : Visibility.Visible;
            Level.IsEnabled = CanSet;

            Power.Visibility = Screen.TargetId != null ? Visibility.Visible : Visibility.Collapsed;
            // While switching, show where it's going, so the click feels immediate.
            bool? going = Going == null ? null : Going(Screen);
            Power.IsChecked = going ?? !off;
            bool last = !off && LastOn != null && LastOn();
            Power.IsEnabled = going == null && !last;
            Power.ToolTip = last ? "The last screen that's on can't be turned off" : off ? "Turn on" : "Turn off";
            ToolTipService.SetShowOnDisabled(Power, true);
            AutomationProperties.SetName(Power, Screen.Name + " on or off");

            string msg = null;
            if (off) { }
            else if (!Screen.Controllable) msg = "Can't reach this screen's brightness control right now.";
            else if (!Screen.Responding) msg = "Not answering yet. It's checked again each time you open this panel. Check DDC/CI is on in its menu.";
            else if (Screen.Unresponsive) msg = "This monitor isn't accepting changes. In its own menu, turn DDC/CI on and set ECO mode to Standard.";
            Warning.Text = msg ?? "";
            Warning.Visibility = msg == null ? Visibility.Collapsed : Visibility.Visible;
            SoftDim.Visibility = msg != null && App.OffersSoftDim(Screen) ? Visibility.Visible : Visibility.Collapsed;
            AutomationProperties.SetName(SoftDim, "Dim " + Screen.Name + " in software");
            Level.ToolTip = Screen.Soft ? "Darkens the picture, not the screen's light" : null;

            if (Screen.Responding && !Level.IsMouseCaptureWithin && !Screen.WritePending && Value != Screen.Brightness) Display(Screen.Brightness);
            ShowNumber();

            var caps = Screen.Caps;
            bool has = !off && Screen.Answers && caps != null
                && (caps.Has(Vcp.Contrast) || caps.Values(Vcp.ColorPreset).Count > 0 || caps.Values(Vcp.Input).Count > 0 || CanKeep);
            More.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            if (!has) ShowExtras(false);
        }

        bool CanKeep { get { return Screen.CanStandby && Screen.TargetId != null; } }

        public void ShowExtras(bool open)
        {
            open = open && More.Visibility == Visibility.Visible;
            if (open && !extrasBuilt) BuildExtras();
            if (open && !Open) { ReadExtras(); Ui.Enter(Extras, -8, 150); }
            Extras.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            More.Content = open ? "\uE70E" : "\uE70D";
            More.ToolTip = open ? "Hide monitor settings" : "Monitor settings";
            AutomationProperties.SetName(More, (open ? "Hide" : "Show") + " monitor settings for " + Screen.Name);
        }

        static Visibility Shown(bool yes) { return yes ? Visibility.Visible : Visibility.Collapsed; }

        // Only what this monitor lists in its capabilities.
        void BuildExtras()
        {
            extrasBuilt = true;
            var caps = Screen.Caps;
            ContrastRow.Visibility = Shown(caps.Has(Vcp.Contrast));
            ColourRow.Visibility = Shown(caps.Values(Vcp.ColorPreset).Count > 0);
            InputRow.Visibility = Shown(caps.Values(Vcp.Input).Count > 0);
            KeepRow.Visibility = Shown(CanKeep);
            foreach (var v in caps.Values(Vcp.ColorPreset)) Colour.Items.Add(new Choice(v, VcpNames.Preset(v)));
            foreach (var v in caps.Values(Vcp.Input)) Input.Items.Add(new Choice(v, VcpNames.Input(v)));
            if (CanKeep)
            {
                var m = Settings.Current.For(Screen.TargetId);
                Keep.IsChecked = m.KeepWindows;
                Keep.Click += delegate { m.KeepWindows = Keep.IsChecked == true; Settings.Current.Save(); };
            }
            Contrast.ValueChanged += delegate
            {
                ContrastNumber.Text = Math.Round(Contrast.Value).ToString();
                if (setting) return;
                edits++;
                Screen.SetVcp(Vcp.Contrast, (uint)Math.Round(Contrast.Value * contrastMax / 100.0));
            };
            SendOnPick(Colour, Vcp.ColorPreset);
            SendOnPick(Input, Vcp.Input);
        }

        // Read the current values on the monitor's own thread, then fill in the controls.
        void ReadExtras()
        {
            var screen = Screen;
            int at = edits;
            if (CanKeep) Keep.IsChecked = Settings.Current.For(screen.TargetId).KeepWindows;   // also in the Settings window
            bool contrast = ContrastRow.Visibility == Visibility.Visible, colour = ColourRow.Visibility == Visibility.Visible, input = InputRow.Visibility == Visibility.Visible;
            screen.Run(delegate
            {
                uint c = 0, cmax = 0, p = 0, i = 0, max;
                bool cOk = contrast && screen.ReadVcp(Vcp.Contrast, out c, out cmax) && cmax > 0;
                bool pOk = colour && screen.ReadVcp(Vcp.ColorPreset, out p, out max);
                bool iOk = input && screen.ReadVcp(Vcp.Input, out i, out max);
                Dispatcher.BeginInvoke((Action)delegate
                {
                    if (edits != at || Contrast.IsMouseCaptureWithin || Colour.IsDropDownOpen || Input.IsDropDownOpen) return;
                    setting = true;
                    if (cOk) { contrastMax = cmax; Contrast.Value = Math.Round(c * 100.0 / cmax); }
                    else if (!Contrast.IsEnabled) Contrast.Value = 50;
                    setting = false;
                    ContrastNumber.Text = cOk ? Math.Round(Contrast.Value).ToString() : "–";
                    Contrast.IsEnabled = true;
                    if (colour) Choose(Colour, pOk, (byte)(p & 0xFF));
                    if (input) Choose(Input, iOk, (byte)(i & 0xFF));
                });
            });
        }

        // Some monitors report a current value outside their own list (the MSI MD342CQP says input 0x08 while
        // on DisplayPort). Show that honestly as "Not reported" rather than picking a wrong name.
        static void Choose(ComboBox box, bool readOk, byte current)
        {
            if (box.Items.Count > 0 && !((Choice)box.Items[0]).Real) box.Items.RemoveAt(0);
            int match = -1;
            for (int k = 0; k < box.Items.Count; k++) if (readOk && ((Choice)box.Items[k]).Value == current) match = k;
            if (match < 0) { box.Items.Insert(0, new Choice(0, "Not reported", false)); match = 0; }
            box.SelectedIndex = match;
            box.IsEnabled = true;
        }

        // Switching input can turn the picture off, so only a choice made in the open list counts. A closed WPF list
        // would otherwise change with every arrow key or turn of the mouse wheel.
        void SendOnPick(ComboBox box, byte code)
        {
            object before = null;
            box.IsTextSearchEnabled = false;
            box.DropDownOpened += delegate { before = box.SelectedItem; };
            box.DropDownClosed += delegate
            {
                var c = box.SelectedItem as Choice;
                if (c == null || c == before || !c.Real) return;
                edits++;
                Screen.SetVcp(code, c.Value);
            };
            box.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (box.IsDropDownOpen) return;
                switch (e.Key)
                {
                    case Key.Up: case Key.Down: box.IsDropDownOpen = true; e.Handled = true; break;
                    case Key.Left: case Key.Right: case Key.Home: case Key.End: case Key.PageUp: case Key.PageDown: e.Handled = true; break;
                }
            };
            box.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                if (box.IsDropDownOpen) return;
                e.Handled = true;   // scroll the panel instead
                RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent });
            };
        }

        class Choice
        {
            public readonly byte Value;
            public readonly bool Real;
            readonly string text;
            public Choice(byte value, string text, bool real = true) { Value = value; this.text = text; Real = real; }
            public override string ToString() { return text; }
        }

        static void Wheel(Slider s)
        {
            s.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e)
            {
                s.Value = Math.Round(s.Value) + (e.Delta > 0 ? 5 : -5);
                e.Handled = true;
            };
        }
    }
}
