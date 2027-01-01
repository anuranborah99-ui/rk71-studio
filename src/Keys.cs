// SPDX-License-Identifier: MIT
// Key names, scan codes and the physical RK71 layout.
using System;
using System.Collections.Generic;

namespace Rk71
{
    /// <summary>Keys are identified by their HID usage (keyboard page) everywhere in the app.</summary>
    public static class Usages
    {
        public sealed class Entry { public byte Usage; public string Name; public ushort Scan; public bool Extended; }

        public static readonly List<Entry> All = new List<Entry>();
        static readonly Dictionary<byte, Entry> byUsage = new Dictionary<byte, Entry>();
        static readonly Dictionary<int, Entry> byScan = new Dictionary<int, Entry>();

        static void Add(byte usage, string name, int scan, bool ext)
        {
            Entry e = new Entry(); e.Usage = usage; e.Name = name; e.Scan = (ushort)scan; e.Extended = ext;
            All.Add(e); byUsage[usage] = e;
            if (scan != 0) byScan[scan | (ext ? 0x100 : 0)] = e;
        }

        static Usages()
        {
            string letters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
            int[] ls = { 0x1E, 0x30, 0x2E, 0x20, 0x12, 0x21, 0x22, 0x23, 0x17, 0x24, 0x25, 0x26, 0x32, 0x31, 0x18, 0x19, 0x10, 0x13, 0x1F, 0x14, 0x16, 0x2F, 0x11, 0x2D, 0x15, 0x2C };
            for (int i = 0; i < 26; i++) Add((byte)(4 + i), letters[i].ToString(), ls[i], false);
            for (int i = 0; i < 10; i++) Add((byte)(0x1E + i), ((i + 1) % 10).ToString(), 2 + i, false);
            Add(0x28, "Enter", 0x1C, false); Add(0x29, "Esc", 0x01, false); Add(0x2A, "Backspace", 0x0E, false);
            Add(0x2B, "Tab", 0x0F, false); Add(0x2C, "Space", 0x39, false); Add(0x2D, "-", 0x0C, false);
            Add(0x2E, "=", 0x0D, false); Add(0x2F, "[", 0x1A, false); Add(0x30, "]", 0x1B, false);
            Add(0x31, "\\", 0x2B, false); Add(0x33, ";", 0x27, false); Add(0x34, "'", 0x28, false);
            Add(0x35, "`", 0x29, false); Add(0x36, ",", 0x33, false); Add(0x37, ".", 0x34, false);
            Add(0x38, "/", 0x35, false); Add(0x39, "Caps Lock", 0x3A, false);
            for (int i = 0; i < 10; i++) Add((byte)(0x3A + i), "F" + (i + 1), 0x3B + i, false);
            Add(0x44, "F11", 0x57, false); Add(0x45, "F12", 0x58, false);
            Add(0x46, "Print Screen", 0x37, true); Add(0x47, "Scroll Lock", 0x46, false); Add(0x48, "Pause", 0x45, false);
            Add(0x49, "Insert", 0x52, true); Add(0x4A, "Home", 0x47, true); Add(0x4B, "Page Up", 0x49, true);
            Add(0x4C, "Delete", 0x53, true); Add(0x4D, "End", 0x4F, true); Add(0x4E, "Page Down", 0x51, true);
            Add(0x4F, "Right", 0x4D, true); Add(0x50, "Left", 0x4B, true); Add(0x51, "Down", 0x50, true); Add(0x52, "Up", 0x48, true);
            Add(0x53, "Num Lock", 0x45, true); Add(0x54, "Num /", 0x35, true); Add(0x55, "Num *", 0x37, false);
            Add(0x56, "Num -", 0x4A, false); Add(0x57, "Num +", 0x4E, false); Add(0x58, "Num Enter", 0x1C, true);
            int[] np = { 0x4F, 0x50, 0x51, 0x4B, 0x4C, 0x4D, 0x47, 0x48, 0x49, 0x52 };
            for (int i = 0; i < 10; i++) Add((byte)(0x59 + i), "Num " + (i + 1) % 10, np[i], false);
            Add(0x63, "Num .", 0x53, false); Add(0x65, "Menu", 0x5D, true);
            for (int i = 0; i < 11; i++) Add((byte)(0x68 + i), "F" + (13 + i), 0x64 + i, false);
            Add(0x73, "F24", 0x76, false);
            Add(0xE0, "Left Ctrl", 0x1D, false); Add(0xE1, "Left Shift", 0x2A, false); Add(0xE2, "Left Alt", 0x38, false); Add(0xE3, "Left Win", 0x5B, true);
            Add(0xE4, "Right Ctrl", 0x1D, true); Add(0xE5, "Right Shift", 0x36, false); Add(0xE6, "Right Alt", 0x38, true); Add(0xE7, "Right Win", 0x5C, true);
        }

        public static Entry Get(byte usage) { Entry e; return byUsage.TryGetValue(usage, out e) ? e : null; }
        public static string Name(byte usage) { Entry e = Get(usage); return e == null ? string.Format("Key {0:X2}", usage) : e.Name; }

        /// <summary>0 when the scan code is not a key this app handles.</summary>
        public static byte FromScan(int scan, bool extended)
        {
            Entry e; return byScan.TryGetValue((scan & 0xFF) | (extended ? 0x100 : 0), out e) ? e.Usage : (byte)0;
        }

        public static bool IsModifier(byte usage) { return usage >= 0xE0 && usage <= 0xE7; }
        public static bool IsLetter(byte usage) { return usage >= 4 && usage <= 0x1D; }

        /// <summary>The key and shift state that type a character on a US layout, or 0.</summary>
        public static byte FromChar(char c, out bool shift)
        {
            shift = false;
            if (c >= 'a' && c <= 'z') return (byte)(4 + c - 'a');
            if (c >= 'A' && c <= 'Z') { shift = true; return (byte)(4 + c - 'A'); }
            const string plain = "1234567890-=[]\\;'`,./";
            const string upper = "!@#$%^&*()_+{}|:\"~<>?";
            byte[] u = { 0x1E, 0x1F, 0x20, 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x2D, 0x2E, 0x2F, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38 };
            int i = plain.IndexOf(c);
            if (i < 0) { i = upper.IndexOf(c); shift = i >= 0; }
            if (i >= 0) return u[i];
            if (c == ' ') return 0x2C;
            if (c == '\n') return 0x28;
            if (c == '\t') return 0x2B;
            return 0;
        }

        public static readonly KeyValuePair<int, string>[] Media =
        {
            M(0xCD, "Play / pause"), M(0xB7, "Stop"), M(0xB5, "Next track"), M(0xB6, "Previous track"),
            M(0xE9, "Volume up"), M(0xEA, "Volume down"), M(0xE2, "Mute"),
            M(0x6F, "Screen brighter"), M(0x70, "Screen dimmer"),
            M(0x183, "Media player"), M(0x192, "Calculator"), M(0x18A, "Mail"), M(0x194, "My Computer"),
            M(0x221, "Web search"), M(0x223, "Web home"), M(0x224, "Web back"), M(0x225, "Web forward"), M(0x226, "Web stop"), M(0x227, "Web refresh"), M(0x22A, "Web favourites")
        };
        static KeyValuePair<int, string> M(int u, string n) { return new KeyValuePair<int, string>(u, n); }
        public static string MediaName(int u) { foreach (KeyValuePair<int, string> m in Media) if (m.Key == u) return m.Value; return string.Format("Media {0:X3}", u); }
    }

    public sealed class PhysicalKey
    {
        public string Id, Label;
        public double X, Y, W;
        public byte Usage;
        /// <summary>Index in the keyboard's key and light tables. The defaults come from related keyboards.</summary>
        public int DefaultSlot;
    }

    public static class Layout
    {
        public const byte FnUsage = 0xAF;
        public static readonly List<PhysicalKey> Keys = new List<PhysicalKey>();
        public const double Width = 17, Height = 5;

        static double x;
        static void K(int row, double w, string label, byte usage, int slot)
        {
            PhysicalKey k = new PhysicalKey();
            k.Id = usage == FnUsage ? "Fn" : Usages.Name(usage); k.Label = label; k.X = x; k.Y = row; k.W = w; k.Usage = usage; k.DefaultSlot = slot;
            Keys.Add(k); x += w;
        }

        static Layout()
        {
            x = 0; K(0, 1, "Esc", 0x29, 1);
            for (int i = 0; i < 10; i++) K(0, 1, ((i + 1) % 10).ToString(), (byte)(0x1E + i), 20 + i);
            K(0, 1, "-", 0x2D, 30); K(0, 1, "=", 0x2E, 31); K(0, 2, "Backspace", 0x2A, 103); K(0, 1, "Ins", 0x49, 116); K(0, 1, "Home", 0x4A, 117);

            x = 0; K(1, 1.5, "Tab", 0x2B, 37); Row(1, "QWERTYUIOP", 38);
            K(1, 1, "[", 0x2F, 48); K(1, 1, "]", 0x30, 49); K(1, 1.5, "\\", 0x31, 67); K(1, 1, "Del", 0x4C, 119); K(1, 1, "End", 0x4D, 120);

            x = 0; K(2, 1.75, "Caps", 0x39, 55); Row(2, "ASDFGHJKL", 56);
            K(2, 1, ";", 0x33, 65); K(2, 1, "'", 0x34, 66); K(2, 2.25, "Enter", 0x28, 85); K(2, 1, "Pause", 0x48, 115); K(2, 1, "PgUp", 0x4B, 118);

            x = 0; K(3, 2.25, "Shift", 0xE1, 73); Row(3, "ZXCVBNM", 74);
            K(3, 1, ",", 0x36, 81); K(3, 1, ".", 0x37, 82); K(3, 1, "/", 0x38, 83); K(3, 2.75, "Shift", 0xE5, 84); K(3, 1, "\u2191", 0x52, 101); K(3, 1, "PgDn", 0x4E, 121);

            x = 0; K(4, 1.25, "Ctrl", 0xE0, 91); K(4, 1.25, "Win", 0xE3, 92); K(4, 1.25, "Alt", 0xE2, 93); K(4, 6.25, "Space", 0x2C, 94);
            K(4, 1.25, "Alt", 0xE6, 95); K(4, 1.25, "Fn", FnUsage, 96); K(4, 1.25, "Ctrl", 0xE4, 98);
            x = 14; K(4, 1, "\u2190", 0x50, 99); K(4, 1, "\u2193", 0x51, 100); K(4, 1, "\u2192", 0x4F, 102);
        }

        static void Row(int row, string letters, int slot)
        {
            foreach (char c in letters) K(row, 1, c.ToString(), (byte)(4 + c - 'A'), slot++);
        }

        public static PhysicalKey Find(string id) { foreach (PhysicalKey k in Keys) if (k.Id == id) return k; return null; }
        public static PhysicalKey FindUsage(byte u) { foreach (PhysicalKey k in Keys) if (k.Usage == u) return k; return null; }
    }
}
