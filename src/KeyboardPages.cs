// SPDX-License-Identifier: MIT
// Pages for what is stored in the keyboard: lighting, keys, macros, profiles and the device itself.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Rk71
{
    sealed partial class MainWindow
    {
        // ---- lighting ----

        Color brush = Color.FromRgb(0, 0x95, 0xFF);

        UIElement LightingPage()
        {
            if (light == null) return NeedKeyboard("Lighting is");
            bool perKey = light.Active == Lighting.PerKeyIndex, off = light.Active < 0;
            Effect fx = light.Effects[Math.Max(0, light.Active)];
            KeyboardView view = new KeyboardView(); view.Paint = true;
            Action paint = delegate
            {
                foreach (PhysicalKey k in Layout.Keys)
                {
                    int c = light.PerKey[settings.LightsOf(k)[0]];
                    Color col = off ? Colors.Black : perKey ? Ui.Rgb(c) : fx.Rainbow ? Ui.FromHsv((k.X + k.Y * 0.8) * 19 % 360, 0.85, 1) : Color.FromRgb(fx.R, fx.G, fx.B);
                    view.Set(k, col, "", false);
                }
            };
            paint();
            view.Pressed = delegate(PhysicalKey k) { if (!perKey) return; foreach (int s in settings.LightsOf(k)) light.PerKey[s] = brush.R << 16 | brush.G << 8 | brush.B; paint(); };

            List<string> names = new List<string>(Lighting.Names); names.Add("Off");
            WrapPanel chips = Ui.Chips(names, off ? 20 : light.Active, delegate(int i) { light.Active = i == 20 ? -1 : i; Refresh(); });

            Grid two = new Grid(); two.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) }); two.ColumnDefinitions.Add(new ColumnDefinition());
            if (!off)
            {
                Color start = perKey ? brush : Color.FromRgb(fx.R, fx.G, fx.B);
                two.Children.Add(new ColorPicker(start, delegate(Color c) { if (perKey) { brush = c; return; } fx.R = c.R; fx.G = c.G; fx.B = c.B; paint(); }));
                StackPanel right = new StackPanel(); Grid.SetColumn(right, 1);
                right.Children.Add(Ui.Slider("Brightness", 0, 15, fx.Brightness, "", delegate(int v) { fx.Brightness = v; }));
                if (perKey)
                {
                    Action<Func<PhysicalKey, int>> fill = delegate(Func<PhysicalKey, int> f) { foreach (PhysicalKey k in Layout.Keys) { int c = f(k); if (c >= 0) foreach (int s in settings.LightsOf(k)) light.PerKey[s] = c; } paint(); };
                    right.Children.Add(Ui.Gap(Ui.Text("Click or drag over the keys to paint them with the chosen color.", "Body"), 4));
                    WrapPanel tools = Ui.Row(
                        Ui.Button("Fill all", "Tonal", delegate { int c = brush.R << 16 | brush.G << 8 | brush.B; fill(delegate(PhysicalKey k) { return c; }); }),
                        Ui.Button("Rainbow", "Tonal", delegate { fill(delegate(PhysicalKey k) { Color c = Ui.FromHsv((k.X + k.Y * 0.8) * 19 % 360, 1, 1); return c.R << 16 | c.G << 8 | c.B; }); }),
                        Ui.Button("WASD", "Tonal", delegate { int c = brush.R << 16 | brush.G << 8 | brush.B; fill(delegate(PhysicalKey k) { return k.Id == "W" || k.Id == "A" || k.Id == "S" || k.Id == "D" ? c : -1; }); }),
                        Ui.Button("All dark", "Tonal", delegate { fill(delegate(PhysicalKey k) { return 0; }); }));
                    foreach (UIElement b in tools.Children) ((FrameworkElement)b).Margin = new Thickness(0, 12, 8, 0);
                    right.Children.Add(tools);
                }
                else
                {
                    right.Children.Add(Ui.Slider("Speed", 0, 10, fx.Speed, "", delegate(int v) { fx.Speed = v; }));
                    right.Children.Add(Ui.Switch("Rainbow colors", fx.Rainbow, delegate(bool on) { fx.Rainbow = on; paint(); }));
                    right.Children.Add(Ui.Gap(Ui.Labeled("Direction (only some effects use it)", Ui.Chips(new[] { "1", "2", "3", "4" }, fx.Direction, delegate(int d) { fx.Direction = d; })), 10));
                }
                two.Children.Add(right);
            }
            return Ui.Column(
                Ui.Card(null, null, view),
                Ui.Card("Effect", "These run in the keyboard and stay after you close the app. The picture shows colors, not motion.", chips),
                off ? null : Ui.Card(Lighting.Names[light.Active], null, two),
                Ui.Row(Ui.Button("Apply to keyboard", "Filled", async delegate { if (await Write(Table.Light, light.ToBytes())) Snack("Lighting applied."); }),
                       Ui.Button("Undo changes", "Text", delegate { light = Lighting.FromBytes(saved[Table.Light]); Refresh(); })));
        }

        // ---- keys ----

        string keySelected; int keyKind = -1;
        static readonly string[] KeyKinds = { "Default", "Key or shortcut", "Media", "Mouse", "Macro", "Keys together", "Off" };

        static int KindOf(KeyAction a)
        {
            switch (a.A) { case 1: return 3; case 2: return 1; case 3: return 2; case 5: return 6; case 6: return 4; case 7: return 5; default: return 0; }
        }

        UIElement KeysPage()
        {
            if (baseLayer == null) return NeedKeyboard("Key remapping is");
            KeyboardView view = new KeyboardView(); PhysicalKey sel = keySelected == null ? null : Layout.Find(keySelected);
            int changed = 0;
            foreach (PhysicalKey k in Layout.Keys) { KeyAction a = KeyLayer.Get(baseLayer, settings.SlotOf(k)); if (!a.IsDefault) changed++; view.Set(k, null, a.IsDefault ? "" : a.Describe(macros), !a.IsDefault); }
            view.Select(sel); view.Pressed = delegate(PhysicalKey k) { keySelected = k.Id; keyKind = -1; Refresh(); };

            UIElement editor;
            if (sel == null) editor = Ui.Card("Choose a key", "Click a key above to change what it does. Changes are stored in the keyboard, so they work on any computer.");
            else if (sel.Usage == Layout.FnUsage) editor = Ui.Card("Fn", "Fn is handled inside the keyboard and can't be changed.");
            else editor = KeyEditor(sel);

            return Ui.Column(
                settings.SlotsLearned ? null : Ui.Card("Learn your keys first", "The app knows where related keyboards store each key, but this hasn't been confirmed for the RK71. Learning takes about a minute: you press each key once. It also corrects per-key colors.", Ui.Row(Ui.Button("Learn keys", "Tonal", LearnKeys))),
                Ui.Card(null, null, view), editor,
                Ui.Row(Ui.Button("Apply to keyboard", "Filled", async delegate { if (await Write(Table.Base, baseLayer)) Snack("Keys applied."); }),
                       Ui.Button("Undo changes", "Text", delegate { baseLayer = (byte[])saved[Table.Base].Clone(); keyKind = -1; Refresh(); }),
                       Ui.Button("Reset all keys", "Text", delegate { baseLayer = KeyLayer.Empty(); keyKind = -1; Refresh(); Snack("All keys are back to default. Apply to store this in the keyboard."); }),
                       Ui.Text(changed == 0 ? "" : changed == 1 ? "1 key changed" : changed + " keys changed", "Body")));
        }

        UIElement KeyEditor(PhysicalKey k)
        {
            int slot = settings.SlotOf(k); KeyAction a = KeyLayer.Get(baseLayer, slot); int kind = keyKind >= 0 ? keyKind : KindOf(a);
            Action<KeyAction> set = delegate(KeyAction n) { KeyLayer.Set(baseLayer, slot, n); keyKind = kind; Refresh(); };
            WrapPanel kinds = Ui.Chips(KeyKinds, kind, delegate(int i) { keyKind = i; if (i == 0) { KeyLayer.Set(baseLayer, slot, KeyAction.Default); } if (i == 6) KeyLayer.Set(baseLayer, slot, KeyAction.Disabled); Refresh(); });
            UIElement detail = null; bool mine = KindOf(a) == kind;
            if (kind == 1)
            {
                int mods = mine ? a.B : 0; byte usage = mine ? a.C : (byte)0;
                WrapPanel m = new WrapPanel(); string[] mn = { "Ctrl", "Shift", "Alt", "Win" };
                for (int i = 0; i < 4; i++) { int bit = 1 << i; ToggleButton t = new ToggleButton(); t.Style = Ui.Style("ModChip"); t.Content = mn[i]; t.IsChecked = (mods & bit) != 0; t.Click += delegate { set(new KeyAction(2, (byte)(mods ^ bit), usage, 0)); }; m.Children.Add(t); }
                detail = Ui.Row(Ui.Labeled("With", m), Ui.Labeled("Key", UsageCombo(usage, true, delegate(byte u) { set(KeyAction.Key(mods, u)); })), Ui.Labeled("Or", PressAKey(delegate(byte u) { set(KeyAction.Key(mods, u)); })));
            }
            else if (kind == 2)
            {
                List<string> n = new List<string>(); int at = -1; for (int i = 0; i < Usages.Media.Length; i++) { n.Add(Usages.Media[i].Value); if (mine && Usages.Media[i].Key == (a.B | a.C << 8)) at = i; }
                detail = Ui.Labeled("Media or launcher key", Ui.Combo(n, at, delegate(int i) { set(KeyAction.Media(Usages.Media[i].Key)); })); ((FrameworkElement)detail).HorizontalAlignment = HorizontalAlignment.Left;
            }
            else if (kind == 3)
            {
                KeyAction[] o = { KeyAction.Mouse(1), KeyAction.Mouse(2), KeyAction.Mouse(4), KeyAction.Mouse(8), KeyAction.Mouse(16), KeyAction.Wheel(true), KeyAction.Wheel(false) };
                List<string> n = new List<string>(); foreach (KeyAction x in o) n.Add(x.Describe(null));
                detail = Ui.Chips(n, Array.IndexOf(o, a), delegate(int i) { set(o[i]); });
            }
            else if (kind == 4)
            {
                List<string> n = new List<string>(); List<int> ids = new List<int>();
                if (macros != null) for (int i = 0; i < macros.Count; i++) if (macros[i].Steps.Count > 0) { n.Add(macros[i].Name); ids.Add(i); }
                if (n.Count == 0) detail = Ui.Text("There are no macros yet. Create one on the Macros page and apply it to the keyboard first.", "Body");
                else
                {
                    int id = mine ? a.B : -1, mode = mine ? a.C : 0, count = mine ? Math.Max(1, (int)a.D) : 1;
                    StackPanel p = Ui.Column(Ui.Row(Ui.Labeled("Macro", Ui.Combo(n, ids.IndexOf(id), delegate(int i) { set(KeyAction.Macro(ids[i], mode, mode == 1 ? count : 0)); }))));
                    if (id >= 0)
                    {
                        p.Children.Add(Ui.Chips(new[] { "Once", "Several times", "Until pressed again", "While held" }, mode, delegate(int i) { set(KeyAction.Macro(id, i, i == 1 ? Math.Max(2, count) : 0)); }));
                        if (mode == 1) p.Children.Add(Ui.Slider("Times", 1, 50, count, "", delegate(int v) { KeyLayer.Set(baseLayer, slot, KeyAction.Macro(id, 1, v)); }));
                    }
                    detail = p;
                }
            }
            else if (kind == 5)
            {
                byte[] t = mine ? new[] { a.B, a.C, a.D } : new byte[3]; WrapPanel p = new WrapPanel();
                for (int i = 0; i < 3; i++) { int n = i; p.Children.Add(Ui.Labeled("Key " + (i + 1), UsageCombo(t[i], false, delegate(byte u) { t[n] = u; set(KeyAction.Together(t[0], t[1], t[2])); }))); }
                detail = p;
            }
            return Ui.Card(k.Id, a.IsDefault ? "Does what is printed on it." : "Now: " + a.Describe(macros), kinds, detail == null ? null : Ui.Gap((FrameworkElement)detail, 8));
        }

        static ComboBox UsageCombo(byte usage, bool modifiers, Action<byte> chosen)
        {
            List<string> n = new List<string>(); List<byte> u = new List<byte>(); n.Add("None"); u.Add(0);
            foreach (Usages.Entry e in Usages.All) if (modifiers || !Usages.IsModifier(e.Usage)) { n.Add(e.Name); u.Add(e.Usage); }
            return Ui.Combo(n, u.IndexOf(usage), delegate(int i) { chosen(u[i]); });
        }

        /// <summary>A button that waits for the next key press, so the key does nothing else.</summary>
        Button PressAKey(Action<byte> got)
        {
            Button b = null;
            b = Ui.Button("Press a key", "Outlined", delegate
            {
                b.Content = "Press it now\u2026"; recording = true; bool done = false;
                hook.Capture(delegate(byte u, bool down) { if (!down || done) return; done = true; Dispatcher.BeginInvoke(new Action(delegate { if (!recording) return; StopRecording(); got(u); })); });
            });
            return b;
        }

        bool recording;
        void StopRecording() { if (!recording) return; recording = false; hook.Capture(null); }

        // ---- learning key positions ----

        bool learning;
        const int CodeKeys = 46;

        /// <summary>
        /// Gives every table position its own key, asks for each key in turn, and sees which position answers.
        /// The original layer is saved to disk first and written back at the end, also after a cancel.
        /// </summary>
        async void LearnKeys()
        {
            if (kb == null || baseLayer == null) { Snack("Connect the keyboard with its USB cable first."); return; }
            if (demo) { Snack("Learning needs a real keyboard."); return; }
            if (await Dialog("Learn your keys", "The app will ask for each key in turn. Press only keys on the RK71; until you finish, no keyboard types anything. Use the mouse to skip a key or to cancel.\n\nYour current key layout is put back at the end.", "Cancel", "Start") != 1) return;
            byte[] original = (byte[])saved[Table.Base].Clone(), codes = KeyLayer.Empty(); PhysicalKey fn = Layout.Find("Fn");
            for (int s = 0; s < KeyLayer.Slots; s++) if (s != fn.DefaultSlot) KeyLayer.Set(codes, s, KeyAction.Key(s / CodeKeys, (byte)(4 + s % CodeKeys)));

            store.SetPendingRestore(original); learning = true;
            Dictionary<string, int> found = new Dictionary<string, int>(); bool complete = false;
            try
            {
                if (!await Write(Table.Base, codes)) { if (settings.WriteAccepted) await RestoreKeys(original); else store.SetPendingRestore(null); return; }
                complete = await AskForKeys(found);
            }
            finally { hook.Capture(null); learning = false; }
            bool restored = await RestoreKeys(original);
            if (complete && found.Count > 0)
            {
                settings.Slots = found; settings.SlotsLearned = true; settings.Repair(); SaveSettings();
                if (restored) Snack(found.Count + " keys learned. Your layout is back.");
            }
            else if (restored) Snack("Cancelled. Your layout is back.");
            Refresh();
        }

        async Task<bool> RestoreKeys(byte[] original)
        {
            for (int i = 0; i < 2; i++) if (await Write(Table.Base, original)) { store.SetPendingRestore(null); return true; }
            await Dialog("Your keys were not restored", "The keyboard still has the temporary layout. Unplug it, plug it in again, and choose Restore when the app asks.", "OK");
            if (kb != null) { kb.Dispose(); kb = null; }
            return false;
        }

        async Task<bool> AskForKeys(Dictionary<string, int> found)
        {
            KeyboardView view = new KeyboardView(); TextBlock ask = Ui.Text("", "Title"), note = Ui.Text(" ", "Body"); int at = 0; bool ctrl = false, shift = false;
            Action next = null; Task<int> dialog = null;
            List<PhysicalKey> keys = Layout.Keys.FindAll(delegate(PhysicalKey k) { return k.Usage != Layout.FnUsage; });
            TaskCompletionSource<bool> all = new TaskCompletionSource<bool>();
            next = delegate { if (at >= keys.Count) { all.TrySetResult(true); return; } ask.Text = "Press " + keys[at].Id + "   (" + (at + 1) + " of " + keys.Count + ")"; view.Select(keys[at]); };
            hook.Capture(delegate(byte u, bool down)
            {
                if (u == 0xE0) { ctrl = down; return; } if (u == 0xE1) { shift = down; return; }
                if (!down || u < 4 || u >= 4 + CodeKeys) return;
                int slot = u - 4 + CodeKeys * ((ctrl ? 1 : 0) + (shift ? 2 : 0));
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (at >= keys.Count) return;
                    if (found.ContainsValue(slot)) { note.Text = "That key was already learned. Press " + keys[at].Id + "."; return; }
                    found[keys[at].Id] = slot; note.Text = " "; view.Set(keys[at], null, "", true); at++; next();
                }));
            });
            next();
            StackPanel body = Ui.Column(ask, note, view, Ui.Row(Ui.Button("Skip this key", "Text", delegate { at++; next(); }))); 
            dialog = Dialog("Learning keys", body, "Cancel");
            Task first = await Task.WhenAny(dialog, all.Task);
            if (first == dialog) return false;
            overlay.Children.Clear(); overlay.Visibility = Visibility.Collapsed; return true;
        }

        // ---- macros ----

        int macroSelected = -1; string typeText = "";

        UIElement MacrosPage()
        {
            if (macros == null) return NeedKeyboard("Macros are");
            StackPanel list = new StackPanel(); int free = -1;
            for (int i = 0; i < macros.Count; i++)
            {
                int n = i; if (macros[i].Steps.Count == 0 && i != macroSelected) { if (free < 0) free = i; continue; }
                RadioButton r = new RadioButton(); r.Style = Ui.Style("Chip"); r.Content = string.IsNullOrEmpty(macros[i].Name) ? "Macro " + (i + 1) : macros[i].Name; r.IsChecked = i == macroSelected; r.Checked += delegate { macroSelected = n; Refresh(); }; list.Children.Add(r);
            }
            if (list.Children.Count == 0) list.Children.Add(Ui.Text("No macros yet.", "Body"));
            int used = MacroTable.Used(macros), percent = (int)Math.Ceiling((used - 400) * 100.0 / (MacroTable.Capacity - 400));
            list.Children.Add(Ui.Gap(Ui.Button("New macro", "Tonal", delegate { if (free < 0) return; macroSelected = free; macros[free].Name = "Macro " + (free + 1); Refresh(); }), 6));
            list.Children.Add(Ui.Gap(Ui.Text(percent + "% of the keyboard's macro memory used", "Body"), 12));

            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(240) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            Border left = Ui.Card("Macros", null, list); left.Margin = new Thickness(0, 0, 16, 16); left.VerticalAlignment = VerticalAlignment.Top; g.Children.Add(left);
            UIElement right = macroSelected < 0 ? Ui.Card("Choose or create a macro", "Macros are stored in the keyboard and play without the app. After applying one, assign it to a key on the Keys page.") : MacroEditor(macros[macroSelected]);
            Grid.SetColumn(right, 1); g.Children.Add(right);
            return Ui.Column(g, Ui.Row(Ui.Button("Apply to keyboard", "Filled", ApplyMacros), Ui.Button("Undo changes", "Text", delegate { LoadEdits(); macroSelected = -1; Refresh(); })));
        }

        async void ApplyMacros()
        {
            byte[] d; try { d = MacroTable.ToBytes(macros); } catch (KeyboardException e) { Snack(e.Message); return; }
            settings.MacroNames = new List<string>(); foreach (Macro m in macros) settings.MacroNames.Add(m.Name); SaveSettings();
            if (await Write(Table.Macros, d)) Snack("Macros applied. Assign them on the Keys page.");
        }

        UIElement MacroEditor(Macro m)
        {
            Button rec = null; Stopwatch clock = new Stopwatch();
            rec = Ui.Button("Record", "Tonal", delegate
            {
                if (recording) { StopRecording(); Refresh(); return; }
                recording = true; rec.Content = "Stop recording"; clock.Restart(); HashSet<byte> held = new HashSet<byte>(); long last = -1;
                hook.Capture(delegate(byte u, bool down)
                {
                    if (down ? !held.Add(u) : !held.Remove(u)) return;
                    long t = clock.ElapsedMilliseconds, wait = last < 0 ? 0 : t - last; last = t;
                    Dispatcher.BeginInvoke(new Action(delegate { if (m.Steps.Count > 0 && wait > 0) m.Steps[m.Steps.Count - 1].Delay = (int)Math.Max(10, Math.Min(65535, wait)); m.Steps.Add(new MacroStep(down, u, 10)); rec.Content = "Stop recording (" + m.Steps.Count + " steps)"; }));
                });
            });
            StackPanel steps = new StackPanel(); int show = Math.Min(m.Steps.Count, 150);
            for (int i = 0; i < show; i++)
            {
                int n = i; MacroStep s = m.Steps[i];
                TextBlock name = Ui.Text((s.Down ? "\u2193  Press " : "\u2191  Release ") + (s.IsMouse ? (s.Code == 1 ? "left button" : s.Code == 2 ? "right button" : "middle button") : Usages.Name(s.Code)), null); name.Width = 230;
                steps.Children.Add(Ui.Gap(Ui.Row(name, Ui.Text("then wait  ", "Body"), Ui.Field("Milliseconds to wait after this step", s.Delay.ToString(), 76, delegate(string v) { int ms; if (int.TryParse(v, out ms)) s.Delay = Math.Max(10, Math.Min(65535, ms)); Refresh(); }), Ui.Text("ms", "Body"), Ui.Button("Remove", "Text", delegate { m.Steps.RemoveAt(n); Refresh(); })), 2));
            }
            if (m.Steps.Count > show) steps.Children.Add(Ui.Text((m.Steps.Count - show) + " more steps are not shown.", "Body"));
            if (m.Steps.Count == 0) steps.Children.Add(Ui.Text("No steps yet. Record keys or type a text.", "Body"));
            Action<byte> click = delegate(byte b) { foreach (bool d in new[] { true, false }) { MacroStep s = new MacroStep(d, b, 30); s.IsMouse = true; m.Steps.Add(s); } Refresh(); };
            TextBox text = Ui.Field("Text to type (US layout)", typeText, 270, delegate(string v) { typeText = v; });
            return Ui.Card(null, null,
                Ui.Labeled("Name", Ui.Field("Macro name", m.Name, 270, delegate(string v) { m.Name = v; Refresh(); })),
                Ui.Row(rec, Ui.Button("Add left click", "Text", delegate { click(1); }), Ui.Button("Add right click", "Text", delegate { click(2); }), Ui.Button("Clear steps", "Text", delegate { m.Steps.Clear(); Refresh(); })),
                Ui.Gap(Ui.Labeled("Text to type (US layout)", Ui.Row(text, Ui.Button("Add text", "Tonal", delegate { m.Steps.AddRange(Macro.Type(text.Text, 10)); typeText = ""; Refresh(); }))), 14), Ui.Gap(steps, 8));
        }

        // ---- profiles ----

        UIElement ProfilesPage()
        {
            StackPanel mine = new StackPanel(), backups = new StackPanel();
            foreach (string f in Store.List(store.Profiles)) mine.Children.Add(FileRow(f, true));
            if (mine.Children.Count == 0) mine.Children.Add(Ui.Text("No profiles yet.", "Body"));
            List<string> b = Store.List(store.Backups); for (int i = 0; i < b.Count && i < 12; i++) backups.Children.Add(FileRow(b[i], false));
            if (b.Count > 12) backups.Children.Add(FileRow(b[b.Count - 1], false));
            if (b.Count == 0) backups.Children.Add(Ui.Text("No backups yet.", "Body"));
            TextBox name = Ui.Field("Profile name", "", 270, delegate { });
            return Ui.Column(
                Ui.Card("Save a profile", "A profile holds the lighting, keys, macros and options now in the keyboard, plus your PC functions.", Ui.Row(name, Ui.Button("Save", "Filled", async delegate
                {
                    if (kb == null) { Snack("Connect the keyboard first."); return; }
                    if (name.Text.Trim().Length == 0) { Snack("Type a name for the profile."); return; }
                    if (store.ProfileExists(name.Text) && await Dialog("Replace the profile?", "There is already a profile with this name.", "Cancel", "Replace") != 1) return;
                    store.SaveProfile(Take(name.Text.Trim(), true)); Refresh(); Snack("Profile saved.");
                }), Ui.Button("Import a file", "Outlined", Import))),
                Ui.Card("Profiles", null, mine), Ui.Card("Backups", "The app makes one before every change to the keyboard. The oldest, from before the first change, is always kept.", backups));
        }

        UIElement FileRow(string file, bool profile)
        {
            Snapshot s; try { s = Store.Load(file); } catch (KeyboardException) { return Ui.Text(System.IO.Path.GetFileName(file) + " can't be read.", "Body"); }
            TextBlock t = Ui.Text(s.Name + (profile ? "" : "  \u00B7  " + s.Created), null); t.Width = 430;
            return Ui.Gap(Ui.Row(t, Ui.Button(profile ? "Apply" : "Restore", "Tonal", delegate { ApplySnapshot(s, profile); }),
                Ui.Button("Export", "Text", delegate { Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog(); d.Filter = "RK71 profile|*.json"; d.FileName = System.IO.Path.GetFileName(file); if (d.ShowDialog(this) == true) { try { store.Export(d.FileName, s); Snack("Exported."); } catch (IOException e) { Snack(e.Message); } catch (UnauthorizedAccessException e) { Snack(e.Message); } } }),
                profile ? Ui.Button("Delete", "Text", async delegate { if (await Dialog("Delete this profile?", "\"" + s.Name + "\" will be deleted. This can't be undone.", "Cancel", "Delete") == 1) { File.Delete(file); Refresh(); } }) : null), 6);
        }

        void Import()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog(); d.Filter = "RK71 profile|*.json"; if (d.ShowDialog(this) != true) return;
            try { Snapshot s = Store.Load(d.FileName); foreach (Table t in Table.Config) s.Get(t); if (string.IsNullOrEmpty(s.Name)) s.Name = System.IO.Path.GetFileNameWithoutExtension(d.FileName); string name = s.Name; for (int i = 2; store.ProfileExists(s.Name); i++) s.Name = name + " " + i; store.SaveProfile(s); Refresh(); Snack("Imported \"" + s.Name + "\". Nothing was changed in the keyboard yet."); }
            catch (KeyboardException e) { Snack(e.Message); } catch (IOException e) { Snack(e.Message); }
        }

        async void ApplySnapshot(Snapshot s, bool withSoft)
        {
            if (kb == null) { Snack("Connect the keyboard with its USB cable first."); return; }
            List<KeyValuePair<Table, byte[]>> work = new List<KeyValuePair<Table, byte[]>>(); List<string> names = new List<string>();
            try { foreach (Table t in new[] { Table.Macros, Table.Base, Table.Options, Table.Light }) { byte[] d = s.Get(t), old; if (d != null && kb.CanWrite(t) && !(!uncertain.Contains(t) && saved.TryGetValue(t, out old) && Same(old, d))) { work.Add(new KeyValuePair<Table, byte[]>(t, d)); names.Add(t.Title.ToLowerInvariant()); } } }
            catch (KeyboardException e) { Snack(e.Message); return; }
            bool soft = withSoft && s.Soft != null;
            if (soft) names.Add("PC functions");
            if (names.Count == 0) { Snack("The keyboard already has these settings."); return; }
            if (await Dialog("Apply \"" + s.Name + "\"?", "This replaces: " + string.Join(", ", names.ToArray()) + ".", "Cancel", "Apply") != 1) return;
            foreach (KeyValuePair<Table, byte[]> p in work) if (!await Write(p.Key, p.Value)) { LoadEdits(); Refresh(); return; }
            if (s.MacroNames != null) settings.MacroNames = new List<string>(s.MacroNames);
            if (soft) { bool on = settings.Soft.Enabled; settings.Soft = s.Soft; settings.Soft.Enabled = on; }
            SoftChanged(); LoadEdits(); Refresh(); Snack("Applied.");
        }

        // ---- device ----

        UIElement DevicePage()
        {
            byte[] o; UIElement options = null;
            if (kb != null && saved.TryGetValue(Table.Options, out o))
            {
                int sleep = OptionsTable.GetSleep(o), response = OptionsTable.GetResponse(o);
                options = Ui.Card("Sleep and response", "Experimental: these positions come from related keyboards and haven't been confirmed on an RK71. Sleep only matters on battery.",
                    Ui.Labeled("Sleep after", Ui.Chips(OptionsTable.SleepNames, sleep, delegate(int i) { sleep = i; })),
                    Ui.Slider("Key response level (0 is the factory setting)", 0, 4, response, "", delegate(int v) { response = v; }),
                    Ui.Row(Ui.Button("Apply to keyboard", "Tonal", async delegate { if (await Write(Table.Options, OptionsTable.With(o, sleep, response))) { Snack("Options applied."); Refresh(); } })));
            }
            string about = kb == null ? "Not connected." : string.Format("{0}, firmware {1:X}.{2:X2}\n", kb.Transport.Name, kb.Transport.Revision >> 8, kb.Transport.Revision & 0xFF);
            if (kb != null) foreach (Table t in Table.Config) about += "\n" + t.Title + ": " + (saved.ContainsKey(t) ? "read and verified, " + t.Size + " bytes" : "not available");
            TextBlock lines = Ui.Text(log.Count == 0 ? "Nothing yet." : string.Join("\n", log.ToArray()), "Body"); lines.FontFamily = new FontFamily("Consolas"); lines.FontSize = 12;
            return Ui.Column(
                Ui.Card("Keyboard", about, Ui.Row(
                    Ui.Button("Read again", "Tonal", delegate { if (busy) return; if (kb != null) { kb.Dispose(); kb = null; } saved.Clear(); light = null; baseLayer = null; macros = null; Refresh(); poll.Start(); Poll(); }),
                    Ui.Button(settings.SlotsLearned ? "Learn keys again" : "Learn keys", "Outlined", LearnKeys))),
                options,
                Ui.Card("App", null,
                    Ui.Switch("Dark theme", settings.Dark, delegate(bool on) { settings.Dark = on; Ui.SetColors(Application.Current.Resources, on); DarkTitle(); SaveSettings(); Refresh(); }),
                    Ui.Switch("Keep PC functions running when the window is closed", settings.CloseToTray, delegate(bool on) { settings.CloseToTray = on; SaveSettings(); }),
                    demo ? null : Ui.Switch("Start with Windows, in the notification area", File.Exists(StartupLink), SetStartup)),
                Ui.Card("Log", "Commands and errors only. Typed keys are never recorded.", lines));
        }

        static string StartupLink { get { return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "RK71 Studio.lnk"); } }

        void SetStartup(bool on)
        {
            try
            {
                if (!on) { File.Delete(StartupLink); return; }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); dynamic link = shell.CreateShortcut(StartupLink);
                link.TargetPath = System.Reflection.Assembly.GetExecutingAssembly().Location; link.Arguments = "--tray"; link.Save();
            }
            catch (Exception e) { Snack("Windows did not allow it: " + e.Message); }
        }
    }
}
