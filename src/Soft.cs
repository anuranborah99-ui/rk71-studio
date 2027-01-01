// SPDX-License-Identifier: MIT
// QMK-style functions that run on the PC: their syntax and settings. Engine.cs runs them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Rk71
{
    public enum SoftKind
    {
        Transparent, None, Key, ModTap, LayerTap, Momentary, Toggle, To, OneShotLayer, OneShotMod, TapDance,
        CapsWord, Repeat, Leader, GraveEscape, AutoShiftToggle, Text, Turbo, Mouse, Media
    }

    /// <summary>An action written the way QMK writes keycodes, for example LT(1,KC_SPC) or LCTL(KC_C).</summary>
    public sealed class SoftAction
    {
        public SoftKind Kind;
        public byte Usage;
        /// <summary>HID modifier bits: 1 left Ctrl, 2 Shift, 4 Alt, 8 Win, then the right-hand ones.</summary>
        public int Mods;
        /// <summary>Layer, tap dance, text, mouse function or media usage.</summary>
        public int Arg;

        public const int Layers = 8;
        public enum MouseFn { Up, Down, Left, Right, Button1, Button2, Button3, Button4, Button5, WheelUp, WheelDown, WheelLeft, WheelRight }

        static readonly string[] MouseNames = { "MS_UP", "MS_DOWN", "MS_LEFT", "MS_RGHT", "MS_BTN1", "MS_BTN2", "MS_BTN3", "MS_BTN4", "MS_BTN5", "MS_WHLU", "MS_WHLD", "MS_WHLL", "MS_WHLR" };
        static readonly string[] ModNames = { "LCTL", "LSFT", "LALT", "LGUI", "RCTL", "RSFT", "RALT", "RGUI" };
        static readonly Dictionary<string, byte> keyByName = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<byte, string> nameByKey = new Dictionary<byte, string>();
        static readonly Dictionary<string, int> mediaByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, SoftKind> words = new Dictionary<string, SoftKind>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, SoftKind> layerWords = new Dictionary<string, SoftKind>(StringComparer.OrdinalIgnoreCase);

        static void N(byte u, params string[] names)
        {
            nameByKey[u] = "KC_" + names[0];
            foreach (string n in names) keyByName["KC_" + n] = u;
        }

        static SoftAction()
        {
            for (int i = 0; i < 26; i++) N((byte)(4 + i), ((char)('A' + i)).ToString());
            for (int i = 0; i < 10; i++) N((byte)(0x1E + i), ((i + 1) % 10).ToString());
            for (int i = 0; i < 12; i++) { N((byte)(0x3A + i), "F" + (i + 1)); N((byte)(0x68 + i), "F" + (i + 13)); }
            for (int i = 0; i < 10; i++) N((byte)(0x59 + i), "P" + (i + 1) % 10, "KP_" + (i + 1) % 10);
            N(0x28, "ENT", "ENTER"); N(0x29, "ESC", "ESCAPE"); N(0x2A, "BSPC", "BACKSPACE"); N(0x2B, "TAB"); N(0x2C, "SPC", "SPACE");
            N(0x2D, "MINS", "MINUS"); N(0x2E, "EQL", "EQUAL"); N(0x2F, "LBRC"); N(0x30, "RBRC"); N(0x31, "BSLS", "BACKSLASH");
            N(0x33, "SCLN", "SEMICOLON"); N(0x34, "QUOT", "QUOTE"); N(0x35, "GRV", "GRAVE"); N(0x36, "COMM", "COMMA"); N(0x37, "DOT"); N(0x38, "SLSH", "SLASH");
            N(0x39, "CAPS"); N(0x46, "PSCR"); N(0x47, "SCRL"); N(0x48, "PAUS", "PAUSE"); N(0x49, "INS", "INSERT"); N(0x4A, "HOME"); N(0x4B, "PGUP");
            N(0x4C, "DEL", "DELETE"); N(0x4D, "END"); N(0x4E, "PGDN"); N(0x4F, "RGHT", "RIGHT"); N(0x50, "LEFT"); N(0x51, "DOWN"); N(0x52, "UP");
            N(0x53, "NUM"); N(0x54, "PSLS"); N(0x55, "PAST"); N(0x56, "PMNS"); N(0x57, "PPLS"); N(0x58, "PENT"); N(0x63, "PDOT"); N(0x65, "APP");
            for (int i = 0; i < 8; i++) N((byte)(0xE0 + i), ModNames[i]);
            mediaByName["KC_MPLY"] = 0xCD; mediaByName["KC_MSTP"] = 0xB7; mediaByName["KC_MNXT"] = 0xB5; mediaByName["KC_MPRV"] = 0xB6;
            mediaByName["KC_VOLU"] = 0xE9; mediaByName["KC_VOLD"] = 0xEA; mediaByName["KC_MUTE"] = 0xE2;
            words["KC_TRNS"] = words["_______"] = SoftKind.Transparent; words["KC_NO"] = words["XXXXXXX"] = SoftKind.None;
            words["CW_TOGG"] = SoftKind.CapsWord; words["QK_REP"] = SoftKind.Repeat; words["QK_LEAD"] = SoftKind.Leader;
            words["QK_GESC"] = SoftKind.GraveEscape; words["AS_TOGG"] = SoftKind.AutoShiftToggle;
            layerWords["MO"] = SoftKind.Momentary; layerWords["TG"] = SoftKind.Toggle; layerWords["TO"] = SoftKind.To; layerWords["OSL"] = SoftKind.OneShotLayer;
            layerWords["TD"] = SoftKind.TapDance; layerWords["TEXT"] = SoftKind.Text;
        }

        public static SoftAction KeyOf(byte usage, int mods) { SoftAction a = new SoftAction(); a.Kind = SoftKind.Key; a.Usage = usage; a.Mods = mods; return a; }
        public static string KeyName(byte usage) { string n; return nameByKey.TryGetValue(usage, out n) ? n : null; }
        public static IEnumerable<string> MouseWords { get { return MouseNames; } }

        /// <summary>Null when the text is not an action; error then says why.</summary>
        public static SoftAction Parse(string text, out string error)
        {
            error = null;
            text = (text ?? "").Trim();
            if (text.Length == 0) { error = "Type an action such as KC_A or MO(1)."; return null; }
            SoftAction a = new SoftAction(); SoftKind k; int n; byte u;
            int open = text.IndexOf('(');
            if (open < 0)
            {
                if (words.TryGetValue(text, out k)) { a.Kind = k; return a; }
                if (keyByName.TryGetValue(text, out u)) return KeyOf(u, 0);
                if (mediaByName.TryGetValue(text, out n)) { a.Kind = SoftKind.Media; a.Arg = n; return a; }
                n = Array.FindIndex(MouseNames, delegate(string m) { return m.Equals(text, StringComparison.OrdinalIgnoreCase); });
                if (n >= 0) { a.Kind = SoftKind.Mouse; a.Arg = n; return a; }
                error = "\"" + text + "\" is not a known keycode."; return null;
            }
            if (!text.EndsWith(")")) { error = "A closing bracket is missing."; return null; }
            string f = text.Substring(0, open).Trim().ToUpperInvariant(), inner = text.Substring(open + 1, text.Length - open - 2).Trim();
            if (layerWords.TryGetValue(f, out k))
            {
                bool layer = k != SoftKind.TapDance && k != SoftKind.Text;
                if (!int.TryParse(inner, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n >= (layer ? Layers : 100)) { error = f + " needs a number" + (layer ? " from 0 to 7." : "."); return null; }
                a.Kind = k; a.Arg = n; return a;
            }
            if (f == "OSM") { a.Kind = SoftKind.OneShotMod; return ParseMods(inner, out a.Mods, out error) ? a : null; }
            int comma = inner.IndexOf(',');
            if (f == "MT" || f == "LT")
            {
                if (comma < 0) { error = f + " needs two parts, for example " + (f == "MT" ? "MT(MOD_LCTL,KC_A)." : "LT(1,KC_SPC)."); return null; }
                string first = inner.Substring(0, comma).Trim();
                SoftAction key = ParseKey(inner.Substring(comma + 1), out error);
                if (key == null) return null;
                a.Usage = key.Usage;
                a.Mods = key.Mods;
                if (f == "LT")
                {
                    a.Kind = SoftKind.LayerTap;
                    if (!int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out a.Arg) || a.Arg >= Layers) { error = "LT needs a layer from 0 to 7."; return null; }
                    return a;
                }
                a.Kind = SoftKind.ModTap;
                return ParseMods(first, out a.Arg, out error) ? a : null;
            }
            if (f.EndsWith("_T"))
            {
                int m = Array.IndexOf(ModNames, f.Substring(0, f.Length - 2));
                SoftAction key = ParseKey(inner, out error);
                if (m < 0) error = "\"" + f + "\" is not a known function.";
                if (m < 0 || key == null) return null;
                a.Kind = SoftKind.ModTap; a.Usage = key.Usage; a.Mods = key.Mods; a.Arg = 1 << m; return a;
            }
            if (f == "TURBO")
            {
                SoftAction key = ParseKey(inner, out error);
                if (key != null) key.Kind = SoftKind.Turbo;
                return key;
            }
            int mod = f == "C" ? 0 : f == "S" ? 1 : f == "A" ? 2 : f == "G" ? 3 : Array.IndexOf(ModNames, f);
            if (mod < 0) { error = "\"" + f + "\" is not a known function."; return null; }
            SoftAction inside = ParseKey(inner, out error);
            if (inside != null) inside.Mods |= 1 << mod;
            return inside;
        }

        static SoftAction ParseKey(string s, out string error)
        {
            SoftAction a = Parse(s, out error);
            if (a != null && a.Kind != SoftKind.Key) { error = "\"" + s.Trim() + "\" cannot be used here; use a plain key."; return null; }
            return a;
        }

        static bool ParseMods(string s, out int mods, out string error)
        {
            mods = 0; error = null;
            foreach (string part in s.Split('|'))
            {
                string p = part.Trim().ToUpperInvariant();
                int m = p.StartsWith("MOD_") ? Array.IndexOf(ModNames, p.Substring(4)) : -1;
                if (m < 0) { error = "\"" + part.Trim() + "\" is not a modifier such as MOD_LCTL."; return false; }
                mods |= 1 << m;
            }
            return true;
        }

        static string ModList(int mods)
        {
            List<string> p = new List<string>();
            for (int i = 0; i < 8; i++) if ((mods & 1 << i) != 0) p.Add("MOD_" + ModNames[i]);
            return string.Join("|", p.ToArray());
        }

        string KeyText()
        {
            string s = KeyName(Usage) ?? "KC_NO";
            for (int i = 7; i >= 0; i--) if ((Mods & 1 << i) != 0) s = ModNames[i] + "(" + s + ")";
            return s;
        }

        public override string ToString()
        {
            switch (Kind)
            {
                case SoftKind.Transparent: return "KC_TRNS";
                case SoftKind.None: return "KC_NO";
                case SoftKind.Key: return KeyText();
                case SoftKind.ModTap: return "MT(" + ModList(Arg) + "," + KeyText() + ")";
                case SoftKind.LayerTap: return "LT(" + Arg + "," + KeyText() + ")";
                case SoftKind.OneShotMod: return "OSM(" + ModList(Mods) + ")";
                case SoftKind.Turbo: return "TURBO(" + KeyText() + ")";
                case SoftKind.Mouse: return MouseNames[Arg];
                case SoftKind.Media: foreach (KeyValuePair<string, int> m in mediaByName) if (m.Value == Arg) return m.Key; break;
            }
            foreach (KeyValuePair<string, SoftKind> w in words) if (w.Value == Kind) return w.Key;
            foreach (KeyValuePair<string, SoftKind> w in layerWords) if (w.Value == Kind) return w.Key + "(" + Arg + ")";
            return "KC_NO";
        }
    }

    // The classes below are saved as JSON, so they are plain data.
    public sealed class ComboSetting { public List<string> Keys = new List<string>(); public string Action = ""; }
    public sealed class DanceSetting { public string Name = "", Tap = "", Hold = "", DoubleTap = ""; }
    public sealed class OverrideSetting { public string Mods = "MOD_LSFT", Key = "KC_BSPC", Action = "KC_DEL"; }
    public sealed class LeaderSetting { public List<string> Keys = new List<string>(); public string Action = ""; }

    public sealed class SoftSettings
    {
        public bool Enabled;
        /// <summary>For each layer, key code (KC_…) to action.</summary>
        public List<Dictionary<string, string>> Layers = new List<Dictionary<string, string>>();
        public List<ComboSetting> Combos = new List<ComboSetting>();
        public List<DanceSetting> Dances = new List<DanceSetting>();
        public List<OverrideSetting> Overrides = new List<OverrideSetting>();
        public List<LeaderSetting> Leaders = new List<LeaderSetting>();
        public List<string> Texts = new List<string>();
        public int TappingTerm = 200, ComboTerm = 50, OneShotTimeout = 3000, LeaderTimeout = 800, AutoShiftTimeout = 175, TurboInterval = 50;
        public bool PermissiveHold = true, HoldOnOtherKey, AutoShift;
        public bool LockWin, LockAltTab, LockAltF4;

        /// <summary>Fills in what an older or hand-edited file leaves out.</summary>
        public void Repair()
        {
            if (Layers == null) Layers = new List<Dictionary<string, string>>();
            while (Layers.Count < SoftAction.Layers) Layers.Add(new Dictionary<string, string>());
            for (int i = 0; i < Layers.Count; i++) if (Layers[i] == null) Layers[i] = new Dictionary<string, string>();
            Combos = Combos ?? new List<ComboSetting>(); Dances = Dances ?? new List<DanceSetting>(); Overrides = Overrides ?? new List<OverrideSetting>();
            Leaders = Leaders ?? new List<LeaderSetting>(); Texts = Texts ?? new List<string>();
            TappingTerm = Clamp(TappingTerm, 50, 1000); ComboTerm = Clamp(ComboTerm, 10, 300); OneShotTimeout = Clamp(OneShotTimeout, 200, 20000);
            LeaderTimeout = Clamp(LeaderTimeout, 100, 5000); AutoShiftTimeout = Clamp(AutoShiftTimeout, 50, 1000); TurboInterval = Clamp(TurboInterval, 15, 1000);
        }
        static int Clamp(int v, int lo, int hi) { return Math.Max(lo, Math.Min(hi, v)); }
    }
}
