using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DisplayControl
{
    // Global keyboard shortcuts, stored as text like "Ctrl+Alt+1". Create and use on the UI thread.
    class Hotkeys : NativeWindow, IDisposable
    {
        const int WmHotkey = 0x312;
        const uint Alt = 1, Ctrl = 2, Shift = 4, NoRepeat = 0x4000;

        readonly Dictionary<int, Action> actions = new Dictionary<int, Action>();

        public Hotkeys()
        {
            CreateHandle(new CreateParams { Parent = new IntPtr(-3) /* message-only window */ });
        }

        // Replaces every shortcut. Returns the ones Windows refused, normally because another app has them.
        public List<string> Apply(IEnumerable<KeyValuePair<string, Action>> wanted)
        {
            Clear();
            var refused = new List<string>();
            int id = 1;
            foreach (var w in wanted)
            {
                uint mods;
                Keys key;
                if (!TryParse(w.Key, out mods, out key)) continue;
                if (Native.RegisterHotKey(Handle, id, mods | NoRepeat, (uint)key)) actions[id++] = w.Value;
                else
                {
                    Log.Write("Shortcut " + w.Key + " unavailable, error " + Marshal.GetLastWin32Error());
                    refused.Add(w.Key);
                }
            }
            return refused;
        }

        // Would Windows accept this shortcut? Only meaningful while our own are cleared.
        public bool IsFree(string text)
        {
            uint mods;
            Keys key;
            const int Trial = 0x999;
            if (!TryParse(text, out mods, out key) || !Native.RegisterHotKey(Handle, Trial, mods, (uint)key)) return false;
            Native.UnregisterHotKey(Handle, Trial);
            return true;
        }

        public void Clear()
        {
            foreach (int id in actions.Keys) Native.UnregisterHotKey(Handle, id);
            actions.Clear();
        }

        protected override void WndProc(ref Message m)
        {
            Action action;
            if (m.Msg == WmHotkey && actions.TryGetValue((int)m.WParam, out action)) { action(); return; }
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Clear();
            DestroyHandle();
        }

        // Needs Ctrl or Alt: a bare key or Shift+key would stop that key typing everywhere.
        public static bool TryParse(string text, out uint mods, out Keys key)
        {
            mods = 0;
            key = Keys.None;
            if (string.IsNullOrWhiteSpace(text)) return false;
            foreach (var raw in text.Split('+'))
            {
                string part = raw.Trim();
                if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)) mods |= Ctrl;
                else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase)) mods |= Alt;
                else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase)) mods |= Shift;
                else if (key != Keys.None) return false;
                else if (part.Length == 1 && part[0] >= '0' && part[0] <= '9') key = Keys.D0 + (part[0] - '0');
                else if (part.Length == 0 || char.IsDigit(part[0]) || !Enum.TryParse(part, true, out key)) return false;
            }
            return (mods & (Ctrl | Alt)) != 0 && key != Keys.None && (key & Keys.Modifiers) == 0;
        }

        // From a key press; null until a usable combination is held.
        public static string Format(Keys pressed)
        {
            var key = pressed & Keys.KeyCode;
            if (key == Keys.None || key == Keys.ControlKey || key == Keys.Menu || key == Keys.ShiftKey || key == Keys.LWin || key == Keys.RWin) return null;
            if ((pressed & (Keys.Control | Keys.Alt)) == 0) return null;
            string name = key >= Keys.D0 && key <= Keys.D9 ? ((char)('0' + (key - Keys.D0))).ToString() : key.ToString();
            return ((pressed & Keys.Control) != 0 ? "Ctrl+" : "") + ((pressed & Keys.Alt) != 0 ? "Alt+" : "")
                 + ((pressed & Keys.Shift) != 0 ? "Shift+" : "") + name;
        }

        // Ctrl+C or Alt+E would stop working in every app, so a letter or number needs two of Ctrl, Alt and Shift.
        public static bool IsSafe(string text)
        {
            uint mods;
            Keys key;
            if (!TryParse(text, out mods, out key)) return false;
            return key >= Keys.F1 && key <= Keys.F24 || (mods & (mods - 1)) != 0;
        }

        // Many keyboards type characters with AltGr, which Windows treats as Ctrl+Alt (AltGr+0 is } on a German
        // one). A shortcut there would stop that character being typed. Checks every installed keyboard layout.
        public static bool TypesCharacter(string text)
        {
            uint mods;
            Keys key;
            if (!TryParse(text, out mods, out key) || (mods & (Ctrl | Alt)) != (Ctrl | Alt)) return false;
            var state = new byte[256];
            state[(int)Keys.ControlKey] = state[(int)Keys.Menu] = 0x80;
            if ((mods & Shift) != 0) state[(int)Keys.ShiftKey] = 0x80;
            var layouts = new IntPtr[Math.Max(1, Native.GetKeyboardLayoutList(0, null))];
            int n = Native.GetKeyboardLayoutList(layouts.Length, layouts);
            for (int i = 0; i < n; i++)
            {
                var typed = new char[8];
                // Flag 4: only look, without disturbing accents being typed.
                int count = Native.ToUnicodeEx((uint)key, Native.MapVirtualKeyEx((uint)key, 0, layouts[i]), state, typed, typed.Length, 4, layouts[i]);
                if (count < 0 || count > 0 && !char.IsControl(typed[0])) return true;
            }
            return false;
        }

        // First free Ctrl+Alt+number (with Shift where the plain one types a character), or "" if there's none.
        public static string NextDefault(ICollection<string> used, int first, int last)
        {
            for (int n = first; n <= last; n++)
                foreach (string k in new[] { "Ctrl+Alt+" + n, "Ctrl+Alt+Shift+" + n })
                {
                    if (used.Contains(k)) break;   // this number is taken; go to the next
                    if (!TypesCharacter(k)) return k;
                }
            return "";
        }
    }
}
