// SPDX-License-Identifier: MIT
// The window: navigation, dialogs, the connection, and everything that reads from or writes to the keyboard.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Rk71
{
    sealed partial class MainWindow : Window
    {
        static readonly string[] Pages = { "Lighting", "Keys", "Functions", "Macros", "Profiles", "Device" };
        static readonly string[] Icons =
        {
            "M9 21c0 .55.45 1 1 1h4c.55 0 1-.45 1-1v-1H9v1zm3-19C8.14 2 5 5.14 5 9c0 2.38 1.19 4.47 3 5.74V17c0 .55.45 1 1 1h6c.55 0 1-.45 1-1v-2.26c1.81-1.27 3-3.36 3-5.74 0-3.86-3.14-7-7-7z",
            "M20 5H4c-1.1 0-1.99.9-1.99 2L2 17c0 1.1.9 2 2 2h16c1.1 0 2-.9 2-2V7c0-1.1-.9-2-2-2zm-9 3h2v2h-2V8zm0 3h2v2h-2v-2zM8 8h2v2H8V8zm0 3h2v2H8v-2zm-1 2H5v-2h2v2zm0-3H5V8h2v2zm9 7H8v-2h8v2zm0-4h-2v-2h2v2zm0-3h-2V8h2v2zm3 3h-2v-2h2v2zm0-3h-2V8h2v2z",
            "M11.99 18.54l-7.37-5.73L3 14.07l9 7 9-7-1.63-1.27-7.38 5.74zM12 16l7.36-5.73L21 9l-9-7-9 7 1.63 1.27L12 16z",
            "M12 2C6.48 2 2 6.48 2 12s4.48 10 10 10 10-4.48 10-10S17.52 2 12 2zm-2 14.5v-9l6 4.5-6 4.5z",
            "M17 3H7c-1.1 0-1.99.9-1.99 2L5 21l7-3 7 3V5c0-1.1-.9-2-2-2z",
            "M15 7v4h1v2h-3V5h2l-3-4-3 4h2v8H8v-2.07c.7-.37 1.2-1.08 1.2-1.93 0-1.21-.99-2.2-2.2-2.2S4.8 7.79 4.8 9c0 .85.5 1.56 1.2 1.93V13c0 1.11.89 2 2 2h3v3.05c-.71.37-1.2 1.1-1.2 1.95 0 1.22.99 2.2 2.2 2.2s2.2-.98 2.2-2.2c0-.85-.49-1.58-1.2-1.95V15h3c1.11 0 2-.89 2-2v-2h1V7h-4z"
        };

        readonly Store store = new Store();
        readonly AppSettings settings;
        readonly bool demo;
        readonly InputHook hook = new InputHook();
        readonly ContentControl content = new ContentControl();
        readonly ScrollViewer scroll = new ScrollViewer();
        readonly Grid overlay = new Grid(), root = new Grid();
        readonly TextBlock status = Ui.Text("", null), heading = Ui.Text("", "Headline"), snackText = Ui.Text("", null);
        readonly Ellipse statusDot = new Ellipse();
        readonly Border snack = new Border(), busyBar = new Border();
        readonly List<RadioButton> nav = new List<RadioButton>();
        readonly DispatcherTimer poll = new DispatcherTimer(), snackTimer = new DispatcherTimer();
        readonly List<string> log = new List<string>();
        System.Windows.Forms.NotifyIcon tray;
        bool quitting, leaving, busy, polling, trayHintShown;
        int page;

        Keyboard kb;
        /// <summary>The keyboard's tables as last read or written.</summary>
        readonly Dictionary<Table, byte[]> saved = new Dictionary<Table, byte[]>();
        /// <summary>Tables whose last write failed, so what the keyboard holds is unknown.</summary>
        readonly HashSet<Table> uncertain = new HashSet<Table>();
        Lighting light; byte[] baseLayer; List<Macro> macros;

        public MainWindow(bool demoMode)
        {
            demo = demoMode; settings = store.LoadSettings();
            Title = "RK71 Studio"; Width = 1180; Height = 820; MinWidth = 860; MinHeight = 560; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"); TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal); UseLayoutRounding = true;
            Ui.SetColors(Application.Current.Resources, settings.Dark); SetResourceReference(BackgroundProperty, "Surface"); SetResourceReference(ForegroundProperty, "OnSurface"); FontSize = 14;
            Icon = AppIcon();
            BuildFrame(); Content = root; Navigate(0);
            SourceInitialized += delegate { DarkTitle(); };
            Loaded += delegate { Poll(); };
            poll.Interval = TimeSpan.FromSeconds(2); poll.Tick += delegate { Poll(); }; poll.Start();
            snackTimer.Interval = TimeSpan.FromSeconds(5); snackTimer.Tick += delegate { snackTimer.Stop(); snack.Visibility = Visibility.Collapsed; };
            hook.PanicOff = delegate { Dispatcher.BeginInvoke(new Action(delegate { settings.Soft.Enabled = false; SaveSettings(); Snack("PC functions are off (both Shift keys and Esc)."); if (page == 2) Refresh(); })); };
            ApplySoft();
            Closing += OnClosing;
            Closed += delegate { poll.Stop(); hook.Dispose(); if (tray != null) tray.Dispose(); if (kb != null && !busy) kb.Dispose(); };
        }

        // ---- frame ----

        void BuildFrame()
        {
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) }); root.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel rail = new StackPanel(); rail.Margin = new Thickness(0, 24, 0, 0);
            for (int i = 0; i < Pages.Length; i++)
            {
                int n = i; RadioButton r = new RadioButton(); r.Style = Ui.Style("Nav"); r.Content = Pages[i]; r.Tag = Geometry.Parse(Icons[i]); r.GroupName = "nav"; AutomationProperties.SetName(r, Pages[i]);
                r.Checked += delegate { Navigate(n); }; nav.Add(r); rail.Children.Add(r);
            }
            root.Children.Add(rail);

            DockPanel main = new DockPanel(); Grid.SetColumn(main, 1); root.Children.Add(main);
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(12, 18, 28, 14); DockPanel.SetDock(bar, Dock.Top); main.Children.Add(bar);
            Border chip = new Border(); chip.CornerRadius = new CornerRadius(8); chip.Padding = new Thickness(12, 7, 14, 7); Ui.Res(chip, Border.BackgroundProperty, "Container"); DockPanel.SetDock(chip, Dock.Right);
            statusDot.Width = statusDot.Height = 9; statusDot.Margin = new Thickness(0, 0, 9, 0); status.FontSize = 13; chip.Child = Ui.Row(statusDot, status); bar.Children.Add(chip); bar.Children.Add(heading);
            busyBar.Height = 3; busyBar.Visibility = Visibility.Hidden; Ui.Res(busyBar, Border.BackgroundProperty, "Primary"); DockPanel.SetDock(busyBar, Dock.Top); main.Children.Add(busyBar);
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; content.Margin = new Thickness(12, 12, 28, 24); scroll.Content = content; scroll.Focusable = false; content.Focusable = false; main.Children.Add(scroll);

            snack.CornerRadius = new CornerRadius(4); snack.Padding = new Thickness(16, 13, 16, 13); snack.Margin = new Thickness(24); snack.MaxWidth = 640; snack.HorizontalAlignment = HorizontalAlignment.Center; snack.VerticalAlignment = VerticalAlignment.Bottom; snack.Visibility = Visibility.Collapsed;
            Ui.Res(snack, Border.BackgroundProperty, "Inverse"); Ui.Res(snackText, TextBlock.ForegroundProperty, "OnInverse"); snack.Child = snackText; Grid.SetColumn(snack, 1); root.Children.Add(snack);
            AutomationProperties.SetLiveSetting(snackText, AutomationLiveSetting.Polite);
            Grid.SetColumnSpan(overlay, 2); overlay.Visibility = Visibility.Collapsed; Ui.Res(overlay, Panel.BackgroundProperty, "Scrim"); root.Children.Add(overlay);
        }

        void Navigate(int n) { page = n; if (nav[n].IsChecked != true) { nav[n].IsChecked = true; return; } heading.Text = n == 2 ? "PC functions" : Pages[n]; Refresh(); scroll.ScrollToTop(); }

        void Refresh()
        {
            StopRecording();
            UIElement e;
            switch (page) { case 0: e = LightingPage(); break; case 1: e = KeysPage(); break; case 2: e = FunctionsPage(); break; case 3: e = MacrosPage(); break; case 4: e = ProfilesPage(); break; default: e = DevicePage(); break; }
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 1010 }); g.Children.Add(e); content.Content = g;
            bool on = kb != null; status.Text = on ? kb.Transport.Name + (kb.Transport.IsDemo ? "" : " connected") : "Not connected"; statusDot.Fill = on ? new SolidColorBrush(Color.FromRgb(0x4C, 0xC3, 0x7A)) : (Brush)FindResource("Outline");
        }

        void Snack(string s) { snackText.Text = s; snack.Visibility = Visibility.Visible; snackTimer.Stop(); snackTimer.Start(); }
        void Log(string s) { Dispatcher.BeginInvoke(new Action(delegate { log.Add(DateTime.Now.ToString("HH:mm:ss  ") + s); if (log.Count > 200) log.RemoveAt(0); })); }

        /// <summary>Shows a dialog and returns the index of the pressed button; Escape gives 0, which is always the harmless one.</summary>
        Task<int> Dialog(string title, UIElement body, params string[] buttons)
        {
            TaskCompletionSource<int> done = new TaskCompletionSource<int>();
            Border b = new Border(); b.CornerRadius = new CornerRadius(28); b.Padding = new Thickness(24); b.Width = 480; b.VerticalAlignment = VerticalAlignment.Center; Ui.Res(b, Border.BackgroundProperty, "High");
            StackPanel actions = new StackPanel(); actions.Orientation = Orientation.Horizontal; actions.HorizontalAlignment = HorizontalAlignment.Right; actions.Margin = new Thickness(0, 24, 0, 0);
            Action<int> close = delegate(int i) { overlay.Children.Clear(); overlay.Visibility = Visibility.Collapsed; done.TrySetResult(i); };
            for (int i = 0; i < buttons.Length; i++) { int n = i; Button x = Ui.Button(buttons[i], i == buttons.Length - 1 && i > 0 ? "Filled" : "Text", delegate { close(n); }); if (i == 0) x.IsCancel = true; actions.Children.Add(x); }
            TextBlock t = Ui.Text(title, "Headline"); t.FontSize = 23; t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 14);
            b.Child = Ui.Column(t, body, actions); overlay.Children.Clear(); overlay.Children.Add(b); overlay.Visibility = Visibility.Visible;
            KeyboardNavigation.SetTabNavigation(b, KeyboardNavigationMode.Cycle); ((Button)actions.Children[actions.Children.Count - 1]).Focus();
            return done.Task;
        }
        Task<int> Dialog(string title, string body, params string[] buttons) { return Dialog(title, Ui.Text(body, "Body"), buttons); }

        // ---- connection ----

        async void Poll()
        {
            if (busy || polling) return;
            polling = true;
            try
            {
                if (demo) { if (kb == null) await Connect(new DemoTransport()); return; }
                bool there = await Task.Run(new Func<bool>(HidTransport.IsPresent));
                if (busy) return;
                if (!there && kb != null) { kb.Dispose(); kb = null; saved.Clear(); light = null; baseLayer = null; macros = null; Refresh(); Snack("The keyboard was disconnected."); }
                else if (there && kb == null) { HidTransport t = HidTransport.Open(); if (t != null) await Connect(t); }
            }
            finally { polling = false; }
        }

        async Task Connect(ITransport t)
        {
            Keyboard k = new Keyboard(t); k.Log = Log;
            Dictionary<Table, byte[]> read = new Dictionary<Table, byte[]>();
            bool ok = await RunDevice(delegate
            {
                k.Read(Table.Info);
                foreach (Table x in Table.Config) { try { read[x] = k.Read(x); } catch (KeyboardException e) { Log(x.Title + " is not available: " + e.Message); } }
            });
            if (!ok) { k.Dispose(); poll.Stop(); Snack("The keyboard did not answer as expected. Replug it and use Device, Read again."); return; }
            kb = k; uncertain.Clear(); saved.Clear(); foreach (KeyValuePair<Table, byte[]> p in read) saved[p.Key] = p.Value;
            LoadEdits();
            if (!demo && Store.List(store.Backups).Count == 0) store.SaveBackup(Take("Before RK71 Studio changed anything", false));
            Refresh();
            byte[] pending = demo ? null : store.PendingRestore();
            if (pending != null && await Dialog("Restore your keys", "Learning the keys was interrupted, so the keyboard still has a temporary layout. Restore the layout from before?", "Not now", "Restore") == 1)
                if (await Write(Table.Base, pending)) store.SetPendingRestore(null);
        }

        void LoadEdits()
        {
            byte[] d;
            light = saved.TryGetValue(Table.Light, out d) ? Lighting.FromBytes(d) : null;
            baseLayer = saved.TryGetValue(Table.Base, out d) ? (byte[])d.Clone() : null;
            macros = saved.TryGetValue(Table.Macros, out d) ? MacroTable.FromBytes(d) : null;
            if (macros != null) for (int i = 0; i < macros.Count && i < settings.MacroNames.Count; i++) if (macros[i].Steps.Count > 0 && !string.IsNullOrEmpty(settings.MacroNames[i])) macros[i].Name = settings.MacroNames[i];
        }

        /// <summary>Runs keyboard work off the window's thread. Returns false after showing what went wrong.</summary>
        async Task<bool> RunDevice(Action work)
        {
            if (busy) return false;
            busy = true; busyBar.Visibility = Visibility.Visible; content.IsEnabled = false;
            try { await Task.Run(work); return true; }
            catch (KeyboardException e) { Log(e.Message); Snack(e.Message); return false; }
            finally { busy = false; busyBar.Visibility = Visibility.Hidden; content.IsEnabled = true; }
        }

        /// <summary>The one place that writes to the keyboard: asks the first time, backs up, writes, and verifies.</summary>
        async Task<bool> Write(Table t, byte[] data)
        {
            if (kb == null) { Snack("Connect the keyboard with its USB cable first."); return false; }
            byte[] old; if (!uncertain.Contains(t) && saved.TryGetValue(t, out old) && Same(old, data)) { Snack("The keyboard already has these settings."); return true; }
            if (!demo && !settings.WriteAccepted)
            {
                int a = await Dialog("Write to the keyboard?", "This is the first change to your keyboard. Its current settings are saved under Profiles, Backups, and every write is checked and read back.\n\nWriting lighting and keys was tested on an RK71 with firmware 1.02. Writing macros and options was not; those commands come from related keyboards with the same chip. A failed write could leave the keyboard needing a reset or, at worst, new firmware.", "Cancel", "Write");
                if (a != 1) return false;
                settings.WriteAccepted = true; SaveSettings();
            }
            if (!demo && !learning) store.SaveBackup(Take("Before changing " + t.Title.ToLowerInvariant(), false));
            Keyboard k = kb; uncertain.Add(t);
            if (!await RunDevice(delegate { k.Write(t, data); })) return false;
            uncertain.Remove(t); saved[t] = (byte[])data.Clone(); return true;
        }

        static bool Same(byte[] a, byte[] b) { if (a.Length != b.Length) return false; for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        Snapshot Take(string name, bool withSoft)
        {
            Snapshot s = new Snapshot(); s.Name = name; s.Created = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            foreach (KeyValuePair<Table, byte[]> p in saved) s.Tables[p.Key.Id] = Convert.ToBase64String(p.Value);
            s.MacroNames = new List<string>(settings.MacroNames); if (withSoft) s.Soft = settings.Soft; return s;
        }

        void SaveSettings() { try { store.SaveSettings(settings); } catch (System.IO.IOException e) { Snack("The settings could not be saved: " + e.Message); } catch (UnauthorizedAccessException e) { Snack("The settings could not be saved: " + e.Message); } }
        void ApplySoft() { hook.Configure(settings.Soft); }
        void SoftChanged() { SaveSettings(); ApplySoft(); }

        UIElement NeedKeyboard(string what)
        {
            if (kb == null) return Ui.Card("No keyboard found", "Connect the RK71 with its USB cable. Settings can't be changed over Bluetooth or the 2.4 GHz receiver. PC functions work with any connection.");
            return Ui.Card(what + " not available", "This keyboard's firmware did not return this table, so the app will not write it. The log on the Device page has the details.");
        }

        // ---- window ----

        void OnClosing(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (busy) { e.Cancel = true; Snack("Wait until the keyboard is finished."); return; }
            if (learning) { e.Cancel = true; Snack("Finish or cancel learning the keys first."); return; }
            if (quitting || demo || !settings.CloseToTray || !settings.Soft.Enabled) return;
            e.Cancel = true; Hide(); ShowTray();
            if (!trayHintShown) { trayHintShown = true; tray.ShowBalloonTip(4000, "RK71 Studio", "PC functions keep running here. Right-click to quit.", System.Windows.Forms.ToolTipIcon.Info); }
        }

        public void ShowTray()
        {
            if (tray != null) return;
            tray = new System.Windows.Forms.NotifyIcon(); tray.Text = "RK71 Studio"; tray.Icon = TrayIcon();
            System.Windows.Forms.ContextMenuStrip m = new System.Windows.Forms.ContextMenuStrip();
            m.Items.Add("Open", null, delegate { Restore(); }); m.Items.Add("Quit", null, delegate { quitting = true; Close(); }); tray.ContextMenuStrip = m;
            tray.MouseClick += delegate(object o, System.Windows.Forms.MouseEventArgs a) { if (a.Button == System.Windows.Forms.MouseButtons.Left) Restore(); }; tray.Visible = true;
        }

        public void Restore() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }

        void DarkTitle() { int on = settings.Dark ? 1 : 0; DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref on, 4); }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr w, int a, ref int v, int n);

        static System.IO.Stream IconFile() { return System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico"); }
        static ImageSource AppIcon() { using (System.IO.Stream s = IconFile()) return System.Windows.Media.Imaging.BitmapFrame.Create(s, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad); }
        static System.Drawing.Icon TrayIcon() { using (System.IO.Stream s = IconFile()) return new System.Drawing.Icon(s, System.Windows.Forms.SystemInformation.SmallIconSize); }

        /// <summary>Quits for an updater, but only between keyboard jobs: never during a write, or while learning leaves a temporary layout.</summary>
        public void QuitWhenIdle()
        {
            if (leaving) return;
            leaving = true; int idle = 0; DispatcherTimer t = new DispatcherTimer(DispatcherPriority.Background); t.Interval = TimeSpan.FromMilliseconds(200);
            t.Tick += delegate { idle = busy || polling || learning ? 0 : idle + 1; if (idle < 3) return; t.Stop(); quitting = true; Close(); };
            t.Start();
        }
    }
}
