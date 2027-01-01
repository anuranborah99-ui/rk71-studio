// SPDX-License-Identifier: MIT
// Material colors, small builders for controls, the keyboard picture and the color picker.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Rk71
{
    static class Ui
    {
        static readonly string[] names = { "Surface", "Container", "High", "Highest", "OnSurface", "OnSurfaceVariant", "Outline", "OutlineVariant", "Primary", "OnPrimary", "PrimaryContainer", "OnPrimaryContainer", "SecondaryContainer", "OnSecondaryContainer", "Error", "Inverse", "OnInverse", "Scrim" };
        static readonly string[] dark = { "#111318", "#1D2024", "#282A2F", "#33353A", "#E2E2E9", "#C4C6D0", "#8E9099", "#44474E", "#AAC7FF", "#0A305F", "#284777", "#D6E3FF", "#3E4759", "#DAE2F9", "#FFB4AB", "#E2E2E9", "#2E3036", "#99000000" };
        static readonly string[] light = { "#F9F9FF", "#EDEDF4", "#E7E8EE", "#E2E2E9", "#191C20", "#44474E", "#74777F", "#C4C6D0", "#415F91", "#FFFFFF", "#D6E3FF", "#284777", "#DAE2F9", "#3E4759", "#BA1A1A", "#2E3036", "#F0F0F7", "#66000000" };

        public static void LoadTheme(ResourceDictionary into)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Theme.xaml")) into.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(s));
        }

        public static void SetColors(ResourceDictionary into, bool isDark)
        {
            for (int i = 0; i < names.Length; i++) { SolidColorBrush b = new SolidColorBrush((Color)ColorConverter.ConvertFromString((isDark ? dark : light)[i])); b.Freeze(); into[names[i]] = b; }
        }

        public static Color Rgb(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); }
        public static Style Style(string key) { return (Style)Application.Current.FindResource(key); }
        public static T Res<T>(T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }

        public static TextBlock Text(string s, string style)
        {
            TextBlock t = new TextBlock(); t.Text = s; if (style != null) t.Style = Style(style); return t;
        }

        public static Button Button(string label, string style, Action click)
        {
            Button b = new Button(); b.Content = label; b.Style = Style(style); b.Click += delegate { click(); }; return b;
        }

        public static StackPanel Column(params UIElement[] c) { StackPanel p = new StackPanel(); foreach (UIElement e in c) if (e != null) p.Children.Add(e); return p; }
        public static WrapPanel Row(params UIElement[] c)
        {
            WrapPanel p = new WrapPanel();
            foreach (UIElement e in c) if (e != null) { FrameworkElement f = e as FrameworkElement; if (f != null) f.VerticalAlignment = VerticalAlignment.Center; p.Children.Add(e); }
            return p;
        }
        public static T Gap<T>(T e, double top) where T : FrameworkElement { e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom); return e; }

        public static Border Card(string title, string body, params UIElement[] c)
        {
            StackPanel p = new StackPanel();
            if (title != null) p.Children.Add(Text(title, "Title"));
            if (body != null) p.Children.Add(Gap(Text(body, "Body"), 4));
            bool first = title != null || body != null;
            foreach (UIElement e in c) { if (e == null) continue; if (first && e is FrameworkElement) { FrameworkElement f = (FrameworkElement)e; f.Margin = new Thickness(f.Margin.Left, f.Margin.Top + 14, f.Margin.Right, f.Margin.Bottom); first = false; } p.Children.Add(e); }
            Border b = new Border(); b.Style = Style("Card"); b.Child = p; return b;
        }

        public static CheckBox Switch(string label, bool on, Action<bool> changed)
        {
            CheckBox c = new CheckBox(); c.Content = Text(label, null); c.Style = Style("Switch"); c.IsChecked = on; AutomationProperties.SetName(c, label);
            c.Checked += delegate { changed(true); }; c.Unchecked += delegate { changed(false); }; return c;
        }

        public static WrapPanel Chips(IList<string> labels, int selected, Action<int> chosen)
        {
            WrapPanel p = new WrapPanel(); string group = Guid.NewGuid().ToString();
            for (int i = 0; i < labels.Count; i++)
            {
                int n = i; RadioButton r = new RadioButton(); r.Content = labels[i]; r.GroupName = group; r.Style = Style("Chip"); r.IsChecked = i == selected;
                r.Checked += delegate { chosen(n); }; p.Children.Add(r);
            }
            return p;
        }

        public static StackPanel Slider(string label, int min, int max, int value, string unit, Action<int> changed)
        {
            TextBlock t = Text("", "Label"); Slider s = new Slider(); s.Minimum = min; s.Maximum = max; s.TickFrequency = 1; s.IsSnapToTickEnabled = true; s.SmallChange = 1; s.LargeChange = Math.Max(1, (max - min) / 10);
            s.Value = Math.Max(min, Math.Min(max, value)); t.Text = label + "  " + value + unit; AutomationProperties.SetName(s, label);
            s.ValueChanged += delegate { t.Text = label + "  " + (int)s.Value + unit; changed((int)s.Value); };
            StackPanel p = Column(t, s); p.Margin = new Thickness(0, 0, 0, 6); return p;
        }

        public static ComboBox Combo(IEnumerable<string> items, int selected, Action<int> changed)
        {
            ComboBox c = new ComboBox(); foreach (string i in items) c.Items.Add(i); c.SelectedIndex = selected;
            c.SelectionChanged += delegate { if (c.SelectedIndex >= 0) changed(c.SelectedIndex); }; c.Margin = new Thickness(0, 0, 8, 0); return c;
        }

        /// <summary>A text field that reports when typing ends (focus leaves or Enter).</summary>
        public static TextBox Field(string name, string value, double width, Action<string> done)
        {
            TextBox t = new TextBox(); t.Text = value; if (width > 0) t.Width = width; t.Margin = new Thickness(0, 0, 8, 0); t.ToolTip = name; AutomationProperties.SetName(t, name);
            string last = value;
            Action commit = delegate { if (t.Text != last) { last = t.Text; done(t.Text); } };
            t.LostKeyboardFocus += delegate { commit(); }; t.KeyDown += delegate(object s, KeyEventArgs e) { if (e.Key == Key.Enter) commit(); };
            return t;
        }

        public static StackPanel Labeled(string label, UIElement e) { TextBlock t = Text(label, "Label"); t.Margin = new Thickness(0, 0, 0, 6); FrameworkElement f = e as FrameworkElement; if (f != null && !double.IsNaN(f.Width)) f.HorizontalAlignment = HorizontalAlignment.Left; StackPanel p = Column(t, e); p.Margin = new Thickness(0, 0, 12, 10); return p; }

        public static Color FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r = 0, g = 0, b = 0;
            if (h < 60) { r = c; g = x; } else if (h < 120) { r = x; g = c; } else if (h < 180) { g = c; b = x; } else if (h < 240) { g = x; b = c; } else if (h < 300) { r = x; b = c; } else { r = c; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            h = d == 0 ? 0 : max == r ? 60 * (((g - b) / d + 6) % 6) : max == g ? 60 * ((b - r) / d + 2) : 60 * ((r - g) / d + 4);
            s = max == 0 ? 0 : d / max; v = max;
        }
    }

    /// <summary>The RK71 drawn to scale. Pages set a color and a small second label for each key.</summary>
    sealed class KeyboardView : Viewbox
    {
        const double U = 54;
        sealed class Cap { public Border Box; public TextBlock Main, Sub; }
        readonly Dictionary<string, Cap> caps = new Dictionary<string, Cap>();
        string selected;
        public Action<PhysicalKey> Pressed = delegate { };
        /// <summary>When true, dragging over keys presses them too.</summary>
        public bool Paint;

        public KeyboardView()
        {
            Canvas c = new Canvas(); c.Width = Layout.Width * U; c.Height = Layout.Height * U; c.Background = Brushes.Transparent;
            foreach (PhysicalKey k in Layout.Keys)
            {
                PhysicalKey key = k; Cap cap = new Cap();
                cap.Main = Ui.Text(k.Label, null); cap.Main.FontSize = 13; cap.Main.TextWrapping = TextWrapping.NoWrap;
                cap.Sub = Ui.Text("", null); cap.Sub.FontSize = 9.5; cap.Sub.TextTrimming = TextTrimming.CharacterEllipsis; cap.Sub.TextWrapping = TextWrapping.NoWrap; cap.Sub.VerticalAlignment = VerticalAlignment.Bottom;
                Grid g = new Grid(); g.Margin = new Thickness(6, 4, 4, 4); g.Children.Add(cap.Main); g.Children.Add(cap.Sub);
                cap.Box = new Border(); cap.Box.Width = k.W * U - 5; cap.Box.Height = U - 5; cap.Box.CornerRadius = new CornerRadius(8); cap.Box.BorderThickness = new Thickness(2); cap.Box.Child = g; cap.Box.Cursor = Cursors.Hand;
                AutomationProperties.SetName(cap.Box, k.Id);
                Canvas.SetLeft(cap.Box, k.X * U); Canvas.SetTop(cap.Box, k.Y * U);
                cap.Box.MouseLeftButtonDown += delegate { Pressed(key); };
                cap.Box.MouseEnter += delegate(object s, MouseEventArgs e) { if (Paint && e.LeftButton == MouseButtonState.Pressed) Pressed(key); };
                caps[k.Id] = cap; c.Children.Add(cap.Box); Set(k, null, "", false);
            }
            Child = c; Stretch = Stretch.Uniform; MaxWidth = Layout.Width * U; HorizontalAlignment = HorizontalAlignment.Left;
        }

        public void Set(PhysicalKey k, Color? fill, string sub, bool strong)
        {
            Cap c = caps[k.Id]; c.Sub.Text = sub; c.Box.ToolTip = string.IsNullOrEmpty(sub) ? null : k.Id + ": " + sub;
            string text = strong ? "OnPrimaryContainer" : "OnSurface";
            if (fill.HasValue)
            {
                Color f = fill.Value; c.Box.Background = new SolidColorBrush(f);
                Brush b = 0.299 * f.R + 0.587 * f.G + 0.114 * f.B > 140 ? Brushes.Black : Brushes.White; c.Main.Foreground = b; c.Sub.Foreground = b;
            }
            else { Ui.Res(c.Box, Border.BackgroundProperty, strong ? "PrimaryContainer" : "Highest"); Ui.Res(c.Main, TextBlock.ForegroundProperty, text); Ui.Res(c.Sub, TextBlock.ForegroundProperty, text); }
        }

        public void Select(PhysicalKey k)
        {
            if (selected != null) caps[selected].Box.BorderBrush = Brushes.Transparent;
            selected = k == null ? null : k.Id;
            if (selected != null) Ui.Res(caps[selected].Box, Border.BorderBrushProperty, "Primary");
        }
    }

    sealed class ColorPicker : StackPanel
    {
        double h, s, v; bool quiet;
        readonly Grid square = new Grid(); readonly Rectangle hueFill = new Rectangle(); readonly Ellipse dot = new Ellipse(); readonly Slider hue = new Slider(); readonly TextBox hex; readonly Border sample = new Border();
        readonly Action<Color> changed;
        const double W = 260, H = 130;

        public ColorPicker(Color start, Action<Color> onChange)
        {
            changed = onChange; Width = W; HorizontalAlignment = HorizontalAlignment.Left;
            square.Width = W; square.Height = H; square.Cursor = Cursors.Cross; square.ClipToBounds = true;
            Rectangle white = new Rectangle(), black = new Rectangle();
            white.Fill = new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0); black.Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90);
            foreach (Rectangle r in new[] { hueFill, white, black }) { r.RadiusX = r.RadiusY = 10; square.Children.Add(r); }
            dot.Width = dot.Height = 16; dot.Stroke = Brushes.White; dot.StrokeThickness = 3; dot.HorizontalAlignment = HorizontalAlignment.Left; dot.VerticalAlignment = VerticalAlignment.Top; dot.IsHitTestVisible = false; square.Children.Add(dot);
            square.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { square.CaptureMouse(); Pick(e.GetPosition(square)); };
            square.MouseMove += delegate(object o, MouseEventArgs e) { if (square.IsMouseCaptured) Pick(e.GetPosition(square)); };
            square.MouseLeftButtonUp += delegate { square.ReleaseMouseCapture(); };
            Children.Add(square);

            LinearGradientBrush rainbow = new LinearGradientBrush(); rainbow.EndPoint = new Point(1, 0); for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new GradientStop(Ui.FromHsv(i * 60 % 360, 1, 1), i / 6.0));
            Border bar = new Border(); bar.Height = 10; bar.CornerRadius = new CornerRadius(5); bar.Background = rainbow; bar.Margin = new Thickness(0, 10, 0, 0); Children.Add(bar);
            hue.Maximum = 359; hue.Margin = new Thickness(0, -4, 0, 0); AutomationProperties.SetName(hue, "Hue"); hue.ValueChanged += delegate { if (!quiet) { h = hue.Value; if (s < 0.05) s = 1; if (v < 0.05) v = 1; Show(true); } }; Children.Add(hue);

            sample.Width = 40; sample.Height = 40; sample.CornerRadius = new CornerRadius(8); sample.Margin = new Thickness(0, 0, 8, 0);
            hex = Ui.Field("Color as RRGGBB", "", 110, delegate(string t)
            {
                int n; if (int.TryParse(t.Trim().TrimStart('#'), System.Globalization.NumberStyles.HexNumber, null, out n) && t.Trim().TrimStart('#').Length == 6) { Ui.ToHsv(Ui.Rgb(n), out h, out s, out v); Show(true); } else Show(false);
            });
            Children.Add(Ui.Row(sample, hex));
            WrapPanel sw = new WrapPanel(); sw.Margin = new Thickness(0, 10, 0, 0);
            foreach (int c in new[] { 0xFF0000, 0xFF7A00, 0xFFE100, 0x7CFF00, 0x00FF55, 0x00FFD5, 0x0095FF, 0x1E00FF, 0x9500FF, 0xFF00C8, 0xFFFFFF, 0x000000 })
            {
                int cc = c; Border b = new Border(); b.Width = b.Height = 28; b.CornerRadius = new CornerRadius(14); b.Margin = new Thickness(0, 0, 15, 8); b.Background = new SolidColorBrush(Ui.Rgb(c)); b.BorderThickness = new Thickness(1); Ui.Res(b, Border.BorderBrushProperty, "Outline"); b.Cursor = Cursors.Hand;
                b.MouseLeftButtonUp += delegate { Ui.ToHsv(Ui.Rgb(cc), out h, out s, out v); Show(true); }; sw.Children.Add(b);
            }
            Children.Add(sw);
            Ui.ToHsv(start, out h, out s, out v); Show(false);
        }

        void Pick(Point p) { s = Math.Max(0, Math.Min(1, p.X / W)); v = 1 - Math.Max(0, Math.Min(1, p.Y / H)); Show(true); }

        void Show(bool tell)
        {
            quiet = true; hue.Value = h; quiet = false;
            Color c = Ui.FromHsv(h % 360, s, v); hueFill.Fill = new SolidColorBrush(Ui.FromHsv(h % 360, 1, 1)); sample.Background = new SolidColorBrush(c);
            dot.Margin = new Thickness(s * W - 8, (1 - v) * H - 8, 0, 0); hex.Text = string.Format("{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
            if (tell) changed(c);
        }
    }
}
