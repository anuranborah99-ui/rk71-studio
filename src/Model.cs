// SPDX-License-Identifier: MIT
// What the keyboard's tables mean: key actions, lighting, macros and options.
using System;
using System.Collections.Generic;

namespace Rk71
{
    /// <summary>One 4-byte entry of a key layer.</summary>
    public struct KeyAction : IEquatable<KeyAction>
    {
        public readonly byte A, B, C, D;
        public KeyAction(byte a, byte b, byte c, byte d) { A = a; B = b; C = c; D = d; }

        public static readonly KeyAction Default = new KeyAction(0, 0, 0, 0);
        public static readonly KeyAction Disabled = new KeyAction(5, 3, 0, 0);
        /// <summary>mods: 1 Ctrl, 2 Shift, 4 Alt, 8 Win (16..128 the right-hand ones).</summary>
        public static KeyAction Key(int mods, byte usage)
        {
            if (Usages.IsModifier(usage)) { mods |= 1 << (usage - 0xE0); usage = 0; }
            return new KeyAction(2, (byte)mods, usage, 0);
        }
        /// <summary>1 left, 2 right, 4 middle, 8 back, 16 forward.</summary>
        public static KeyAction Mouse(byte button) { return new KeyAction(1, 1, button, 0); }
        public static KeyAction Wheel(bool up) { return new KeyAction(1, 3, up ? (byte)1 : (byte)0xFF, 0); }
        public static KeyAction Media(int usage) { return new KeyAction(3, (byte)usage, (byte)(usage >> 8), 0); }
        /// <summary>mode: 0 once, 1 count times, 2 until pressed again, 3 while held.</summary>
        public static KeyAction Macro(int slot, int mode, int count) { return new KeyAction(6, (byte)slot, (byte)mode, (byte)count); }
        public static KeyAction Together(byte k1, byte k2, byte k3) { return new KeyAction(7, k1, k2, k3); }

        public bool IsDefault { get { return A == 0 && B == 0 && C == 0 && D == 0; } }
        public bool Equals(KeyAction o) { return A == o.A && B == o.B && C == o.C && D == o.D; }
        public override bool Equals(object o) { return o is KeyAction && Equals((KeyAction)o); }
        public override int GetHashCode() { return A | B << 8 | C << 16 | D << 24; }
        public override string ToString() { return string.Format("{0:X2}{1:X2}{2:X2}{3:X2}", A, B, C, D); }

        public static bool TryParse(string s, out KeyAction a)
        {
            a = Default; uint v;
            if (s == null || s.Length != 8 || !uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out v)) return false;
            a = new KeyAction((byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }

        static readonly string[] ModNames = { "Ctrl", "Shift", "Alt", "Win", "Right Ctrl", "Right Shift", "Right Alt", "Right Win" };

        public string Describe(IList<Macro> macros)
        {
            if (IsDefault) return "Default";
            switch (A)
            {
                case 1:
                    if (B == 3) return C == 1 ? "Wheel up" : "Wheel down";
                    if (B == 1) return C == 1 ? "Left click" : C == 2 ? "Right click" : C == 4 ? "Middle click" : C == 8 ? "Mouse back" : C == 16 ? "Mouse forward" : "Mouse " + C;
                    break;
                case 2:
                    List<string> p = new List<string>();
                    for (int i = 0; i < 8; i++) if ((B & 1 << i) != 0) p.Add(ModNames[i]);
                    if (C != 0) p.Add(Usages.Name(C));
                    if (p.Count > 0) return string.Join("+", p.ToArray());
                    break;
                case 3: return Usages.MediaName(B | C << 8);
                case 5: if (B == 3) return "Off"; break;
                case 6:
                    return macros != null && B < macros.Count && !string.IsNullOrEmpty(macros[B].Name) ? macros[B].Name : "Macro " + (B + 1);
                case 7:
                    List<string> k = new List<string>();
                    foreach (byte u in new[] { B, C, D }) if (u != 0) k.Add(Usages.Name(u));
                    return string.Join(" & ", k.ToArray());
            }
            return "Custom " + ToString();
        }
    }

    public static class KeyLayer
    {
        public const int Slots = 159;
        public static KeyAction Get(byte[] table, int slot) { int o = slot * 4; return new KeyAction(table[o], table[o + 1], table[o + 2], table[o + 3]); }
        public static void Set(byte[] table, int slot, KeyAction a)
        {
            if (slot < 0 || slot >= Slots) throw new ArgumentOutOfRangeException("slot");
            int o = slot * 4; table[o] = a.A; table[o + 1] = a.B; table[o + 2] = a.C; table[o + 3] = a.D;
        }
        public static byte[] Empty() { byte[] d = new byte[640]; d[638] = 0xAA; d[639] = 0x55; return d; }
    }

    public sealed class Effect
    {
        public int Mode, Brightness, Speed, Direction;
        public byte R, G, B;
        public bool Rainbow;
        public Effect Copy() { return (Effect)MemberwiseClone(); }
    }

    public sealed class Lighting
    {
        public const int PerKeyIndex = 19;
        public const int Leds = 144;
        public static readonly string[] Names =
        {
            "Static", "Colorful", "Falling", "Glittering", "Breathing", "Spectrum", "Volcano", "Scrolling", "Rolling", "Pinwheel",
            "Explode", "Launch", "Ripples", "Flowing", "Sine wave", "Tilt", "Shuttle", "Light on press", "Dark on press", "Per-key colors"
        };

        public readonly Effect[] Effects = new Effect[20];
        /// <summary>0xRRGGBB for each light.</summary>
        public readonly int[] PerKey = new int[Leds];
        /// <summary>0..19, or -1 when the active record is empty and the lights are off.</summary>
        public int Active;

        public Lighting()
        {
            int[] rgb = { 0xFFFFFF, 0x00FFFF, 0xFF0000, 0xFFFF00, 0x0000FF };
            for (int i = 0; i < 20; i++)
            {
                Effect e = new Effect(); int c = i < 5 ? rgb[i] : i == PerKeyIndex ? 0 : 0xA020F0;
                e.Mode = i == PerKeyIndex ? 0x80 : i + 1; e.R = (byte)(c >> 16); e.G = (byte)(c >> 8); e.B = (byte)c;
                e.Rainbow = i >= 6 && i != PerKeyIndex; e.Brightness = 5; e.Speed = i == PerKeyIndex ? 0 : 6;
                Effects[i] = e;
            }
        }

        static Effect ReadRecord(byte[] d, int o)
        {
            Effect e = new Effect();
            e.Mode = d[o]; e.R = d[o + 1]; e.G = d[o + 2]; e.B = d[o + 3]; e.Rainbow = d[o + 8] != 0;
            e.Brightness = d[o + 9]; e.Speed = d[o + 10]; e.Direction = d[o + 11];
            return e;
        }

        static void WriteRecord(byte[] d, int o, Effect e)
        {
            d[o] = (byte)e.Mode; d[o + 1] = e.R; d[o + 2] = e.G; d[o + 3] = e.B; d[o + 8] = (byte)(e.Rainbow ? 1 : 0);
            d[o + 9] = (byte)e.Brightness; d[o + 10] = (byte)e.Speed; d[o + 11] = (byte)e.Direction; d[o + 14] = 0xAA; d[o + 15] = 0x55;
        }

        public static Lighting FromBytes(byte[] d)
        {
            Lighting l = new Lighting();
            for (int i = 0; i < 20; i++) l.Effects[i] = ReadRecord(d, i * 16);
            for (int i = 0; i < Leds; i++) { int o = 512 + i * 4; l.PerKey[i] = d[o + 1] << 16 | d[o + 2] << 8 | d[o + 3]; }
            int mode = d[1088];
            l.Active = mode == 0x80 || mode == 20 ? PerKeyIndex : mode - 1;
            if (l.Active > PerKeyIndex) l.Active = 0;
            if (l.Active >= 0) l.Effects[l.Active] = ReadRecord(d, 1088);
            return l;
        }

        public byte[] ToBytes()
        {
            byte[] d = new byte[1152];
            for (int i = 0; i < 20; i++) WriteRecord(d, i * 16, Effects[i]);
            for (int i = 0; i < Leds; i++) { int o = 512 + i * 4; d[o] = 0x80; d[o + 1] = (byte)(PerKey[i] >> 16); d[o + 2] = (byte)(PerKey[i] >> 8); d[o + 3] = (byte)PerKey[i]; }
            // An empty active record would leave the keyboard dark, so "off" is a normal record at brightness 0.
            Effect a = Effects[Math.Max(0, Active)].Copy();
            if (Active < 0) a.Brightness = 0;
            WriteRecord(d, 1088, a);
            return d;
        }
    }

    public sealed class MacroStep
    {
        public bool Down, IsMouse;
        /// <summary>HID usage, or the mouse button mask (1 left, 2 right, 4 middle).</summary>
        public byte Code;
        /// <summary>Pause after this step.</summary>
        public int Delay = 10;
        public MacroStep() { }
        public MacroStep(bool down, byte code, int delay) { Down = down; Code = code; Delay = delay; }
    }

    public sealed class Macro
    {
        public string Name = "";
        public List<MacroStep> Steps = new List<MacroStep>();

        public static List<MacroStep> Type(string text, int delay)
        {
            List<MacroStep> s = new List<MacroStep>();
            foreach (char c in text.Replace("\r\n", "\n"))
            {
                bool shift; byte u = Usages.FromChar(c, out shift);
                if (u == 0) continue;
                if (shift) s.Add(new MacroStep(true, 0xE1, delay));
                s.Add(new MacroStep(true, u, delay)); s.Add(new MacroStep(false, u, delay));
                if (shift) s.Add(new MacroStep(false, 0xE1, delay));
            }
            return s;
        }
    }

    public static class MacroTable
    {
        public const int Count = 100;
        const int Directory = Count * 4;
        /// <summary>The whole table without its end marker.</summary>
        public static readonly int Capacity = Table.Macros.Size - 2;

        public static int Used(IList<Macro> macros)
        {
            int n = Directory;
            foreach (Macro m in macros) if (m.Steps.Count > 0) n += 8 + m.Steps.Count * 8;
            return n;
        }

        public static byte[] ToBytes(IList<Macro> macros)
        {
            if (Used(macros) > Capacity) throw new KeyboardException("The macros do not fit in the keyboard. Shorten or remove some.");
            byte[] d = new byte[Table.Macros.Size];
            d[d.Length - 2] = 0xAA; d[d.Length - 1] = 0x55;
            int last = -1; for (int i = 0; i < macros.Count && i < Count; i++) if (macros[i].Steps.Count > 0) last = i;
            int at = Directory;
            // Unused slots are FF, and everything after the last macro stays 0.
            for (int i = 0; i <= last; i++)
            {
                Macro m = macros[i];
                if (m.Steps.Count == 0) { for (int j = 0; j < 4; j++) d[i * 4 + j] = 0xFF; continue; }
                d[i * 4] = (byte)at; d[i * 4 + 1] = (byte)(at >> 8);
                int events = m.Steps.Count * 2;
                d[at] = (byte)events; d[at + 1] = (byte)(events >> 8); at += 8;
                foreach (MacroStep s in m.Steps)
                {
                    d[at + 2] = s.Code; d[at + 3] = (byte)(s.IsMouse ? (s.Down ? 0x90 : 0x10) : (s.Down ? 0xB0 : 0x30));
                    int ms = Math.Max(10, Math.Min(65535, s.Delay));
                    d[at + 4] = (byte)ms; d[at + 5] = (byte)(ms >> 8); d[at + 7] = 0x50;
                    at += 8;
                }
            }
            return d;
        }

        public static List<Macro> FromBytes(byte[] d)
        {
            List<Macro> all = new List<Macro>();
            for (int i = 0; i < Count; i++)
            {
                Macro m = new Macro(); all.Add(m);
                int at = d[i * 4] | d[i * 4 + 1] << 8;
                if (at < Directory || at + 8 > d.Length - 2 || d[i * 4 + 2] != 0) continue;
                int events = d[at] | d[at + 1] << 8; at += 8;
                MacroStep last = null;
                for (int e = 0; e < events && at + 4 <= d.Length - 2; e++, at += 4)
                {
                    byte type = d[at + 3];
                    if (type == 0x50) { if (last != null) last.Delay = d[at] | d[at + 1] << 8; continue; }
                    if (type != 0xB0 && type != 0x30 && type != 0x90 && type != 0x10) break;
                    last = new MacroStep(type == 0xB0 || type == 0x90, d[at + 2], 10); last.IsMouse = type == 0x90 || type == 0x10;
                    m.Steps.Add(last);
                }
                if (m.Steps.Count > 0) m.Name = "Macro " + (i + 1);
            }
            return all;
        }
    }

    /// <summary>The options page. Unknown bytes are always kept as they were read.</summary>
    public static class OptionsTable
    {
        public static readonly string[] SleepNames = { "Never", "1 minute", "5 minutes", "30 minutes" };
        public static int GetSleep(byte[] d) { return d[6]; }
        public static int GetResponse(byte[] d) { return d[8]; }
        public static byte[] With(byte[] d, int sleep, int response)
        {
            byte[] c = (byte[])d.Clone(); c[1] = 1; c[6] = (byte)sleep; c[8] = (byte)response; return c;
        }
    }
}
