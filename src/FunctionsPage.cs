// SPDX-License-Identifier: MIT
// The page for QMK-style functions that run on the PC.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace Rk71
{
    sealed partial class MainWindow
    {
        int softTab, softLayer; string softKey;
        static readonly string[] SoftTabs = { "Layers", "Combos", "Tap dance", "Key overrides", "Leader", "Texts", "Timing", "Locks" };

        UIElement FunctionsPage()
        {
            SoftSettings s = settings.Soft; UIElement body;
            switch (softTab)
            {
                case 0: body = LayersTab(s); break;
                case 1: body = CombosTab(s); break;
                case 2: body = DanceTab(s); break;
                case 3: body = OverridesTab(s); break;
                case 4: body = LeaderTab(s); break;
                case 5: body = TextsTab(s); break;
                case 6: body = TimingTab(s); break;
                default: body = LocksTab(s); break;
            }
            return Ui.Column(
                Ui.Card("QMK-style functions", "The RK71's own firmware has no layers, tap-hold or combos, so these run on this PC while the app is open. They act on every keyboard attached to it, over USB, Bluetooth or 2.4 GHz. They don't work in windows running as administrator, and some games' anti-cheat may object to them.\n\nIf typing ever goes wrong, press both Shift keys and Esc to turn them off.",
                    Ui.Switch("Use PC functions", s.Enabled, delegate(bool on) { s.Enabled = on; SoftChanged(); if (hook.Error != null) Snack(hook.Error); })),
                Ui.Chips(SoftTabs, softTab, delegate(int i) { softTab = i; Refresh(); }), Ui.Gap((FrameworkElement)body, 8));
        }

        // ---- layers ----

        static readonly string[][] Templates =
        {
            new[] { "MO(1)", "Layer 1 while held" }, new[] { "TG(1)", "Layer 1 on or off" }, new[] { "TO(0)", "Go to layer 0" }, new[] { "OSL(1)", "Layer 1 for one key" },
            new[] { "LT(1,*)", "Tap: key. Hold: layer 1" }, new[] { "MT(MOD_LCTL,*)", "Tap: key. Hold: Ctrl" }, new[] { "MT(MOD_LSFT,*)", "Tap: key. Hold: Shift" }, new[] { "OSM(MOD_LSFT)", "Shift for one key" },
            new[] { "CW_TOGG", "Caps word" }, new[] { "QK_REP", "Repeat last key" }, new[] { "QK_LEAD", "Leader key" }, new[] { "QK_GESC", "Esc, or ` with Shift" }, new[] { "AS_TOGG", "Auto shift on or off" },
            new[] { "TD(0)", "Tap dance 0" }, new[] { "TEXT(0)", "Type text 0" }, new[] { "TURBO(*)", "Rapid fire" }, new[] { "LCTL(KC_C)", "Shortcut" },
            new[] { "MS_BTN1", "Left click" }, new[] { "MS_UP", "Pointer up" }, new[] { "MS_WHLD", "Scroll down" }, new[] { "KC_VOLU", "Volume up" }, new[] { "KC_TRNS", "Use the layer below" }, new[] { "KC_NO", "Do nothing" }
        };

        UIElement LayersTab(SoftSettings s)
        {
            Dictionary<string, string> map = s.Layers[softLayer]; KeyboardView view = new KeyboardView(); PhysicalKey sel = softKey == null ? null : Layout.Find(softKey);
            foreach (PhysicalKey k in Layout.Keys) { string a = null, code = SoftAction.KeyName(k.Usage); if (code != null) map.TryGetValue(code, out a); view.Set(k, null, a == null ? "" : Short(a), a != null); }
            view.Select(sel); view.Pressed = delegate(PhysicalKey k) { softKey = k.Id; Refresh(); };
            List<string> names = new List<string>(); for (int i = 0; i < SoftAction.Layers; i++) names.Add(i == 0 ? "Layer 0 (base)" : "Layer " + i + (s.Layers[i].Count > 0 ? " \u2022" : ""));

            UIElement editor;
            if (sel == null) editor = Ui.Card("Choose a key", "Click a key, then type or pick its action. The notation is QMK's.");
            else if (sel.Usage == Layout.FnUsage) editor = Ui.Card("Fn", "Fn never reaches the PC, so it can't be used here. Caps Lock makes a good layer key.");
            else
            {
                string code = SoftAction.KeyName(sel.Usage), now; map.TryGetValue(code, out now);
                Action<string> set = delegate(string v)
                {
                    if (v.Trim().Length == 0) { map.Remove(code); SoftChanged(); Refresh(); return; }
                    string e; SoftAction a = SoftAction.Parse(v, out e); if (a == null) { Snack(e); return; }
                    map[code] = a.ToString(); SoftChanged(); Refresh();
                };
                WrapPanel picks = new WrapPanel();
                foreach (string[] t in Templates)
                {
                    string value = t[0].Replace("*", code); Button b = Ui.Button(t[1], "Outlined", delegate { set(value); }); b.Height = 34; b.Padding = new Thickness(14, 0, 14, 0); b.FontWeight = FontWeights.Normal; b.FontSize = 13; b.Margin = new Thickness(0, 0, 8, 8); b.ToolTip = value; picks.Children.Add(b);
                }
                editor = Ui.Card(sel.Id + " on layer " + softLayer, now == null ? (softLayer == 0 ? "Not changed." : "Not set, so the layer below decides.") : null,
                    Ui.Row(Ui.Field("Action, for example LT(1,KC_SPC)", now ?? "", 320, set), Ui.Button("Clear", "Text", delegate { set(""); })), Ui.Gap(picks, 14));
            }
            return Ui.Column(Ui.Chips(names, softLayer, delegate(int i) { softLayer = i; Refresh(); }), Ui.Gap(Ui.Card(null, null, view), 4), editor);
        }

        static string Short(string a) { return a.Replace("KC_", "").Replace("MOD_", ""); }

        // ---- lists ----

        TextBox ActionField(string name, string value, double width, Action<string> set)
        {
            return Ui.Field(name, value, width, delegate(string v)
            {
                string e = null; SoftAction a = v.Trim().Length == 0 ? null : SoftAction.Parse(v, out e);
                if (e != null) { Snack(e); return; }
                set(a == null ? "" : a.ToString()); SoftChanged(); Refresh();
            });
        }

        TextBox KeysField(string name, List<string> keys, Action<List<string>> set)
        {
            return Ui.Field(name, string.Join(" ", keys.ToArray()).Replace("KC_", ""), 170, delegate(string v)
            {
                List<string> r = new List<string>();
                foreach (string w in v.Split(new[] { ' ', ',', '+' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string e; SoftAction a = SoftAction.Parse(w.StartsWith("KC_", StringComparison.OrdinalIgnoreCase) ? w : "KC_" + w, out e);
                    if (a == null || a.Kind != SoftKind.Key) { Snack("\"" + w + "\" is not a key. Use names such as J, SPC or ESC."); return; }
                    r.Add(a.ToString());
                }
                set(r); SoftChanged(); Refresh();
            });
        }

        UIElement ListCard<T>(string title, string help, List<T> items, Func<T, int, UIElement[]> row, Func<T> create, string add)
        {
            StackPanel p = new StackPanel();
            for (int i = 0; i < items.Count; i++)
            {
                T item = items[i]; WrapPanel r = new WrapPanel(); foreach (UIElement e in row(item, i)) r.Children.Add(e);
                Button x = Ui.Button("Remove", "Text", delegate { items.Remove(item); SoftChanged(); Refresh(); }); x.VerticalAlignment = VerticalAlignment.Bottom; x.Margin = new Thickness(0, 0, 0, 10); r.Children.Add(x); p.Children.Add(r);
            }
            if (items.Count > 0) p.Children.Add(new Border { Height = 4 });
            Button b = Ui.Button(add, "Tonal", delegate { items.Add(create()); SoftChanged(); Refresh(); }); b.HorizontalAlignment = HorizontalAlignment.Left; p.Children.Add(b);
            return Ui.Card(title, help, p);
        }

        UIElement CombosTab(SoftSettings s)
        {
            return ListCard("Combos", "Press two or more keys at the same time to do something else, for example J K for Esc.", s.Combos,
                delegate(ComboSetting c, int i) { return new UIElement[] { Ui.Labeled("Keys", KeysField("Keys, for example J K", c.Keys, delegate(List<string> k) { c.Keys = k; })), Ui.Labeled("Action", ActionField("Action, for example KC_ESC", c.Action, 220, delegate(string v) { c.Action = v; })) }; },
                delegate { return new ComboSetting(); }, "Add combo");
        }

        UIElement DanceTab(SoftSettings s)
        {
            return ListCard("Tap dance", "One key with different actions for a tap, a hold and a double tap. Assign it on the Layers tab as TD(number).", s.Dances,
                delegate(DanceSetting d, int i) { return new UIElement[] { Ui.Labeled("TD(" + i + ") tap", ActionField("Action for a tap", d.Tap, 170, delegate(string v) { d.Tap = v; })), Ui.Labeled("Hold", ActionField("Action for a hold", d.Hold, 170, delegate(string v) { d.Hold = v; })), Ui.Labeled("Double tap", ActionField("Action for a double tap", d.DoubleTap, 170, delegate(string v) { d.DoubleTap = v; })) }; },
                delegate { return new DanceSetting(); }, "Add tap dance");
        }

        UIElement OverridesTab(SoftSettings s)
        {
            return ListCard("Key overrides", "Change what a key does only while a modifier is held, for example Shift+Backspace for Delete.", s.Overrides,
                delegate(OverrideSetting o, int i)
                {
                    string[] m = { "MOD_LCTL", "MOD_LSFT", "MOD_LALT", "MOD_LGUI" };
                    return new UIElement[] { Ui.Labeled("While held", Ui.Combo(new[] { "Ctrl", "Shift", "Alt", "Win" }, Array.IndexOf(m, o.Mods), delegate(int n) { o.Mods = m[n]; SoftChanged(); })), Ui.Labeled("Key", ActionField("Key, for example KC_BSPC", o.Key, 150, delegate(string v) { o.Key = v; })), Ui.Labeled("Action", ActionField("Action, for example KC_DEL", o.Action, 200, delegate(string v) { o.Action = v; })) };
                },
                delegate { return new OverrideSetting(); }, "Add override");
        }

        UIElement LeaderTab(SoftSettings s)
        {
            return ListCard("Leader sequences", "Assign QK_LEAD to a key. Tap it, then type a sequence such as G H.", s.Leaders,
                delegate(LeaderSetting l, int i) { return new UIElement[] { Ui.Labeled("Sequence", KeysField("Sequence, for example G H", l.Keys, delegate(List<string> k) { l.Keys = k; })), Ui.Labeled("Action", ActionField("Action, for example TEXT(0)", l.Action, 220, delegate(string v) { l.Action = v; })) }; },
                delegate { return new LeaderSetting(); }, "Add sequence");
        }

        UIElement TextsTab(SoftSettings s)
        {
            StackPanel p = new StackPanel();
            for (int i = 0; i < s.Texts.Count; i++)
            {
                int n = i; TextBox t = Ui.Field("Text " + i, s.Texts[i], 480, delegate(string v) { s.Texts[n] = v; SoftChanged(); }); t.AcceptsReturn = true; t.TextWrapping = TextWrapping.Wrap; t.MaxHeight = 140; t.Padding = new Thickness(10, 9, 10, 9);
                p.Children.Add(Ui.Labeled("TEXT(" + i + ")", t));
            }
            WrapPanel b = Ui.Row(Ui.Button("Add text", "Tonal", delegate { s.Texts.Add(""); SoftChanged(); Refresh(); }), s.Texts.Count == 0 ? null : Ui.Button("Remove the last one", "Text", delegate { s.Texts.RemoveAt(s.Texts.Count - 1); SoftChanged(); Refresh(); })); p.Children.Add(b);
            return Ui.Card("Texts", "Typed for you by TEXT(number), in any language. They are saved unencrypted on this PC, so don't put passwords here.", p);
        }

        UIElement TimingTab(SoftSettings s)
        {
            Func<string, int, int, int, Action<int>, UIElement> ms = delegate(string label, int lo, int hi, int v, Action<int> set) { return Ui.Slider(label, lo, hi, v, " ms", delegate(int n) { set(n); SoftChanged(); }); };
            return Ui.Card("Timing", null,
                ms("Tap or hold is decided after", 50, 500, s.TappingTerm, delegate(int v) { s.TappingTerm = v; }),
                Ui.Switch("Hold as soon as another key is pressed and released (permissive hold)", s.PermissiveHold, delegate(bool on) { s.PermissiveHold = on; SoftChanged(); }),
                Ui.Switch("Hold as soon as another key is pressed", s.HoldOnOtherKey, delegate(bool on) { s.HoldOnOtherKey = on; SoftChanged(); }),
                ms("Combo keys must be pressed within", 10, 200, s.ComboTerm, delegate(int v) { s.ComboTerm = v; }),
                ms("One-shot keys wait for", 500, 10000, s.OneShotTimeout, delegate(int v) { s.OneShotTimeout = v; }),
                ms("Leader sequences end after", 200, 3000, s.LeaderTimeout, delegate(int v) { s.LeaderTimeout = v; }),
                Ui.Switch("Auto shift: hold a letter, digit or symbol for its shifted version", s.AutoShift, delegate(bool on) { s.AutoShift = on; SoftChanged(); }),
                ms("Auto shift after", 80, 500, s.AutoShiftTimeout, delegate(int v) { s.AutoShiftTimeout = v; }),
                ms("Rapid fire every", 15, 500, s.TurboInterval, delegate(int v) { s.TurboInterval = v; }));
        }

        UIElement LocksTab(SoftSettings s)
        {
            return Ui.Card("Gaming locks", "Ignore keys that would take you out of a game.",
                Ui.Switch("Windows key", s.LockWin, delegate(bool on) { s.LockWin = on; SoftChanged(); }),
                Ui.Switch("Alt+Tab", s.LockAltTab, delegate(bool on) { s.LockAltTab = on; SoftChanged(); }),
                Ui.Switch("Alt+F4", s.LockAltF4, delegate(bool on) { s.LockAltF4 = on; SoftChanged(); }));
        }
    }
}
