using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;

namespace MouseMan
{
    /// <summary>The tones everything is drawn in, and the drawings from Pixels.txt.</summary>
    public static class Pixel
    {
        static readonly List<Tint> Tints = new List<Tint>();

        // Each tone in Cherry Classic, and in dark mode.
        public static readonly Brush Page = Tone("#FFF0D4", "#0C0C0C"), Surface = Tone("#F8DFB8", "#1A1A1A"), Rule = Tone("#CF9F6C", "#4A4A4A"),
            Mid = Tone("#7A4030", "#A3A3A3"), Ink = Tone("#3B0A12", "#F2F2F2");
        /// <summary>What is measured: dials, bars, lines and pressed buttons.</summary>
        public static readonly Brush Lit = Tone("#C81E2A", "#F2F2F2");
        /// <summary>The top bar, its words, and the line that marks the open page.</summary>
        public static readonly Brush Bar = Tone("#C81E2A", "#0C0C0C"), BarInk = Tone("#FFF0D4", "#F2F2F2"), BarMid = Tone("#FFE3C4", "#A3A3A3"),
            BarRule = Tone("#7E0F1E", "#4A4A4A"), BarMark = Tone("#FFF0D4", "#EE4433");
        /// <summary>The main button, which is cherry in both.</summary>
        public static readonly Brush Accent = Tone("#C81E2A", "#C81E2A"), AccentHover = Tone("#DD2C35", "#DD2C35"),
            AccentLedge = Tone("#7E0F1E", "#7E0F1E"), OnAccent = Tone("#FFF0D4", "#FFF0D4");

        /// <summary>The colours that drawings bring themselves, by their letter in Pixels.txt.</summary>
        static readonly Dictionary<char, Brush> Paints = new Dictionary<char, Brush>
        {
            { 'k', Tone("#140B0C", "#140B0C") }, { 'd', Tone("#7E0F1E", "#7E0F1E") }, { 'r', Tone("#C81E2A", "#C81E2A") }, { 'h', Tone("#EE4433", "#EE4433") },
            { 'b', Tone("#A8661A", "#A8661A") }, { 'g', Tone("#F0AE2E", "#F0AE2E") }, { 't', Tone("#E3BD8A", "#E3BD8A") }, { 'w', Tone("#FFF0D4", "#FFF0D4") },
            { 'n', Tone("#3A3A3A", "#3A3A3A") }, { 'm', Tone("#8C8C8C", "#8C8C8C") },
            { 'v', Tone("#2160B0", "#2160B0") }, { 's', Tone("#5C9BE6", "#5C9BE6") }, { 'e', Tone("#123A70", "#123A70") }
        };
        /// <summary>The same colours for drawings that turn grey in dark mode.</summary>
        static readonly Dictionary<char, Brush> Fading = new Dictionary<char, Brush>
        {
            { 'k', Tone("#140B0C", "#0C0C0C") }, { 'd', Tone("#7E0F1E", "#5C5C5C") }, { 'r', Tone("#C81E2A", "#858585") }, { 'h', Tone("#EE4433", "#BDBDBD") },
            { 'b', Tone("#A8661A", "#7A7A7A") }, { 'g', Tone("#F0AE2E", "#CFCFCF") }, { 't', Tone("#E3BD8A", "#A3A3A3") }, { 'w', Tone("#FFF0D4", "#F2F2F2") },
            { 'n', Tone("#3A3A3A", "#3A3A3A") }, { 'm', Tone("#8C8C8C", "#8C8C8C") }
        };

        static bool _dark;
        /// <summary>Dark mode. Everything on the screen follows at once, because the brushes stay and only their colours change.</summary>
        public static bool Dark
        {
            get { return _dark; }
            set
            {
                _dark = value;
                foreach (Tint t in Tints) t.Color = value ? t.Night : t.Day;
            }
        }

        public static Brush Paint(char letter, bool fades = false)
        {
            Brush b;
            return (fades ? Fading : Paints).TryGetValue(letter, out b) ? b : null;
        }

        /// <summary>The colour behind a brush.</summary>
        class Tint : DependencyObject
        {
            public static readonly DependencyProperty ColorProperty = DependencyProperty.Register("Color", typeof(Color), typeof(Tint));
            public Color Color { get { return (Color)GetValue(ColorProperty); } set { SetValue(ColorProperty, value); } }
            public Color Day, Night;
        }

        public static readonly Dictionary<char, string[]> Glyphs = new Dictionary<char, string[]>();
        public static readonly Dictionary<string, string[]> Sprites = new Dictionary<string, string[]>();

        static Pixel()
        {
            using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Pixels.txt")))
            {
                string line;
                while ((line = r.ReadLine()) != null)
                {
                    string[] p = line.Split(' ');
                    if (p.Length < 3) continue;
                    var rows = new string[p.Length - 2];
                    Array.Copy(p, 2, rows, 0, rows.Length);
                    if (p[0] == "glyph") Glyphs[p[1][0]] = rows;
                    else if (p[0] == "sprite") Sprites[p[1]] = rows;
                }
            }
        }

        /// <summary>A brush that is one colour in Cherry Classic and another in dark mode.</summary>
        public static Brush Tone(string day, string night)
        {
            var t = new Tint { Day = (Color)ColorConverter.ConvertFromString(day), Night = (Color)ColorConverter.ConvertFromString(night) };
            t.Color = _dark ? t.Night : t.Day;
            Tints.Add(t);
            var b = new SolidColorBrush();
            // Bound rather than set: styles freeze the brushes they use, and a bound one can't be frozen.
            BindingOperations.SetBinding(b, SolidColorBrush.ColorProperty, new Binding("Color") { Source = t });
            return b;
        }

        /// <summary>A length that covers whole screen pixels at any Windows scaling, so edges stay sharp.</summary>
        public static double Snap(Visual v, double length)
        {
            double dpi = VisualTreeHelper.GetDpi(v).DpiScaleX;
            return Math.Max(1, Math.Round(length * dpi)) / dpi;
        }

        /// <summary>Shading made of dots instead of another tone: a quarter or half of the pixels inked.</summary>
        public static Brush Dots(double unit, bool half, Brush ink)
        {
            var g = new GeometryGroup();
            g.Children.Add(new RectangleGeometry(new Rect(0, 0, unit, unit)));
            g.Children.Add(new RectangleGeometry(new Rect(half ? unit : 2 * unit, unit, unit, unit)));
            var b = new DrawingBrush(new GeometryDrawing(ink, null, g))
            {
                TileMode = TileMode.Tile,
                Stretch = Stretch.None,
                AlignmentX = AlignmentX.Left,
                AlignmentY = AlignmentY.Top,
                ViewportUnits = BrushMappingMode.Absolute,
                ViewboxUnits = BrushMappingMode.Absolute
            };
            b.Viewport = b.Viewbox = new Rect(0, 0, (half ? 2 : 4) * unit, 2 * unit);
            return b;
        }
    }

    /// <summary>Text in MouseMan's pixel lettering. For headings and figures; reading text uses a normal font.</summary>
    public class PixelText : FrameworkElement
    {
        const int CapHeight = 7, LineStep = 12, Space = 3;

        public static readonly DependencyProperty TextProperty = DependencyProperty.Register("Text", typeof(string), typeof(PixelText),
            new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register("Size", typeof(double), typeof(PixelText),
            new FrameworkPropertyMetadata(2.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(PixelText),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public string Text { get { return (string)GetValue(TextProperty); } set { SetValue(TextProperty, value); } }
        /// <summary>How big one pixel of a letter is.</summary>
        public double Size { get { return (double)GetValue(SizeProperty); } set { SetValue(SizeProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty) ?? Pixel.Ink; } set { SetValue(ForegroundProperty, value); } }

        List<string> _lines = new List<string>();

        public PixelText() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        static string[] Glyph(char c)
        {
            string[] g;
            if (c == '–') c = '-';
            return Pixel.Glyphs.TryGetValue(c, out g) ? g : Pixel.Glyphs['?'];
        }

        static int Units(string s)
        {
            int w = 0;
            foreach (char c in s) w += (c == ' ' ? Space : Glyph(c)[0].Length) + 1;
            return Math.Max(0, w - 1);
        }

        protected override Size MeasureOverride(Size available)
        {
            double u = Pixel.Snap(this, Size);
            _lines = new List<string>();
            string line = "";
            foreach (string word in (Text ?? "").Split(' '))
            {
                string longer = line == "" ? word : line + " " + word;
                if (line != "" && Units(longer) * u > available.Width) { _lines.Add(line); line = word; }
                else line = longer;
            }
            _lines.Add(line);
            double w = 0;
            foreach (string l in _lines) w = Math.Max(w, Units(l) * u);
            return new Size(w, (CapHeight + LineStep * (_lines.Count - 1)) * u);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, Size);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                for (int l = 0; l < _lines.Count; l++)
                {
                    int x = 0;
                    foreach (char ch in _lines[l])
                    {
                        if (ch == ' ') { x += Space + 1; continue; }
                        string[] rows = Glyph(ch);
                        for (int r = 0; r < rows.Length; r++)
                            for (int k = 0; k < rows[r].Length; k++)
                            {
                                int from = k;
                                while (k < rows[r].Length && rows[r][k] == '#') k++;
                                if (k > from) PixelShape.Add(c, new Rect((x + from) * u, (l * LineStep + r) * u, (k - from) * u, u));
                            }
                        x += rows[0].Length + 1;
                    }
                }
            }
            dc.DrawGeometry(Foreground, null, g);
        }

        protected override AutomationPeer OnCreateAutomationPeer() { return new Peer(this); }

        /// <summary>Lets screen readers read the letters, which are only shapes otherwise.</summary>
        class Peer : FrameworkElementAutomationPeer
        {
            public Peer(PixelText owner) : base(owner) { }
            protected override string GetNameCore() { return ((PixelText)Owner).Text; }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Text; }
        }
    }

    static class PixelShape
    {
        public static void Add(StreamGeometryContext c, Rect r)
        {
            c.BeginFigure(r.TopLeft, true, true);
            c.LineTo(r.TopRight, false, false);
            c.LineTo(r.BottomRight, false, false);
            c.LineTo(r.BottomLeft, false, false);
        }

        /// <summary>A box whose corners are cut in steps; insets are given per pixel row from the top.</summary>
        public static Geometry Box(double w, double h, double u, int[] insets, double shrink)
        {
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            using (var c = g.Open())
            {
                int n = insets.Length;
                for (int i = 0; i < n; i++)
                {
                    double x = insets[i] * u, y = shrink + i * u, width = w - 2 * x;
                    if (width <= 0) continue;
                    Add(c, new Rect(x, y, width, u));
                    Add(c, new Rect(x, h - y - u, width, u));
                }
                double top = shrink + n * u;
                if (h > 2 * top && w > 2 * shrink) Add(c, new Rect(shrink, top, w - 2 * shrink, h - 2 * top));
            }
            g.Freeze();
            return g;
        }
    }

    /// <summary>A panel with a thin line around it and stepped corners.</summary>
    public class PixelBox : Decorator
    {
        static readonly int[] Notch = { 2, 1 }, Small = { 1 }, Circle = { 7, 5, 3, 2, 2, 1, 1 };

        public static readonly DependencyProperty FillProperty = Register("Fill", typeof(Brush), null);
        public static readonly DependencyProperty StrokeProperty = Register("Stroke", typeof(Brush), null);
        public static readonly DependencyProperty CornerProperty = Register("Corner", typeof(string), "Notch");
        public static readonly DependencyProperty PaddingProperty = DependencyProperty.Register("Padding", typeof(Thickness), typeof(PixelBox),
            new FrameworkPropertyMetadata(new Thickness(), FrameworkPropertyMetadataOptions.AffectsMeasure));

        static DependencyProperty Register(string name, Type type, object value)
        {
            return DependencyProperty.Register(name, type, typeof(PixelBox), new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));
        }

        public Brush Fill { get { return (Brush)GetValue(FillProperty) ?? Pixel.Page; } set { SetValue(FillProperty, value); } }
        /// <summary>The line around it, or nothing.</summary>
        public Brush Stroke { get { return (Brush)GetValue(StrokeProperty); } set { SetValue(StrokeProperty, value); } }
        /// <summary>Notch, Small, or Circle (made for a 40 by 40 box).</summary>
        public string Corner { get { return (string)GetValue(CornerProperty); } set { SetValue(CornerProperty, value); } }
        public Thickness Padding { get { return (Thickness)GetValue(PaddingProperty); } set { SetValue(PaddingProperty, value); } }

        public PixelBox() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        protected override Size MeasureOverride(Size s)
        {
            double px = Padding.Left + Padding.Right, py = Padding.Top + Padding.Bottom;
            if (Child == null) return new Size(px, py);
            Child.Measure(new Size(Math.Max(0, s.Width - px), Math.Max(0, s.Height - py)));
            return new Size(Child.DesiredSize.Width + px, Child.DesiredSize.Height + py);
        }

        protected override Size ArrangeOverride(Size s)
        {
            if (Child != null)
                Child.Arrange(new Rect(Padding.Left, Padding.Top,
                    Math.Max(0, s.Width - Padding.Left - Padding.Right), Math.Max(0, s.Height - Padding.Top - Padding.Bottom)));
            return s;
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, 2);
            int[] outer = Corner == "Circle" ? Circle : Corner == "Small" ? Small : Notch;
            Geometry box = PixelShape.Box(ActualWidth, ActualHeight, u, outer, 0);
            if (Stroke == null) { dc.DrawGeometry(Fill, null, box); return; }

            // The inside is every pixel whose neighbours all belong to the shape.
            var inner = new int[outer.Length];
            for (int i = 1; i <= outer.Length; i++)
                inner[i - 1] = Math.Max((i < outer.Length ? outer[i] : 0) + 1, outer[i - 1]);
            dc.DrawGeometry(Stroke, null, box);
            dc.DrawGeometry(Fill, null, PixelShape.Box(ActualWidth, ActualHeight, u, inner, u));
        }
    }

    /// <summary>A picture from Pixels.txt. Mouse buttons in it can be blank, tested (dotted) or pressed (solid).</summary>
    public class Sprite : FrameworkElement
    {
        public static readonly DependencyProperty PictureProperty = DependencyProperty.Register("Picture", typeof(string), typeof(Sprite),
            new FrameworkPropertyMetadata("logo", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register("Size", typeof(double), typeof(Sprite),
            new FrameworkPropertyMetadata(2.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Sprite),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

        public string Picture { get { return (string)GetValue(PictureProperty); } set { SetValue(PictureProperty, value); } }
        public double Size { get { return (double)GetValue(SizeProperty); } set { SetValue(SizeProperty, value); } }
        public Brush Foreground { get { return (Brush)GetValue(ForegroundProperty) ?? Pixel.Ink; } set { SetValue(ForegroundProperty, value); } }

        /// <summary>Whether its own colours turn grey in dark mode. The program icon keeps them.</summary>
        public bool Fades { get; set; }

        string _pressed = "", _tested = "";

        public Sprite() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        protected override AutomationPeer OnCreateAutomationPeer()
        {
            return AutomationProperties.GetName(this) == "" ? null : new Peer(this);
        }

        class Peer : FrameworkElementAutomationPeer
        {
            public Peer(Sprite owner) : base(owner) { }
            protected override AutomationControlType GetAutomationControlTypeCore() { return AutomationControlType.Image; }
        }

        /// <summary>Which of the letters L R M F B to light.</summary>
        public void Light(string pressed, string tested)
        {
            if (pressed == _pressed && tested == _tested) return;
            _pressed = pressed;
            _tested = tested;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size available)
        {
            string[] rows = Pixel.Sprites[Picture];
            double u = Pixel.Snap(this, Size);
            return new Size(rows[0].Length * u, rows.Length * u);
        }

        protected override void OnRender(DrawingContext dc)
        {
            string[] rows = Pixel.Sprites[Picture];
            double u = Pixel.Snap(this, Size);
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                {
                    char c = rows[y][x];
                    Brush b;
                    if (c == '.') continue;
                    if (c == '#') b = Foreground;
                    else if (c == '-') b = Pixel.Page;
                    else if (_pressed.IndexOf(c) >= 0) b = Pixel.Lit;
                    else if (_tested.IndexOf(c) >= 0 && (x + y) % 2 == 0) b = Pixel.Mid;
                    else if (c == 'F' || c == 'B') b = Pixel.Rule;     // side buttons have no outline of their own
                    else b = Pixel.Paint(c, Fades) ?? Pixel.Page;
                    dc.DrawRectangle(b, null, new Rect(x * u, y * u, u, u));
                }
        }
    }

    /// <summary>A dial from 0 to 1, built from blocks. What goes in the middle is up to the page.</summary>
    public class PixelGauge : FrameworkElement
    {
        const int Cells = 58, Steps = 20;
        double _value;
        public double Value
        {
            get { return _value; }
            set { _value = Math.Max(0, Math.Min(1, value)); InvalidateVisual(); }
        }

        public PixelGauge() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        protected override Size MeasureOverride(Size available)
        {
            double u = Pixel.Snap(this, 3) * Cells;
            return new Size(u, u);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, 3), middle = (Cells - 1) / 2.0;
            // Full only when it really is: 99.6% leaves the last step open.
            int lit = _value > 0 ? Math.Max(1, (int)Math.Floor(_value * Steps + 1e-9)) : 0;
            for (int y = 0; y < Cells; y++)
                for (int x = 0; x < Cells; x++)
                {
                    double dx = x - middle, dy = y - middle, r = Math.Sqrt(dx * dx + dy * dy);
                    if (r > 28.6 || r < 22.4) continue;
                    // From the lower left, over the top, to the lower right.
                    double turn = (Math.Atan2(dy, dx) * 180 / Math.PI + 225) % 360 / 270;
                    if (turn > 1) continue;
                    int step = Math.Min(Steps - 1, (int)(turn * Steps));
                    // A gap of one block between two steps, as wide at the rim as further in.
                    double edge = Math.Round(turn * Steps);
                    if (edge > 0 && edge < Steps && Math.Abs(turn - edge / Steps) * 1.5 * Math.PI * r < 0.8) continue;
                    dc.DrawRectangle(step < lit ? Pixel.Lit : Pixel.Rule, null, new Rect(x * u, y * u, u, u));
                }
        }
    }

    /// <summary>A progress bar from 0 to 1.</summary>
    public class PixelBar : FrameworkElement
    {
        double _value;
        public double Value
        {
            get { return _value; }
            set { value = Math.Max(0, Math.Min(1, value)); if (value != _value) { _value = value; InvalidateVisual(); } }
        }

        public PixelBar()
        {
            Height = 12;
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, 2), w = ActualWidth, h = ActualHeight;
            dc.DrawGeometry(Pixel.Rule, null, PixelShape.Box(w, h, u, new[] { 1 }, 0));
            dc.DrawRectangle(Pixel.Page, null, new Rect(u, u, Math.Max(0, w - 2 * u), Math.Max(0, h - 2 * u)));
            double fill = Math.Round((w - 4 * u) * _value / u) * u;
            if (_value > 0) dc.DrawRectangle(Pixel.Lit, null, new Rect(2 * u, 2 * u, Math.Max(u, fill), h - 4 * u));
        }
    }
}
