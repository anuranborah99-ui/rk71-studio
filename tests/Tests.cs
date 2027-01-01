// SPDX-License-Identifier: MIT
// Runs without a keyboard. build.ps1 compiles and runs this before the app.
using System;
using System.Collections.Generic;
using System.IO;
using Rk71;

static class Tests
{
    static int passed, failed;

    static void Is(string what, object expected, object actual)
    {
        if (Equals(expected, actual)) { passed++; return; }
        failed++; Console.WriteLine("FAIL {0}\n  expected: {1}\n  actual:   {2}", what, expected, actual);
    }

    static void Throws(string what, Action a)
    {
        try { a(); } catch (KeyboardException) { passed++; return; }
        failed++; Console.WriteLine("FAIL {0}: nothing was thrown", what);
    }

    static string Text(byte[] b) { return BitConverter.ToString(b); }

    // ---- engine harness ----

    sealed class Record : ISink
    {
        public readonly List<string> Out = new List<string>();
        static string N(byte u) { return (SoftAction.KeyName(u) ?? "?").Substring(3); }
        public void Key(byte u, bool d) { Out.Add((d ? "+" : "-") + N(u)); }
        public void Text(string t) { Out.Add("\"" + t + "\""); }
        public void MouseButton(int b, bool d) { Out.Add((d ? "+" : "-") + "btn" + b); }
        public void MouseMove(int x, int y) { Out.Add("move"); }
        public void Wheel(int v, int h) { Out.Add("wheel"); }
        public void Media(int u) { Out.Add("media" + u.ToString("X")); }
    }

    /// <summary>Script: "+A -A" press and release, "50" waits 50 ms with the timer running. Passed-through keys show the same as sent ones.</summary>
    static string Play(SoftSettings s, string script)
    {
        Record r = new Record(); Engine e = new Engine(r, s); long t = 1000;
        foreach (string w in script.Split(' '))
        {
            int ms;
            if (char.IsDigit(w[0]) && int.TryParse(w, out ms)) { for (int i = 0; i < ms; i += 5) { t += 5; e.Tick(t); } continue; }
            string err; byte u = SoftAction.Parse("KC_" + w.Substring(1), out err).Usage; bool down = w[0] == '+';
            t += 1;
            if (!e.OnKey(u, down, t)) r.Key(u, down);
        }
        return string.Join(" ", r.Out.ToArray());
    }

    static SoftSettings Map(params string[] pairs)
    {
        SoftSettings s = new SoftSettings(); s.Repair();
        for (int i = 0; i < pairs.Length; i += 3) s.Layers[int.Parse(pairs[i])]["KC_" + pairs[i + 1]] = pairs[i + 2];
        return s;
    }

    static void EngineTests()
    {
        Is("plain keys pass through", "+A +B -A -B", Play(Map(), "+A +B -A -B"));
        Is("remap", "+B -B", Play(Map("0", "A", "KC_B"), "+A -A"));
        Is("shortcut", "+LCTL +C -LCTL -C", Play(Map("0", "A", "LCTL(KC_C)"), "+A -A"));
        Is("disabled key", "", Play(Map("0", "A", "KC_NO"), "+A -A"));

        SoftSettings mt = Map("0", "A", "LCTL_T(KC_A)");
        Is("mod-tap tapped", "+A -A", Play(mt, "+A 50 -A"));
        Is("mod-tap held", "+LCTL -LCTL", Play(mt, "+A 250 -A"));
        Is("mod-tap held as Ctrl+C", "+LCTL +C -C -LCTL", Play(mt, "+A 250 +C -C -A"));
        Is("permissive hold", "+LCTL +C -C -LCTL", Play(mt, "+A 20 +C 20 -C 20 -A"));
        Is("rolling over a mod-tap types both", "+A -A +C -C", Play(mt, "+A 20 +C 20 -A 20 -C"));
        SoftSettings fast = Map("0", "A", "LCTL_T(KC_A)"); fast.HoldOnOtherKey = true;
        Is("hold on other key", "+LCTL +C -LCTL -C", Play(fast, "+A 20 +C 20 -A 20 -C"));
        Is("key held before a mod-tap", "+C -C +A -A", Play(mt, "+C +A 10 -C 10 -A"));

        SoftSettings lt = Map("0", "SPC", "LT(1,KC_SPC)", "1", "H", "KC_LEFT", "1", "J", "KC_TRNS");
        Is("layer-tap tapped", "+SPC -SPC", Play(lt, "+SPC 50 -SPC"));
        Is("layer-tap held", "+LEFT -LEFT", Play(lt, "+SPC 250 +H -H -SPC"));
        Is("transparent falls through", "+J -J", Play(lt, "+SPC 250 +J -J -SPC"));
        Is("key keeps its action when the layer ends", "+LEFT -LEFT", Play(lt, "+SPC 250 +H -SPC -H"));
        Is("MO", "+LEFT -LEFT +H -H", Play(Map("0", "CAPS", "MO(1)", "1", "H", "KC_LEFT"), "+CAPS +H -H -CAPS +H -H"));
        Is("TG", "+LEFT -LEFT +H -H", Play(Map("0", "CAPS", "TG(1)", "1", "H", "KC_LEFT"), "+CAPS -CAPS +H -H +CAPS -CAPS +H -H"));
        Is("TO and back", "+LEFT -LEFT +H -H", Play(Map("0", "CAPS", "TO(2)", "2", "H", "KC_LEFT", "2", "CAPS", "TO(0)"), "+CAPS -CAPS +H -H +CAPS -CAPS +H -H"));
        Is("OSL lasts one key", "+LEFT -LEFT +H -H", Play(Map("0", "CAPS", "OSL(1)", "1", "H", "KC_LEFT"), "+CAPS -CAPS +H -H +H -H"));
        Is("OSM lasts one key", "+LSFT +A -LSFT -A +B -B", Play(Map("0", "CAPS", "OSM(MOD_LSFT)"), "+CAPS -CAPS +A -A +B -B"));
        Is("OSM times out", "+A -A", Play(Map("0", "CAPS", "OSM(MOD_LSFT)"), "+CAPS -CAPS 3100 +A -A"));

        Is("caps word", "+LSFT +A -LSFT -A +LSFT +MINS -LSFT -MINS +1 -1 +SPC -SPC +B -B", Play(Map("0", "CAPS", "CW_TOGG"), "+CAPS -CAPS +A -A +MINS -MINS +1 -1 +SPC -SPC +B -B"));
        Is("repeat key", "+A -A +A -A", Play(Map("0", "CAPS", "QK_REP"), "+A -A +CAPS -CAPS"));
        Is("grave escape", "+ESC -ESC +LSFT +GRV -GRV -LSFT", Play(Map("0", "ESC", "QK_GESC"), "+ESC -ESC +LSFT +ESC -ESC -LSFT"));

        SoftSettings td = Map("0", "Q", "TD(0)"); DanceSetting d = new DanceSetting(); d.Tap = "KC_1"; d.Hold = "KC_2"; d.DoubleTap = "KC_3"; td.Dances.Add(d);
        Is("dance tap", "+1 -1", Play(td, "+Q 20 -Q 250"));
        Is("dance hold", "+2 -2", Play(td, "+Q 250 -Q"));
        Is("dance double", "+3 -3", Play(td, "+Q 20 -Q 20 +Q 20 -Q"));
        Is("dance ended by another key", "+1 -1 +X -X", Play(td, "+Q 20 -Q 20 +X -X"));
        SoftSettings td1 = Map("0", "Q", "TD(0)"); d = new DanceSetting(); d.Tap = "KC_1"; td1.Dances.Add(d);
        Is("dance without a double action", "+1 -1 +1 -1", Play(td1, "+Q 20 -Q 20 +Q 20 -Q 250"));
        Is("dance that does not exist", "", Play(Map("0", "Q", "TD(5)"), "+Q 20 -Q 250"));

        SoftSettings co = Map(); ComboSetting c = new ComboSetting(); c.Keys.Add("KC_J"); c.Keys.Add("KC_K"); c.Action = "KC_ESC"; co.Combos.Add(c);
        Is("combo", "+ESC -ESC", Play(co, "+J 10 +K 20 -K -J"));
        Is("combo released the other way", "+ESC -ESC", Play(co, "+J 10 +K 20 -J -K"));
        Is("combo too slow", "+J +K -J -K", Play(co, "+J 80 +K 80 -J -K"));
        Is("combo key alone", "+J -J", Play(co, "+J 10 -J"));
        Is("combo interrupted keeps the order", "+J +X -J -X", Play(co, "+J 10 +X -J -X"));

        SoftSettings ov = Map(); ov.Overrides.Add(new OverrideSetting());
        Is("override", "+LSFT -LSFT +DEL -DEL +LSFT -LSFT", Play(ov, "+LSFT +BSPC -BSPC -LSFT"));
        Is("override matches the right-hand modifier", "+RSFT -RSFT +DEL -DEL +RSFT -RSFT", Play(ov, "+RSFT +BSPC -BSPC -RSFT"));
        Is("override needs its modifier", "+BSPC -BSPC", Play(ov, "+BSPC -BSPC"));

        SoftSettings le = Map("0", "CAPS", "QK_LEAD"); le.Texts.Add("hello"); LeaderSetting l = new LeaderSetting(); l.Keys.Add("KC_G"); l.Keys.Add("KC_H"); l.Action = "TEXT(0)"; le.Leaders.Add(l);
        Is("leader", "\"hello\"", Play(le, "+CAPS -CAPS +G -G +H -H"));
        Is("leader without a match", "+A -A", Play(le, "+CAPS -CAPS +X -X +A -A"));
        Is("leader times out", "+A -A", Play(le, "+CAPS -CAPS +G -G 900 +A -A"));

        SoftSettings au = Map(); au.AutoShift = true;
        Is("auto shift tapped", "+A -A", Play(au, "+A 50 -A"));
        Is("auto shift held", "+LSFT +A -LSFT -A", Play(au, "+A 200 -A"));
        Is("auto shift fast typing", "+A +B -A -B", Play(au, "+A 20 +B 20 -A 20 -B").Replace("-A +B", "+B -A"));
        Is("auto shift leaves shortcuts alone", "+LCTL +C -C -LCTL", Play(au, "+LCTL +C 300 -C -LCTL"));

        SoftSettings lk = Map(); lk.LockWin = lk.LockAltF4 = true;
        Is("Windows key lock", "+A -A", Play(lk, "+LGUI -LGUI +A -A"));
        Is("Alt+F4 lock", "+LALT -LALT +F4 -F4", Play(lk, "+LALT +F4 -F4 -LALT +F4 -F4"));
        Is("mouse button", "+btn1 -btn1", Play(Map("0", "F1", "MS_BTN1"), "+F1 -F1"));
        Is("media", "mediaE9", Play(Map("0", "F1", "KC_VOLU"), "+F1 -F1"));
        Is("turbo repeats", true, Play(Map("0", "F1", "TURBO(KC_X)"), "+F1 200 -F1 200").Split(' ').Length >= 8);

        // Nothing may stay pressed, whatever the timing: random typing, then every key released.
        SoftSettings all = Map("0", "A", "LCTL_T(KC_A)", "0", "SPC", "LT(1,KC_SPC)", "1", "H", "S(KC_1)", "0", "CAPS", "OSM(MOD_LSFT)", "0", "Q", "TD(0)", "0", "E", "CW_TOGG", "0", "R", "OSL(1)");
        all.Dances.Add(new DanceSetting { Tap = "KC_1", Hold = "MO(1)", DoubleTap = "LCTL(KC_C)" }); all.Combos.Add(c); all.Overrides.Add(new OverrideSetting()); all.AutoShift = true;
        string[] keys = { "A", "SPC", "H", "CAPS", "Q", "E", "R", "J", "K", "X", "LSFT", "BSPC" }; Random rnd = new Random(71); int stuck = 0;
        for (int round = 0; round < 3000; round++)
        {
            HashSet<string> held = new HashSet<string>(); List<string> script = new List<string>();
            for (int i = 0; i < 14; i++) { string k = keys[rnd.Next(keys.Length)]; script.Add((held.Remove(k) ? "-" : held.Add(k) ? "+" : "") + k); if (rnd.Next(3) == 0) script.Add((rnd.Next(1, 50) * 5).ToString()); }
            foreach (string k in held) script.Add("-" + k);
            script.Add("5000");
            Dictionary<string, int> down = new Dictionary<string, int>();
            foreach (string o in Play(all, string.Join(" ", script.ToArray())).Split(' ')) if (o.Length > 1) down[o.Substring(1)] = o[0] == '+' ? 1 : 0;
            foreach (int v in down.Values) if (v > 0) { stuck++; if (stuck == 1) Console.WriteLine("  stuck after: " + string.Join(" ", script.ToArray())); break; }
        }
        Is("no key stays stuck in 3000 random runs", 0, stuck);
    }

    static void SyntaxTests()
    {
        string e;
        foreach (string s in new[] { "KC_A", "LCTL(LSFT(KC_T))", "MT(MOD_LCTL|MOD_LSFT,KC_A)", "LT(3,KC_SPC)", "MO(1)", "TG(7)", "TO(0)", "OSL(2)", "OSM(MOD_LALT)", "TD(4)", "TEXT(2)", "KC_TRNS", "KC_NO", "CW_TOGG", "QK_REP", "QK_LEAD", "QK_GESC", "AS_TOGG", "TURBO(KC_X)", "MS_BTN1", "MS_WHLD", "KC_VOLU" })
        {
            SoftAction a = SoftAction.Parse(s, out e); Is("round trip " + s, s, a == null ? e : a.ToString());
        }
        Is("short forms", "LCTL(KC_C)", SoftAction.Parse("C(kc_c)", out e).ToString());
        Is("LCTL_T", "MT(MOD_LCTL,KC_A)", SoftAction.Parse("LCTL_T(KC_A)", out e).ToString());
        foreach (string s in new[] { "", "KC_", "NOPE", "MO(8)", "MO(-1)", "MO(x)", "LT(1)", "MT(KC_A,KC_B)", "LCTL(MO(1))", "LT(1,MO(2))", "LCTL(KC_C", "(KC_A)", "MO()" })
        {
            SoftAction a = SoftAction.Parse(s, out e); Is("rejects \"" + s + "\"", true, a == null && !string.IsNullOrEmpty(e));
        }
    }

    static void TableTests(string folder)
    {
        byte[] real = Convert.FromBase64String(File.ReadAllText(Path.Combine(folder, "rk71-light.b64")));
        Lighting l = Lighting.FromBytes(real);
        Is("real lighting table is valid", null, Table.Light.Problem(real));
        Is("real lighting survives a round trip", Text(real), Text(l.ToBytes()));
        Is("active effect", "Pinwheel", Lighting.Names[l.Active]);
        Is("real brightness and speed", "15 10", l.Effects[l.Active].Brightness + " " + l.Effects[l.Active].Speed);
        l.Active = -1; byte[] off = l.ToBytes();
        Is("off keeps a valid record", null, Table.Light.Problem(off)); Is("off is brightness 0", (byte)0, off[1088 + 9]);

        Is("Ctrl+C entry", "02010600", KeyAction.Key(1, 6).ToString());
        Is("bare modifier entry", "02010000", KeyAction.Key(0, 0xE0).ToString());
        Is("disabled entry", "05030000", KeyAction.Disabled.ToString());
        Is("calculator entry", "03920100", KeyAction.Media(0x192).ToString());
        Is("describe", "Ctrl+C", KeyAction.Key(1, 6).Describe(null));

        HashSet<int> slots = new HashSet<int>(); HashSet<string> ids = new HashSet<string>();
        foreach (PhysicalKey k in Layout.Keys) { slots.Add(k.DefaultSlot); ids.Add(k.Id); Is(k.Id + " is inside the board", true, k.X + k.W <= Layout.Width && k.DefaultSlot < Lighting.Leds); }
        Is("71 keys", 71, Layout.Keys.Count); Is("71 different slots", 71, slots.Count); Is("71 different names", 71, ids.Count);

        List<Macro> ms = new List<Macro>(); for (int i = 0; i < 100; i++) ms.Add(new Macro());
        Is("no macros is the factory table", Text(new DemoTransport().Flash[Table.Macros]), Text(MacroTable.ToBytes(ms)));
        ms[0].Steps = Macro.Type("Hi", 20); ms[3].Steps.Add(new MacroStep(true, 4, 500)); ms[3].Steps.Add(new MacroStep(false, 4, 3));
        byte[] mb = MacroTable.ToBytes(ms); List<Macro> back = MacroTable.FromBytes(mb);
        Is("macro table is valid", null, Table.Macros.Problem(mb));
        Is("first macro starts after the directory", 400, mb[0] | mb[1] << 8);
        Is("an unused slot between macros", "FF-FF-FF-FF", BitConverter.ToString(mb, 4, 4));
        Is("after the last macro", "00-00-00-00", BitConverter.ToString(mb, 16, 4));
        Is("Hi is 6 steps", 6, back[0].Steps.Count); Is("delay kept", 500, back[3].Steps[0].Delay); Is("shortest delay is 10", 10, back[3].Steps[1].Delay);
        Is("empty macro stays empty", 0, back[1].Steps.Count);
        ms[5].Steps = Macro.Type(new string('a', 200), 10); Throws("too many macros", delegate { MacroTable.ToBytes(ms); });
        List<Macro> full = new List<Macro>(); Macro big = new Macro(); full.Add(big);
        while (MacroTable.Used(full) + 8 <= MacroTable.Capacity) big.Steps.Add(new MacroStep(true, 4, 10));
        Is("a full table keeps its end marker", null, Table.Macros.Problem(MacroTable.ToBytes(full)));
        Is("a full table reads back", big.Steps.Count, MacroTable.FromBytes(MacroTable.ToBytes(full))[0].Steps.Count);
    }

    static void ProtocolTests()
    {
        DemoTransport demo = new DemoTransport(); Keyboard k = new Keyboard(demo);
        byte[] keys = KeyLayer.Empty(); KeyLayer.Set(keys, 55, KeyAction.Key(0, 0x29));
        Throws("no write before a read", delegate { k.Write(Table.Base, keys); });
        Is("nothing was committed", 0, demo.Commits);
        foreach (Table t in Table.Config) Is("read " + t.Title, Text(demo.Flash[t]), Text(k.Read(t)));
        k.Write(Table.Base, keys);
        Is("key layer written", Text(keys), Text(demo.Flash[Table.Base]));
        Throws("table without an end marker", delegate { k.Write(Table.Base, new byte[640]); });
        Throws("table of the wrong size", delegate { k.Write(Table.Base, new byte[704]); });
        int commits = demo.Commits; demo.CorruptNextWrite = true; Lighting l = new Lighting(); l.Active = 4;
        Throws("a damaged transfer is not applied", delegate { k.Write(Table.Light, l.ToBytes()); });
        Is("still the old commit count", commits, demo.Commits);
        k.Write(Table.Light, l.ToBytes()); Is("lighting written", "Breathing", Lighting.Names[Lighting.FromBytes(demo.Flash[Table.Light]).Active]);
        Is("sizes measured on the RK71", "10 18 41 1", Table.Base.Pages + " " + Table.Light.Pages + " " + Table.Macros.Pages + " " + Table.Options.Pages);
        Throws("device info is read-only", delegate { k.Write(Table.Info, new byte[128]); });
    }

    /// <summary>A demo keyboard that answers one command only after several polls, and mishandles a repeat of it like a real one may.</summary>
    sealed class Slow : ITransport
    {
        public readonly DemoTransport Demo = new DemoTransport();
        public byte Op; public int Polls, Sent, Waited;
        byte[] answer; int left;
        public string Name { get { return Demo.Name; } }
        public bool IsDemo { get { return true; } }
        public int Revision { get { return Demo.Revision; } }
        public void Pause(int ms) { if (answer != null) Waited += ms; }
        public void Dispose() { }
        public void Set(byte[] r)
        {
            bool mine = r[0] == 4 && r[1] == Op;
            if (mine && answer != null && Op != Table.Light.WriteOp) { Sent++; answer[3] = 0xFF; left = 0; return; }
            Demo.Set(r); answer = null;
            if (mine) { Sent++; answer = Demo.Get(); left = Polls; }
        }
        public byte[] Get()
        {
            if (answer == null) return Demo.Get();
            byte[] r = (byte[])answer.Clone(); if (left > 0) { left--; r[3] = 0; } return r;
        }
    }

    static void SlowTests()
    {
        Lighting l = new Lighting(); l.Active = 4;
        foreach (byte op in new byte[] { Table.Light.WriteOp, 0x02, 0xF0 })
        {
            string name = op.ToString("X2");
            Slow slow = new Slow(); Keyboard k = new Keyboard(slow); k.Read(Table.Light); slow.Op = op; slow.Polls = 12; string error = null;
            try { k.Write(Table.Light, l.ToBytes()); } catch (KeyboardException e) { error = e.Message; }
            Is("slow " + name + " is waited for", null, error);
            Is("slow " + name + " is not repeated", op == 0x02 ? 2 : 1, slow.Sent);
            Is("slow " + name + " stores the table", Text(l.ToBytes()), Text(slow.Demo.Flash[Table.Light]));

            slow = new Slow(); k = new Keyboard(slow); k.Read(Table.Light); slow.Op = op; slow.Polls = int.MaxValue;
            Throws("unanswered " + name, delegate { k.Write(Table.Light, l.ToBytes()); });
            Is("unanswered " + name + " is sent once", 1, slow.Sent);
            Is("unanswered " + name + " waits about two seconds", true, slow.Waited >= 1900 && slow.Waited <= 2100);
            if (op == Table.Light.WriteOp)
            {
                slow.Op = 0;
                Throws("no command goes out while a write may be open", delegate { k.Read(Table.Light); });
                Throws("nor another write", delegate { k.Write(Table.Light, l.ToBytes()); });
            }
        }
    }

    static void FileTests()
    {
        string file = System.IO.Path.GetTempFileName();
        try
        {
            foreach (string bad in new[] { "{}", "{\"name\":\"x\",\"version\":\"1.0\"}", "{\"Tables\":{}}", "{\"Tables\":{\"other\":\"AA==\"}}", "{\"App\":\"Other\",\"Tables\":{\"base\":\"AA==\"}}", "[]", "not json", "" })
            { System.IO.File.WriteAllText(file, bad); Throws("import refuses " + bad, delegate { Store.Load(file); }); }
            System.IO.File.WriteAllText(file, "{\"App\":\"RK71 Studio\",\"Name\":\"ok\",\"Tables\":{\"base\":\"" + Convert.ToBase64String(KeyLayer.Empty()) + "\"}}");
            Is("import accepts a profile", "ok", Store.Load(file).Name);
        }
        finally { System.IO.File.Delete(file); }
    }

    static int Main(string[] args)
    {
        SyntaxTests(); TableTests(args.Length > 0 ? args[0] : "tests"); ProtocolTests(); SlowTests(); FileTests(); EngineTests();
        Console.WriteLine("{0} passed, {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
