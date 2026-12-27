using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace MouseMan
{
    /// <summary>
    /// The mouse, in cherry red. How far it is charged and how much it glows shows how good the mouse is, and it can follow the real
    /// mouse: it leans when that moves, lights the buttons that are pressed and turns its wheel.
    /// It is drawn whole at any moment, so a picture of the page needs no animation to have run.
    /// </summary>
    public class Mascot : FrameworkElement
    {
        // Rows and columns of the drawing. The cable is above row 0, and there is room beside the mouse to lean.
        const int W = 25, H = 41, Above = 6, Middle = 12, Top = 5, Bottom = 34;
        const int TickMs = 80, SleepAfterMs = 20000;
        // Half the width of the mouse for each row from Top, outline included.
        static readonly int[] Half = { 5, 7, 8, 9, 9, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 10, 9, 9, 8, 7, 5 };
        const int Seam = 18, WheelTop = 9, WheelBottom = 14;
        // Where the cable bends, from its end down to the mouse.
        static readonly int[] Cable = { 2, 1, 0, 0, 0, 1, 1, 0 };
        // How far sparks fly from the cable after a click, step by step.
        static readonly int[] Fly = { 2, 3, 4, 5, 6, 7 };
        static readonly string[] Z = { "###", ".#.", "###" };

        // In dark mode it is black, grey and white, like the rest of the page.
        static readonly Brush Light = Pixel.Tone("#EE4433", "#8C8C8C"), Red = Pixel.Tone("#C81E2A", "#5C5C5C"), Deep = Pixel.Tone("#7E0F1E", "#363636"),
            Slot = Pixel.Tone("#140B0C", "#0C0C0C"), Cream = Pixel.Tone("#FFF0D4", "#F2F2F2"), Glow = Pixel.Tone("#FFB59A", "#A3A3A3"),
            Yellow = Pixel.Tone("#FFC72C", "#CFCFCF"), Brass = Pixel.Tone("#A8661A", "#7A7A7A"),
            Drained = Pixel.Tone("#C9CBC0", "#1A1A1A"), Shade = Pixel.Tone("#A3A89F", "#363636"), OnDrained = Pixel.Tone("#3B0A12", "#F2F2F2");

        public static readonly DependencyProperty SizeProperty = DependencyProperty.Register("Size", typeof(double), typeof(Mascot),
            new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));
        /// <summary>How big one pixel of it is.</summary>
        public double Size { get { return (double)GetValue(SizeProperty); } set { SetValue(SizeProperty, value); } }

        static bool _resting;
        static event Action RestingChanged;
        /// <summary>Holds every mascot still. Drawing is work that a running test should not compete with.</summary>
        public static bool Resting
        {
            get { return _resting; }
            set
            {
                if (value == _resting) return;
                _resting = value;
                if (RestingChanged != null) RestingChanged();
            }
        }

        class Spark { public double X, Y, Speed; }

        readonly DispatcherTimer _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
        readonly Random _rnd = new Random(7);
        readonly List<Spark> _sparks = new List<Spark>();
        readonly Brush[] _cells = new Brush[W * H];

        Verdict _mood = Verdict.Good;
        double _level = 0.94, _shown = 0.94;    // how far it is charged, and how far it is drawn while it charges
        double _glow = 0.4, _calm = 0.4;        // how much it sparks now, and when left alone
        double _lean, _speed;                   // -1 to 1, and the movement since the last tick
        int _reports, _ticks, _blink = 30, _fly = -1, _turn, _wheelLit, _quietMs;
        string _pressed = "";
        bool _live;                             // follows the real mouse, so it can fall asleep

        public Mascot()
        {
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            _clock.Tick += delegate { Tick(); };
            Action run = () => _clock.IsEnabled = IsVisible && !Resting && SystemParameters.ClientAreaAnimation;
            IsVisibleChanged += delegate { run(); };
            Loaded += delegate { RestingChanged -= run; RestingChanged += run; run(); };
            Unloaded += delegate { RestingChanged -= run; _clock.Stop(); };
            Fill();
        }

        public Verdict Mood { get { return _mood; } }
        public double Level { get { return _level; } }
        public bool Asleep { get { return _live && _quietMs >= SleepAfterMs; } }

        /// <summary>Shows a score from 0 to 10: a good mouse is charged and glows, a bad one is drained.</summary>
        public void Pour(double score)
        {
            _mood = Analyzer.VerdictFor(score);
            _level = 0.94 * Math.Max(0, Math.Min(10, score)) / 10;
            _calm = _glow = _mood == Verdict.Steady ? 0.8 : _mood == Verdict.Good ? 0.45 : _mood == Verdict.Uneven ? 0.12 : 0;
            _shown = _clock.IsEnabled ? 0 : _level;
            Fill();
            InvalidateVisual();
        }

        // ---- following the real mouse ----

        public void Moved(int x)
        {
            _live = true;
            _quietMs = 0;
            _speed += x;
            _reports++;
        }

        /// <summary>Which of the letters L R M F B are down. A new one makes sparks fly.</summary>
        public void Press(string pressed)
        {
            if (pressed == _pressed) return;
            _live = true;
            _quietMs = 0;
            if (pressed.Length > _pressed.Length && _fly < 0) _fly = 0;
            _pressed = pressed;
            InvalidateVisual();
        }

        public void Scroll(bool down)
        {
            _live = true;
            _quietMs = 0;
            _turn += down ? 1 : 2;              // of 3, so 2 is one back
            _wheelLit = 3;
            InvalidateVisual();
        }

        /// <summary>One step of the animation. The clock calls this, and so do the tests.</summary>
        public void Tick()
        {
            _ticks++;
            _quietMs = Math.Min(SleepAfterMs, _quietMs + TickMs);

            // The top trails behind the hand and swings back when it stops.
            double pull = Math.Max(-1, Math.Min(1, -_speed / 150));
            _lean += (pull - _lean) * 0.45;
            if (Math.Abs(_lean) < 0.02) _lean = 0;
            // 125 reports a second make it spark a little, 8,000 make it glow all over.
            double busy = _reports == 0 ? 0 : Math.Min(1, Math.Log(1 + _reports * 1000.0 / TickMs / 60, 2) / 7);
            double to = Asleep ? 0.05 : Math.Max(_calm, busy);
            _glow += (to - _glow) * (to > _glow ? 0.4 : 0.06);
            _speed = 0;
            _reports = 0;

            if (_shown < _level) _shown = Math.Min(_level, _shown + Math.Max(0.012, (_level - _shown) * 0.12));
            if (_fly >= 0 && ++_fly >= Fly.Length) _fly = -1;
            if (_wheelLit > 0) _wheelLit--;
            if (--_blink < -1) _blink = 25 + _rnd.Next(40);

            int top = Edge;
            for (int i = _sparks.Count - 1; i >= 0; i--)
            {
                Spark b = _sparks[i];
                b.Y -= b.Speed;
                if (_rnd.Next(5) == 0) b.X += _rnd.Next(3) - 1;
                if (b.Y <= top) _sparks.RemoveAt(i);
            }
            if (_rnd.NextDouble() < _glow * 1.2) AddSpark(Bottom - 1);
            if (_rnd.NextDouble() < _glow * 0.8 - 0.3) AddSpark(Bottom - 2);
            InvalidateVisual();
        }

        void AddSpark(double y)
        {
            int half = Half[(int)y - Top] - 2;
            _sparks.Add(new Spark { X = _rnd.Next(-half, half + 1), Y = y, Speed = 0.5 + _rnd.NextDouble() * (0.5 + _glow) });
        }

        /// <summary>Sparks as they would be after a while.</summary>
        void Fill()
        {
            _sparks.Clear();
            int top = (int)Math.Ceiling(Row(_level)) + 1, many = (int)(_glow * (Bottom - top));
            for (int i = 0; i < many && top < Bottom; i++) AddSpark(_rnd.Next(top, Bottom));
        }

        static double Row(double level) { return Bottom - level * (Bottom - Top); }
        /// <summary>The row up to which it is charged.</summary>
        int Edge { get { return (int)Math.Round(Row(_shown)); } }

        // ---- drawing ----

        protected override Size MeasureOverride(Size available)
        {
            double u = Pixel.Snap(this, Size);
            return new Size(W * u, H * u);
        }

        void Set(int x, int row, Brush b, int up = 0)
        {
            // The back stands still and the cable leans the furthest.
            x += Middle + (int)Math.Round(3 * _lean * (Bottom - row) / Bottom);
            int y = row + Above - up;
            if (x >= 0 && x < W && y >= 0 && y < H) _cells[y * W + x] = b;
        }

        static bool Outline(int row, int x)
        {
            x = Math.Abs(x);
            int i = row - Top;
            return x == Half[i] || row == Top || row == Bottom || x > Half[i - 1] || x > Half[i + 1];
        }

        /// <summary>The face, which has to stand out whether the mouse is charged there or not.</summary>
        void Line(int x, int row) { Set(x, row, row > Edge ? Cream : OnDrained); }

        void Line(int row, params int[] xs) { foreach (int x in xs) Line(x, row); }

        void Compose()
        {
            Array.Clear(_cells, 0, _cells.Length);
            int edge = Edge;
            bool left = _pressed.IndexOf('L') >= 0, right = _pressed.IndexOf('R') >= 0;

            for (int i = 0; i < Cable.Length; i++)
                for (int x = 0; x < 2; x++) Set(Cable[i] + x - 1, Top - Cable.Length + i, Pixel.Ink);
            for (int x = -1; x <= 1; x++) Set(x, Top - 1, Pixel.Ink);

            for (int row = Top; row <= Bottom; row++)
            {
                int half = Half[row - Top];
                for (int x = -half; x <= half; x++)
                {
                    if (Outline(row, x)) { Set(x, row, Pixel.Ink); continue; }
                    double u = (x + half) / (2.0 * half);
                    bool odd = (x + row) % 2 != 0;
                    Brush b;
                    if (row < Seam && (x < 0 && left || x > 0 && right)) b = u > 0.75 && odd ? Brass : Yellow;
                    else if (row < edge) b = u > 0.8 || u > 0.62 && odd ? Shade : Drained;
                    else if (row == edge) b = Glow;
                    else b = u < 0.16 ? Light : u > 0.86 || u > 0.74 && odd ? Deep : Red;
                    Set(x, row, b);
                }
            }

            foreach (Spark b in _sparks)
            {
                int row = (int)Math.Round(b.Y), x = (int)Math.Round(b.X);
                bool onFace = row > 20 && row < 30 && Math.Abs(x) < 7;     // it would look like freckles
                if (row > edge && row < Bottom && Math.Abs(x) < Half[row - Top] - 1 && !onFace) Set(x, row, b.Speed > 0.9 ? Yellow : Glow);
            }

            // The yellow lines that part the two buttons from each other and from the back
            for (int row = Top + 1; row < Seam; row++) Set(0, row, left || right ? Slot : row > edge ? Yellow : Brass);
            for (int x = -Half[Seam - Top] + 1; x < Half[Seam - Top]; x++) Set(x, Seam, Seam > edge ? Yellow : Brass);
            bool wheel = _wheelLit > 0 || _pressed.IndexOf('M') >= 0;
            for (int row = WheelTop - 1; row <= WheelBottom + 1; row++)
                for (int x = -2; x <= 2; x++)
                {
                    bool end = row < WheelTop || row > WheelBottom;
                    if (end && Math.Abs(x) == 2) continue;
                    if (end || Math.Abs(x) == 2) Set(x, row, Slot);
                    else Set(x, row, (row + _turn) % 3 == 0 ? Slot : wheel ? Cream : Yellow);
                }
            for (int k = 0; k < 6; k++)
                Set(-Half[20 - Top] - 1, 20 + k + k / 3, _pressed.IndexOf(k < 3 ? 'F' : 'B') >= 0 ? Yellow : Pixel.Ink);

            Face();

            // Sparks from the cable
            if (_fly >= 0)
                for (int i = 0; i < 6; i++)
                {
                    int side = i % 2 == 0 ? -1 : 1, far = Fly[_fly];
                    Set(side * (2 + far * (i / 2 + 1) / 4), Top - 2 - far * (3 - i / 2) / 3, i % 3 == 0 ? Light : Brass);
                }

            if (Asleep)
                for (int i = 0; i < 2; i++)
                {
                    int t = (_ticks / 5 + i * 5) % 10;
                    if (t > 7) continue;
                    for (int r = 0; r < 3; r++)
                        for (int c = 0; c < 3; c++)
                            if (Z[r][c] == '#' && 4 - t + r + Above >= 0) Set(7 + t / 3 + c, 4 - t + r, Pixel.Ink);
                }
        }

        void Face()
        {
            if (Asleep)
            {
                Line(23, -5, -4, -3, -2, 2, 3, 4, 5);
                Line(28, -1, 0, 1);
                return;
            }
            if (_mood == Verdict.Unreliable)
            {
                Line(22, -5, -2, 2, 5);
                Line(23, -4, -3, 3, 4);
                Line(24, -5, -2, 2, 5);
                Line(27, -2, -1, 1, 2);
                Line(28, -3, 0, 3);
                return;
            }
            bool happy = _mood == Verdict.Steady || _glow > 0.55 && _mood == Verdict.Good;
            int look = _lean > 0.25 ? -1 : _lean < -0.25 ? 1 : 0;       // where the hand is going
            if (happy)
            {
                Line(22, -4, -3, 3, 4);
                Line(23, -5, -2, 2, 5);
            }
            else if (_blink < 1) Line(23, look - 4, look - 3, look + 3, look + 4);
            else
                for (int row = 22; row < 24; row++) Line(row, look - 4, look - 3, look + 3, look + 4);
            if (_mood == Verdict.Uneven) { Line(28, -3, -2, -1, 0, 1, 2, 3); return; }
            Line(27, -3, 3);
            Line(28, -2, -1, 0, 1, 2);
        }

        protected override void OnRender(DrawingContext dc)
        {
            Compose();
            double u = Pixel.Snap(this, Size);
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; )
                {
                    Brush b = _cells[y * W + x];
                    int from = x;
                    while (x < W && _cells[y * W + x] == b) x++;
                    if (b != null) dc.DrawRectangle(b, null, new Rect(from * u, y * u, (x - from) * u, u));
                }
        }
    }
}
