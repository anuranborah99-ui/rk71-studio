// SPDX-License-Identifier: MIT
using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("RK71 Studio")]
[assembly: AssemblyProduct("RK71 Studio")]
[assembly: AssemblyVersion("0.1.3.0")]

namespace Rk71
{
    static class Program
    {
        /// <summary>
        /// --demo uses a keyboard in memory. --tray starts hidden. --shots FOLDER saves a picture of every page and quits.
        /// </summary>
        [STAThread]
        static int Main(string[] args)
        {
            Guard.Start();
            bool demo = Array.IndexOf(args, "--demo") >= 0; int shots = Array.IndexOf(args, "--shots");
            bool first; using (Mutex one = new Mutex(true, "RK71Studio" + (demo ? "Demo" : ""), out first))
            {
                if (!first) { MessageBox.Show("RK71 Studio is already running. Look in the notification area.", "RK71 Studio"); return 0; }
                Application app = new Application(); app.ShutdownMode = ShutdownMode.OnMainWindowClose; Ui.LoadTheme(app.Resources);
                Ui.SetColors(app.Resources, true);
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    if (shots >= 0) { Console.Error.WriteLine(e.Exception); Environment.Exit(2); }
                    MessageBox.Show("Something went wrong:\n\n" + e.Exception.Message, "RK71 Studio"); e.Handled = true;
                };
                MainWindow w = new MainWindow(demo); app.MainWindow = w;
                if (shots >= 0) { w.Shots(args[shots + 1]); return app.Run(); }
                if (!demo) WaitForExit(w);
                if (Array.IndexOf(args, "--tray") >= 0) { w.ShowTray(); new System.Windows.Interop.WindowInteropHelper(w).EnsureHandle(); }
                else w.Show();
                return app.Run();
            }
        }

        /// <summary>Another program, such as an updater, can set this event to close the app cleanly.</summary>
        static void WaitForExit(MainWindow w)
        {
            EventWaitHandle exit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\RK71Studio.Exit"); exit.Reset();
            Thread t = new Thread(delegate() { while (true) { exit.WaitOne(); w.Dispatcher.BeginInvoke(new Action(w.QuitWhenIdle)); } });
            t.IsBackground = true; t.Name = "Exit event"; t.Start();
        }
    }

    sealed partial class MainWindow
    {
        /// <summary>Renders each page to a PNG, for the README and for checking the layout.</summary>
        public void Shots(string folder)
        {
            Directory.CreateDirectory(folder); ShowActivated = false; Show();
            DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(500); int n = -1;
            string[] names = { "lighting", "per-key", "keys", "functions", "combos", "timing", "macros", "profiles", "device", "light-theme" };
            t.Tick += delegate
            {
                if (busy) return;
                if (n >= 0)
                {
                    RenderTargetBitmap b = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); DrawingVisual v = new DrawingVisual();
                    using (DrawingContext c = v.RenderOpen()) { Rect r = new Rect(0, 0, root.ActualWidth, root.ActualHeight); c.DrawRectangle(Background, null, r); VisualBrush all = new VisualBrush(root); all.ViewboxUnits = BrushMappingMode.Absolute; all.Viewbox = r; c.DrawRectangle(all, null, r); }
                    b.Render(v); PngBitmapEncoder p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(Path.Combine(folder, names[n] + ".png"))) p.Save(f);
                }
                if (++n == names.Length) { t.Stop(); quitting = true; Close(); return; }
                switch (n)
                {
                    case 0: Navigate(0); break;
                    case 1: light.Active = Lighting.PerKeyIndex; foreach (PhysicalKey k in Layout.Keys) { Color c = Ui.FromHsv((k.X + k.Y) * 17 % 360, 1, 1); light.PerKey[settings.SlotOf(k)] = c.R << 16 | c.G << 8 | c.B; } Refresh(); break;
                    case 2: KeyLayer.Set(baseLayer, 55, KeyAction.Key(0, 0xE0)); KeyLayer.Set(baseLayer, 116, KeyAction.Media(0xE9)); keySelected = "Caps Lock"; Navigate(1); break;
                    case 3: settings.Soft.Layers[0]["KC_CAPS"] = "LT(1,KC_ESC)"; settings.Soft.Layers[0]["KC_A"] = "MT(MOD_LCTL,KC_A)"; softKey = "Caps Lock"; Navigate(2); break;
                    case 4: ComboSetting x = new ComboSetting(); x.Keys.Add("KC_J"); x.Keys.Add("KC_K"); x.Action = "KC_ESC"; settings.Soft.Combos.Add(x); softTab = 1; Refresh(); break;
                    case 5: softTab = 6; Refresh(); break;
                    case 6: macros[0].Name = "Greeting"; macros[0].Steps = Macro.Type("Hi", 20); macroSelected = 0; Navigate(3); break;
                    case 7: Navigate(4); break;
                    case 8: Navigate(5); break;
                    case 9: Ui.SetColors(Application.Current.Resources, false); keySelected = "Caps Lock"; Navigate(1); break;
                }
            };
            t.Start();
        }
    }
}
