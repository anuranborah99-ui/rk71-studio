// SPDX-License-Identifier: MIT
// Runs QMK-style functions on a stream of key events. It knows nothing about Windows, so the tests can drive it.
using System;
using System.Collections.Generic;

namespace Rk71
{
    /// <summary>Where the engine's output goes.</summary>
    public interface ISink
    {
        void Key(byte usage, bool down);
        void Text(string text);
        void MouseButton(int button, bool down);
        void MouseMove(int dx, int dy);
        void Wheel(int vertical, int horizontal);
        void Media(int usage);
    }

    /// <summary>
    /// Events go through three stages: combos, then tap-or-hold decisions, then actions. A key with nothing assigned is
    /// passed through untouched, unless an earlier key is still undecided; then it waits so that the order stays right.
    /// All calls must come from one thread.
    /// </summary>
    public sealed class Engine
    {
        struct Ev { public byte Usage; public bool Down; public long Time; }

        sealed class Pending
        {
            public byte Usage; public SoftAction Action; public long Time;
            public bool AutoShift, Dance; public int Taps; public bool Down;
            public readonly List<Ev> Later = new List<Ev>();
        }

        sealed class Combo { public HashSet<byte> Keys; public SoftAction Action; }
        sealed class Leader { public List<byte> Keys; public SoftAction Action; }
        sealed class Override { public int Mods; public byte Key; public SoftAction Action; }
        sealed class Dance { public SoftAction Tap, Hold, Double; }

        /// <summary>Counts output, so that a key is not passed through ahead of what was just sent.</summary>
        sealed class Counter : ISink
        {
            readonly ISink to; public int Sent;
            public Counter(ISink s) { to = s; }
            public void Key(byte usage, bool down) { Sent++; to.Key(usage, down); }
            public void Text(string text) { Sent++; to.Text(text); }
            public void MouseButton(int button, bool down) { Sent++; to.MouseButton(button, down); }
            public void MouseMove(int dx, int dy) { to.MouseMove(dx, dy); }
            public void Wheel(int vertical, int horizontal) { to.Wheel(vertical, horizontal); }
            public void Media(int usage) { Sent++; to.Media(usage); }
        }

        readonly Counter sink;
        SoftSettings set;
        readonly Dictionary<byte, SoftAction>[] layers = new Dictionary<byte, SoftAction>[SoftAction.Layers];
        readonly List<Combo> combos = new List<Combo>();
        readonly List<Leader> leaders = new List<Leader>();
        readonly List<Override> overrides = new List<Override>();
        readonly List<Dance> dances = new List<Dance>();

        readonly HashSet<byte> physical = new HashSet<byte>();
        /// <summary>What to do when a held key is released. Null means the key was passed through.</summary>
        readonly Dictionary<byte, Action> release = new Dictionary<byte, Action>();
        readonly Dictionary<byte, byte> repeats = new Dictionary<byte, byte>();
        readonly int[] output = new int[256];
        readonly List<Ev> comboBuffer = new List<Ev>();
        readonly HashSet<byte> comboEaten = new HashSet<byte>();
        Pending pending;

        readonly int[] momentary = new int[SoftAction.Layers];
        int toggled, oneShotLayer = -1, oneShotMods;
        long oneShotAt, now;
        bool capsWord, autoShift;
        List<byte> leading; long leaderAt;
        SoftAction last;
        readonly Dictionary<byte, SoftAction> turbo = new Dictionary<byte, SoftAction>();
        readonly HashSet<int> moving = new HashSet<int>();
        long turboAt, moveAt, moveStart;

        public Engine(ISink s, SoftSettings settings) { sink = new Counter(s); Load(settings); }

        public bool CapsWordOn { get { return capsWord; } }
        public int TopLayer { get { for (int i = SoftAction.Layers - 1; i > 0; i--) if (LayerOn(i)) return i; return 0; } }
        /// <summary>True while a timer decides something, so Tick has to be called.</summary>
        public bool Busy { get { return pending != null || comboBuffer.Count > 0 || leading != null || oneShotMods != 0 || oneShotLayer >= 0 || turbo.Count > 0 || moving.Count > 0; } }

        static SoftAction Parse(string s) { string e; return SoftAction.Parse(s, out e); }
        static byte KeyCode(string s) { SoftAction a = Parse(s); return a != null && a.Kind == SoftKind.Key && a.Mods == 0 ? a.Usage : (byte)0; }

        public void Load(SoftSettings s)
        {
            Reset();
            set = s; s.Repair(); autoShift = s.AutoShift;
            for (int i = 0; i < layers.Length; i++)
            {
                layers[i] = new Dictionary<byte, SoftAction>();
                foreach (KeyValuePair<string, string> p in s.Layers[i])
                {
                    byte k = KeyCode(p.Key); SoftAction a = Parse(p.Value);
                    if (k != 0 && a != null) layers[i][k] = a;
                }
            }
            combos.Clear(); leaders.Clear(); overrides.Clear(); dances.Clear();
            foreach (ComboSetting c in s.Combos)
            {
                Combo x = new Combo(); x.Keys = new HashSet<byte>(); x.Action = Parse(c.Action);
                foreach (string k in c.Keys) x.Keys.Add(KeyCode(k));
                if (x.Action != null && x.Keys.Count > 1 && !x.Keys.Contains(0)) combos.Add(x);
            }
            foreach (LeaderSetting l in s.Leaders)
            {
                Leader x = new Leader(); x.Keys = new List<byte>(); x.Action = Parse(l.Action);
                foreach (string k in l.Keys) x.Keys.Add(KeyCode(k));
                if (x.Action != null && x.Keys.Count > 0 && !x.Keys.Contains(0)) leaders.Add(x);
            }
            foreach (OverrideSetting o in s.Overrides)
            {
                Override x = new Override(); SoftAction m = Parse("OSM(" + o.Mods + ")");
                x.Key = KeyCode(o.Key); x.Action = Parse(o.Action);
                if (m == null || m.Mods == 0 || x.Key == 0 || x.Action == null) continue;
                x.Mods = m.Mods; overrides.Add(x);
            }
            foreach (DanceSetting d in s.Dances) { Dance x = new Dance(); x.Tap = Parse(d.Tap); x.Hold = Parse(d.Hold); x.Double = Parse(d.DoubleTap); dances.Add(x); }
        }

        /// <summary>Releases everything the engine holds down and forgets all state.</summary>
        public void Reset()
        {
            foreach (Action a in new List<Action>(release.Values)) if (a != null) a();
            release.Clear(); repeats.Clear(); comboBuffer.Clear(); comboEaten.Clear(); pending = null; physical.Clear(); turbo.Clear(); moving.Clear();
            Array.Clear(momentary, 0, momentary.Length); Array.Clear(output, 0, output.Length);
            toggled = 0; oneShotLayer = -1; oneShotMods = 0; capsWord = false; leading = null;
        }

        // ---- input ----

        /// <summary>Returns true when the original event must be dropped because the engine sends its own.</summary>
        public bool OnKey(byte usage, bool down, long time)
        {
            now = time;
            int before = sink.Sent;
            Tick(time);
            if (down && !physical.Add(usage)) return Repeat(usage);
            if (!down) physical.Remove(usage);
            Ev e = new Ev(); e.Usage = usage; e.Down = down; e.Time = time;
            return ComboStage(e, sink.Sent == before);
        }

        bool Repeat(byte usage)
        {
            byte sent;
            if (repeats.TryGetValue(usage, out sent)) { sink.Key(sent, true); return true; }
            Action a; return !release.TryGetValue(usage, out a) || a != null;
        }

        public void Tick(long time)
        {
            now = time;
            if (comboBuffer.Count > 0 && time - comboBuffer[0].Time >= set.ComboTerm) FlushCombo();
            if (pending != null)
            {
                int term = pending.AutoShift ? set.AutoShiftTimeout : set.TappingTerm;
                if (time - pending.Time >= term) Resolve(pending.Down, false);
            }
            if (oneShotMods != 0 && time - oneShotAt > set.OneShotTimeout) oneShotMods = 0;
            if (oneShotLayer >= 0 && time - oneShotAt > set.OneShotTimeout) oneShotLayer = -1;
            if (leading != null && time - leaderAt >= set.LeaderTimeout) EndLeader();
            if (turbo.Count > 0 && time - turboAt >= set.TurboInterval) { turboAt = time; foreach (SoftAction t in turbo.Values) Tap(t); }
            if (moving.Count > 0 && time - moveAt >= 15) { moveAt = time; Move(); }
        }

        // ---- stage 1: combos ----

        bool ComboStage(Ev e, bool direct)
        {
            if (!e.Down && comboEaten.Remove(e.Usage)) { Action a; if (release.TryGetValue(e.Usage, out a)) { release.Remove(e.Usage); if (a != null) a(); } return true; }
            if (combos.Count == 0 || leading != null) return Decide(e, direct);
            if (!e.Down) { if (comboBuffer.Count == 0) return Decide(e, direct); FlushCombo(); Decide(e, false); return true; }

            HashSet<byte> keys = new HashSet<byte>(); foreach (Ev b in comboBuffer) keys.Add(b.Usage);
            keys.Add(e.Usage);
            Combo exact = null; bool longer = false;
            foreach (Combo c in combos) if (keys.IsSubsetOf(c.Keys)) { if (c.Keys.Count == keys.Count) exact = c; else longer = true; }
            if (exact == null && !longer)
            {
                if (comboBuffer.Count == 0) return Decide(e, direct);
                FlushCombo();
                ComboStage(e, false);
                return true;
            }
            comboBuffer.Add(e);
            if (exact != null && !longer) FireCombo(exact);
            return true;
        }

        void FireCombo(Combo c)
        {
            byte owner = comboBuffer[0].Usage;
            foreach (Ev b in comboBuffer) comboEaten.Add(b.Usage);
            comboBuffer.Clear();
            Start(owner, c.Action);
        }

        void FlushCombo()
        {
            HashSet<byte> keys = new HashSet<byte>(); foreach (Ev b in comboBuffer) keys.Add(b.Usage);
            foreach (Combo c in combos) if (c.Keys.SetEquals(keys)) { FireCombo(c); return; }
            List<Ev> all = new List<Ev>(comboBuffer); comboBuffer.Clear();
            foreach (Ev e in all) Decide(e, false);
        }

        // ---- stage 2: tap or hold ----

        bool Decide(Ev e, bool direct)
        {
            if (pending == null) return Act(e, direct);
            Pending p = pending;
            if (e.Usage == p.Usage)
            {
                if (!e.Down)
                {
                    if (p.Dance && p.Later.Count == 0) { p.Down = false; p.Taps++; p.Time = e.Time; if (p.Taps >= 2) Resolve(false, false); }
                    else { p.Down = false; Resolve(false, true); }
                }
                else if (p.Dance) { p.Down = true; p.Time = e.Time; }
                return true;
            }
            if (p.Dance && !p.Down) { Resolve(false, false); Decide(e, false); return true; }
            // Releases of keys pressed earlier do not decide anything.
            if (!e.Down && !Waiting(p, e.Usage)) return Act(e, direct);
            p.Later.Add(e);
            if (p.AutoShift) { if (e.Down) Resolve(false, false); }
            else if (e.Down ? set.HoldOnOtherKey : set.PermissiveHold) Resolve(true, false);
            return true;
        }

        static bool Waiting(Pending p, byte usage) { foreach (Ev e in p.Later) if (e.Usage == usage && e.Down) return true; return false; }

        void Resolve(bool hold, bool released)
        {
            Pending p = pending; pending = null;
            SoftAction a;
            if (p.Dance)
            {
                Dance d = p.Action.Arg < dances.Count ? dances[p.Action.Arg] : new Dance();
                int taps = p.Taps + (hold ? 1 : 0);
                a = hold && taps == 1 ? d.Hold ?? d.Tap : taps >= 2 ? d.Double ?? d.Tap : d.Tap;
                // Two taps without a double-tap action are two taps.
                if (taps >= 2 && d.Double == null && a != null) Tap(a);
            }
            else if (p.AutoShift) a = SoftAction.KeyOf(p.Usage, hold ? 2 : 0);
            else if (hold && p.Action.Kind == SoftKind.LayerTap) { a = new SoftAction(); a.Kind = SoftKind.Momentary; a.Arg = p.Action.Arg; }
            else if (hold) a = SoftAction.KeyOf(0, p.Action.Arg);
            else a = SoftAction.KeyOf(p.Action.Usage, p.Action.Mods);

            if (a != null)
            {
                Start(p.Usage, a);
                if (!p.Down) { Action r; if (release.TryGetValue(p.Usage, out r)) { release.Remove(p.Usage); repeats.Remove(p.Usage); if (r != null) r(); } }
            }
            else if (p.Down) release[p.Usage] = delegate { };
            foreach (Ev e in p.Later) Decide(e, false);
        }

        // ---- stage 3: actions ----

        bool LayerOn(int i) { return i == 0 || momentary[i] > 0 || (toggled & 1 << i) != 0 || oneShotLayer == i; }

        SoftAction Lookup(byte usage)
        {
            for (int i = SoftAction.Layers - 1; i >= 0; i--)
            {
                SoftAction a;
                if (LayerOn(i) && layers[i].TryGetValue(usage, out a) && a.Kind != SoftKind.Transparent) return a;
            }
            return null;
        }

        int HeldMods { get { int m = 0; for (int i = 0; i < 8; i++) if (output[0xE0 + i] > 0) m |= 1 << i; return m; } }

        static bool ModsMatch(int wanted, int held)
        {
            // A left modifier in a rule also matches the right one.
            for (int i = 0; i < 4; i++) if ((wanted & 1 << i) != 0 && (held & (0x11 << i)) == 0) return false;
            for (int i = 4; i < 8; i++) if ((wanted & 1 << i) != 0 && (held & 1 << i) == 0) return false;
            return true;
        }

        bool Act(Ev e, bool direct)
        {
            if (!e.Down)
            {
                Action r;
                if (!release.TryGetValue(e.Usage, out r)) return !direct;
                release.Remove(e.Usage); repeats.Remove(e.Usage);
                if (r != null) { r(); return true; }
                output[e.Usage] = 0;
                if (!direct) { sink.Key(e.Usage, false); return true; }
                return false;
            }

            if (leading != null && !Usages.IsModifier(e.Usage))
            {
                leading.Add(e.Usage); leaderAt = e.Time; release[e.Usage] = delegate { };
                bool more = false; Leader hit = null;
                foreach (Leader l in leaders)
                {
                    if (l.Keys.Count < leading.Count) continue;
                    bool same = true; for (int i = 0; i < leading.Count; i++) same &= l.Keys[i] == leading[i];
                    if (same) { if (l.Keys.Count == leading.Count) hit = l; else more = true; }
                }
                if (!more) { leading = null; if (hit != null) Tap(hit.Action); }
                return true;
            }

            int held = HeldMods;
            foreach (Override o in overrides)
                if (o.Key == e.Usage && ModsMatch(o.Mods, held))
                {
                    List<byte> lifted = new List<byte>();
                    for (int i = 0; i < 8; i++) if ((held & 1 << i) != 0 && (o.Mods & (0x11 << (i % 4))) != 0) lifted.Add((byte)(0xE0 + i));
                    foreach (byte m in lifted) sink.Key(m, false);
                    Tap(o.Action);
                    foreach (byte m in lifted) sink.Key(m, true);
                    release[e.Usage] = delegate { };
                    return true;
                }

            SoftAction a = Lookup(e.Usage);
            bool usedLayer = oneShotLayer >= 0 && !Usages.IsModifier(e.Usage);
            bool plain = a == null;
            if (plain) a = SoftAction.KeyOf(e.Usage, 0);

            if ((set.LockWin && (e.Usage == 0xE3 || e.Usage == 0xE7)) || ((held & 0x44) != 0 && ((set.LockAltTab && e.Usage == 0x2B) || (set.LockAltF4 && e.Usage == 0x3D))))
            { release[e.Usage] = delegate { }; return true; }

            if (a.Kind == SoftKind.ModTap || a.Kind == SoftKind.LayerTap || a.Kind == SoftKind.TapDance || (plain && autoShift && held == 0 && oneShotMods == 0 && !capsWord && Shiftable(e.Usage)))
            {
                pending = new Pending();
                pending.Usage = e.Usage; pending.Action = a; pending.Time = e.Time; pending.Down = true;
                pending.AutoShift = a.Kind == SoftKind.Key; pending.Dance = a.Kind == SoftKind.TapDance;
                if (usedLayer) oneShotLayer = -1;
                return true;
            }

            if (plain && direct && !capsWord && oneShotMods == 0)
            {
                release[e.Usage] = null; output[e.Usage] = 1;
                if (!Usages.IsModifier(e.Usage)) last = SoftAction.KeyOf(e.Usage, held);
                if (usedLayer) oneShotLayer = -1;
                return false;
            }
            Start(e.Usage, a);
            if (usedLayer && a.Kind != SoftKind.OneShotLayer) oneShotLayer = -1;
            return true;
        }

        static bool Shiftable(byte u) { return (u >= 4 && u <= 0x27) || (u >= 0x2D && u <= 0x38); }

        void Out(byte usage, bool down)
        {
            if (usage == 0) return;
            output[usage] = Math.Max(0, output[usage] + (down ? 1 : -1));
            sink.Key(usage, down);
        }

        void OutMods(int mods, bool down)
        {
            if (down) { for (int i = 0; i < 8; i++) if ((mods & 1 << i) != 0) Out((byte)(0xE0 + i), true); }
            else for (int i = 7; i >= 0; i--) if ((mods & 1 << i) != 0) Out((byte)(0xE0 + i), false);
        }

        /// <summary>Presses an action for a held key and remembers how to release it.</summary>
        void Start(byte owner, SoftAction a)
        {
            Action up = delegate { };
            switch (a.Kind)
            {
                case SoftKind.Key: up = PressKey(owner, a); break;
                case SoftKind.Momentary: { int l = a.Arg; momentary[l]++; up = delegate { if (momentary[l] > 0) momentary[l]--; }; break; }
                case SoftKind.Toggle: toggled ^= 1 << a.Arg; break;
                case SoftKind.To: toggled = a.Arg == 0 ? 0 : 1 << a.Arg; break;
                case SoftKind.OneShotLayer: oneShotLayer = a.Arg; oneShotAt = now; break;
                case SoftKind.OneShotMod: oneShotMods |= a.Mods; oneShotAt = now; break;
                case SoftKind.CapsWord: capsWord = !capsWord; break;
                case SoftKind.AutoShiftToggle: autoShift = !autoShift; break;
                case SoftKind.Leader: leading = new List<byte>(); leaderAt = now; break;
                case SoftKind.Repeat: if (last != null) up = PressKey(owner, last); break;
                case SoftKind.GraveEscape: up = PressKey(owner, SoftAction.KeyOf((HeldMods & 0xAA) != 0 ? (byte)0x35 : (byte)0x29, 0)); break;
                case SoftKind.Text: if (a.Arg < set.Texts.Count) sink.Text(set.Texts[a.Arg]); break;
                case SoftKind.Turbo: turbo[owner] = SoftAction.KeyOf(a.Usage, a.Mods); turboAt = now; Tap(turbo[owner]); up = delegate { turbo.Remove(owner); }; break;
                case SoftKind.Media: sink.Media(a.Arg); break;
                case SoftKind.Mouse: up = StartMouse(a.Arg); break;
            }
            release[owner] = up;
        }

        Action PressKey(byte owner, SoftAction a)
        {
            byte u = a.Usage; int mods = a.Mods;
            if (u != 0 && !Usages.IsModifier(u))
            {
                last = SoftAction.KeyOf(u, mods | HeldMods);
                if (oneShotMods != 0) { mods |= oneShotMods; oneShotMods = 0; }
                if (capsWord)
                {
                    if (Usages.IsLetter(u) || u == 0x2D) mods |= 2;
                    else if (!((u >= 0x1E && u <= 0x27) || u == 0x2A || u == 0x4C)) capsWord = false;
                }
                mods &= ~HeldMods;
                OutMods(mods, true); Out(u, true);
                // Shift is let go at once so that the next key does not inherit it.
                OutMods(mods, false);
                if (mods == 0) repeats[owner] = u;
                return delegate { Out(u, false); };
            }
            if (Usages.IsModifier(u)) mods |= 1 << (u - 0xE0);
            OutMods(mods, true);
            return delegate { OutMods(mods, false); };
        }

        void Tap(SoftAction a)
        {
            const byte Virtual = 1;
            Action keep; bool had = release.TryGetValue(Virtual, out keep);
            Start(Virtual, a);
            Action up = release[Virtual]; release.Remove(Virtual); repeats.Remove(Virtual);
            if (had) release[Virtual] = keep;
            if (up != null) up();
        }

        void EndLeader()
        {
            List<byte> typed = leading; leading = null;
            foreach (Leader l in leaders)
            {
                if (l.Keys.Count != typed.Count) continue;
                bool same = true; for (int i = 0; i < typed.Count; i++) same &= l.Keys[i] == typed[i];
                if (same) { Tap(l.Action); return; }
            }
        }

        Action StartMouse(int fn)
        {
            SoftAction.MouseFn f = (SoftAction.MouseFn)fn;
            if (f >= SoftAction.MouseFn.Button1 && f <= SoftAction.MouseFn.Button5)
            {
                int b = fn - (int)SoftAction.MouseFn.Button1 + 1; sink.MouseButton(b, true);
                return delegate { sink.MouseButton(b, false); };
            }
            if (moving.Count == 0) { moveStart = now; moveAt = now; }
            moving.Add(fn); Move();
            return delegate { moving.Remove(fn); };
        }

        void Move()
        {
            // Speeds up over the first 0.6 seconds.
            int step = 3 + (int)Math.Min(15, (now - moveStart) / 40), dx = 0, dy = 0, v = 0, h = 0;
            foreach (int m in moving)
                switch ((SoftAction.MouseFn)m)
                {
                    case SoftAction.MouseFn.Up: dy -= step; break;
                    case SoftAction.MouseFn.Down: dy += step; break;
                    case SoftAction.MouseFn.Left: dx -= step; break;
                    case SoftAction.MouseFn.Right: dx += step; break;
                    case SoftAction.MouseFn.WheelUp: v += 30; break;
                    case SoftAction.MouseFn.WheelDown: v -= 30; break;
                    case SoftAction.MouseFn.WheelLeft: h -= 30; break;
                    case SoftAction.MouseFn.WheelRight: h += 30; break;
                }
            if (dx != 0 || dy != 0) sink.MouseMove(dx, dy);
            if (v != 0 || h != 0) sink.Wheel(v, h);
        }
    }
}
