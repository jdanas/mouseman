using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MouseMan
{
    /// <summary>
    /// The rules of the circle game played during a polling test: circles wait around a ring and are caught
    /// by sweeping over them. Lengths are in ring radiuses from the middle of the ring, with y pointing down.
    /// It only looks at how the mouse moves and has no part in the measurement or the score of the mouse.
    /// </summary>
    public class CircleGame
    {
        public const int Ahead = 3;                     // circles waiting at any time
        public const double SpotRadius = 0.2;
        const double Reach = 0.3;                       // how near the pointer must come; kinder than it looks
        const double Farthest = 1.4;                    // the pointer never leaves the field
        const double CentreSec = 0.5, SizeSec = 0.5;    // how quickly it learns where and how big your circles are
        const double SmallestCounts = 30;               // anything smaller is a trembling hand, not a circle

        public class Spot
        {
            public double Angle, Radius;                // the angle goes on past a full turn, like the pointer's
            public int Number;                          // 1 to 4, over and over
            public double X { get { return Radius * Math.Cos(Angle); } }
            public double Y { get { return Radius * Math.Sin(Angle); } }
        }

        readonly Random _rnd;
        readonly List<Spot> _spots = new List<Spot>();
        double _px, _py, _size;                         // position within your circle and its usual radius, in counts
        double _angle;
        int _number;

        public double X { get; private set; }
        public double Y { get; private set; }
        /// <summary>Circles per second, smoothed. Clockwise is positive.</summary>
        public double Turns { get; private set; }
        /// <summary>1 when clockwise, -1 when not.</summary>
        public int Direction { get; private set; }
        public int Caught { get; private set; }
        public int Missed { get; private set; }
        public int Combo { get; private set; }
        public int BestCombo { get; private set; }
        public int Points { get; private set; }
        /// <summary>The circles to catch, the next one first.</summary>
        public IList<Spot> Spots { get { return _spots; } }

        /// <summary>A circle is gone: caught (true) or missed.</summary>
        public event Action<Spot, bool> Gone;

        public CircleGame(int seed)
        {
            _rnd = new Random(seed);
            Direction = 1;
            _angle = -Math.PI / 2;
            Lay();
        }

        /// <summary>Forgets the score, so that practice during the countdown doesn't count.</summary>
        public void ResetScore() { Caught = Missed = Combo = BestCombo = Points = 0; }

        /// <summary>How far along the ring a circle still is, in radians. Negative once passed.</summary>
        public double Distance(Spot s) { return Direction * (s.Angle - _angle); }

        /// <summary>Takes in what the mouse moved, in counts, since the last call.</summary>
        public void Move(double dx, double dy, double sec)
        {
            if (sec <= 0) return;
            // Mice differ in counts per inch and hands drift, so there is no fixed scale or middle. The position
            // slowly slides back to the middle, which leaves the shape of the circle and takes out the drift.
            double keep = Math.Exp(-sec / CentreSec);
            _px = _px * keep + dx;
            _py = _py * keep + dy;
            double r = Math.Sqrt(_px * _px + _py * _py);
            if (dx != 0 || dy != 0) _size = _size == 0 ? r : _size + (r - _size) * (1 - Math.Exp(-sec / SizeSec));
            double scale = 1 / Math.Max(SmallestCounts, _size);
            if (r * scale > Farthest) scale = Farthest / r;
            double oldX = X, oldY = Y;
            X = _px * scale;
            Y = _py * scale;

            double turn = 0;
            if (X * X + Y * Y > 0.09)                   // near the middle the angle means nothing
            {
                turn = Math.Atan2(Y, X) - _angle;
                turn -= 2 * Math.PI * Math.Round(turn / (2 * Math.PI));
                _angle += turn;
            }
            Turns += (turn / (2 * Math.PI) / sec - Turns) * (1 - Math.Exp(-sec / 0.25));
            if (Turns * Direction < -0.4)               // you went the other way: lay them out again, at no cost
            {
                Direction = -Direction;
                _spots.Clear();
                Lay();
                return;
            }

            while (true)
            {
                Spot next = _spots[0];
                double off = FromLine(next.X, next.Y, oldX, oldY, X, Y);
                bool caught = off < Reach;
                // Where the pointer has just been counts too, so a circle is only lost once well behind.
                if (!caught && Distance(next) > -0.5) break;
                _spots.RemoveAt(0);
                Lay();
                if (caught)
                {
                    Caught++;
                    Combo++;
                    BestCombo = Math.Max(BestCombo, Combo);
                    Points += off < Reach / 2 ? 300 : 100;
                }
                else { Missed++; Combo = 0; }
                if (Gone != null) Gone(next, caught);
            }
        }

        void Lay()
        {
            while (_spots.Count < Ahead)
            {
                double from = _spots.Count > 0 ? _spots[_spots.Count - 1].Angle : _angle;
                _spots.Add(new Spot
                {
                    Angle = from + Direction * (70 + 15 * _rnd.Next(5)) * Math.PI / 180,
                    Radius = 0.9 + 0.2 * _rnd.NextDouble(),
                    Number = _number++ % 4 + 1
                });
            }
        }

        /// <summary>Distance of a point to the straight line from a to b. At one look per frame the pointer jumps.</summary>
        static double FromLine(double x, double y, double ax, double ay, double bx, double by)
        {
            double lx = bx - ax, ly = by - ay, length = lx * lx + ly * ly;
            double at = length == 0 ? 0 : Math.Max(0, Math.Min(1, ((x - ax) * lx + (y - ay) * ly) / length));
            double dx = x - ax - at * lx, dy = y - ay - at * ly;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }

    /// <summary>
    /// Shows the circle game. Drawing is work the measurement competes with, so everything is drawn once, when
    /// the size is known. After that only what changed is touched, which keeps the part of the screen that has
    /// to be painted again small.
    /// </summary>
    public class CircleField : FrameworkElement
    {
        const int Trail = 8, Bursts = 2;
        const double BurstSec = 0.2;

        class Piece
        {
            public readonly ContainerVisual Holder = new ContainerVisual();
            public readonly ScaleTransform Scale = new ScaleTransform(1, 1);
            public double Age = double.PositiveInfinity;
            double _opacity, _scale = 1;
            Vector _at;

            // WPF paints a piece again even when it is set to what it already was.
            public void Fade(double opacity) { if (opacity != _opacity) Holder.Opacity = _opacity = opacity; }
            public void Resize(double scale) { if (scale != _scale) Scale.ScaleX = Scale.ScaleY = _scale = scale; }
            public void MoveTo(Vector at) { if (at != _at) Holder.Offset = _at = at; }
        }

        readonly CircleGame _game;
        readonly VisualCollection _all;
        Piece[] _spots, _hits, _misses, _trail;         // spots by their number
        Piece _ring, _pointer;
        readonly double[] _tx = new double[Trail], _ty = new double[Trail];
        int _nextHit, _nextMiss;
        double _radius;                                 // of the ring, on screen

        public CircleField(CircleGame game)
        {
            _game = game;
            _all = new VisualCollection(this);
            RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
            SizeChanged += delegate { Build(); Update(0); };
            game.Gone += (spot, caught) =>
            {
                if (_spots == null) return;
                Piece p = caught ? _hits[_nextHit++ % Bursts] : _misses[_nextMiss++ % Bursts];
                p.Age = 0;
                Place(p, spot.X, spot.Y);
            };
        }

        protected override int VisualChildrenCount { get { return _all.Count; } }
        protected override Visual GetVisualChild(int index) { return _all[index]; }

        void Build()
        {
            _all.Clear();
            _radius = Math.Min(ActualWidth, ActualHeight) * 0.3;
            double u = Pixel.Snap(this, Math.Max(2, _radius / 90)), spot = _radius * CircleGame.SpotRadius;

            Make(dc => dc.DrawGeometry(Pixel.Paint('n'), null, Ring(_radius, 2 * u, u))).Fade(1);
            _ring = Make(dc => dc.DrawGeometry(Pixel.Paint('g'), null, Ring(spot, u, u)));
            _ring.Fade(1);
            _spots = Many(4, i => dc =>
            {
                dc.DrawGeometry(Pixel.Paint('k'), null, Ring(spot, spot, u));
                dc.DrawGeometry(Pixel.Paint('w'), null, Ring(spot, 2 * u, u));
                Number(dc, i + 1, 2 * u);
            });
            _hits = Many(Bursts, i => dc => dc.DrawGeometry(Pixel.Paint('g'), null, Ring(spot, 2 * u, u)));
            _misses = Many(Bursts, i => dc => Rows(dc, Pixel.Sprites["cross"], 2 * u, Pixel.Paint('t')));
            _trail = Many(Trail, i => dc =>
            {
                double side = Math.Ceiling(4.0 * (Trail - i) / Trail) * u;
                dc.DrawRectangle(Pixel.Paint('h'), null, new Rect(-side / 2, -side / 2, side, side));
            });
            _pointer = Make(dc => dc.DrawGeometry(Pixel.Paint('w'), null, Ring(5 * u, 5 * u, u)));
            for (int i = 0; i < Trail; i++) { _tx[i] = _game.X; _ty[i] = _game.Y; }
        }

        Piece[] Many(int count, Func<int, Action<DrawingContext>> draw)
        {
            var pieces = new Piece[count];
            for (int i = count - 1; i >= 0; i--) pieces[i] = Make(draw(i));
            return pieces;
        }

        Piece Make(Action<DrawingContext> draw)
        {
            var drawn = new DrawingVisual();
            using (DrawingContext dc = drawn.RenderOpen()) draw(dc);
            var p = new Piece();
            p.Holder.Children.Add(drawn);
            p.Holder.Transform = p.Scale;
            p.Holder.Opacity = 0;
            Place(p, 0, 0);
            _all.Add(p.Holder);
            return p;
        }

        void Place(Piece p, double x, double y)
        {
            p.MoveTo(new Vector(ActualWidth / 2 + x * _radius, ActualHeight / 2 + y * _radius));
        }

        /// <summary>Puts everything where the game has it now.</summary>
        public void Update(double sec)
        {
            if (_spots == null) return;
            for (int n = 1; n <= _spots.Length; n++)
            {
                int turn = 0;
                while (turn < CircleGame.Ahead && _game.Spots[turn].Number != n) turn++;
                if (turn < CircleGame.Ahead) Place(_spots[n - 1], _game.Spots[turn].X, _game.Spots[turn].Y);
                _spots[n - 1].Fade(turn < CircleGame.Ahead ? 1 - 0.35 * turn : 0);
            }
            // The outer ring closes as you get nearer and touches the circle when you arrive, in a few steps.
            CircleGame.Spot next = _game.Spots[0];
            Place(_ring, next.X, next.Y);
            _ring.Resize(1 + 0.15 * Math.Ceiling(8 * Math.Max(0, Math.Min(1, _game.Distance(next) / Math.PI))));

            // Between two frames the pointer moves far, so the trail gets a stop halfway as well.
            for (int step = 1; step <= 2; step++)
            {
                double fromX = _tx[0], fromY = _ty[0];
                for (int i = Trail - 1; i > 0; i--) { _tx[i] = _tx[i - 1]; _ty[i] = _ty[i - 1]; }
                _tx[0] = step == 2 ? _game.X : (fromX + _game.X) / 2;
                _ty[0] = step == 2 ? _game.Y : (fromY + _game.Y) / 2;
            }
            // A hand at rest slides to the middle, where the countdown is.
            bool resting = _game.X * _game.X + _game.Y * _game.Y < 0.1;
            for (int i = 0; i < Trail; i++)
            {
                Place(_trail[i], _tx[i], _ty[i]);
                _trail[i].Fade(resting ? 0 : 0.8 * (Trail - i) / Trail);
            }
            Place(_pointer, _game.X, _game.Y);
            _pointer.Fade(resting ? 0 : 1);

            foreach (Piece p in _hits) Grow(p, sec, 0.6);
            foreach (Piece p in _misses) Grow(p, sec, 0);
        }

        static void Grow(Piece p, double sec, double grow)
        {
            if (double.IsPositiveInfinity(p.Age)) return;
            p.Age += sec;
            double left = Math.Max(0, 1 - p.Age / BurstSec);
            p.Fade(left);
            p.Resize(1 + grow * (1 - left));
            if (left == 0) p.Age = double.PositiveInfinity;
        }

        /// <summary>A ring of blocks around the origin. As thick as its radius, it is a full disc.</summary>
        static Geometry Ring(double radius, double thick, double u)
        {
            var g = new StreamGeometry { FillRule = FillRule.Nonzero };
            int n = (int)Math.Round(radius / u);
            double outer = n * n, hole = Math.Max(0, n - Math.Round(thick / u));
            using (var c = g.Open())
                for (int y = -n; y < n; y++)
                {
                    int from = 0;
                    bool open = false;
                    for (int x = -n; x <= n; x++)
                    {
                        double r = (x + 0.5) * (x + 0.5) + (y + 0.5) * (y + 0.5);
                        bool on = r <= outer && r >= hole * hole;
                        if (on && !open) { from = x; open = true; }
                        if (!on && open) { PixelShape.Add(c, new Rect(from * u, y * u, (x - from) * u, u)); open = false; }
                    }
                }
            g.Freeze();
            return g;
        }

        static void Number(DrawingContext dc, int number, double u)
        {
            Rows(dc, Pixel.Glyphs[(char)('0' + number)], u, Pixel.Paint('w'));
        }

        /// <summary>A letter or picture from Pixels.txt, centred on the origin.</summary>
        static void Rows(DrawingContext dc, string[] rows, double u, Brush ink)
        {
            double left = -rows[0].Length * u / 2, top = -rows.Length * u / 2;
            for (int y = 0; y < rows.Length; y++)
                for (int x = 0; x < rows[y].Length; x++)
                    if (rows[y][x] == '#') dc.DrawRectangle(ink, null, new Rect(left + x * u, top + y * u, u, u));
        }
    }

    /// <summary>The game with its countdown and score around it, filling the screen during a test.</summary>
    public class CircleScreen : Grid
    {
        public readonly CircleGame Game;
        readonly CircleField _field;
        readonly int _duration;
        readonly PixelText _time = Big(10), _combo = Big(3), _points = Big(4);
        readonly TextBlock _hint = new TextBlock { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 28, 0, 0) };
        bool _measuring;

        public CircleScreen(CircleGame game, int duration)
        {
            Game = game;
            _duration = duration;
            Background = Pixel.Paint('k');     // dark in either theme, like the test window behind it
            Children.Add(_field = new CircleField(game));
            _combo.Foreground = Pixel.Paint('g');
            _combo.Margin = new Thickness(0, 24, 0, 0);
            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            middle.Children.Add(_time);
            middle.Children.Add(_combo);
            Children.Add(middle);
            _points.HorizontalAlignment = HorizontalAlignment.Right;
            _points.VerticalAlignment = VerticalAlignment.Top;
            _points.Margin = new Thickness(0, 32, 32, 0);
            Children.Add(_points);
            Children.Add(_hint);
            Children.Add(new TextBlock { Text = "Esc to stop", FontSize = 14, Foreground = Pixel.Paint('t'), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 24) });
        }

        static PixelText Big(double size) { return new PixelText { Size = size, HorizontalAlignment = HorizontalAlignment.Center }; }

        /// <summary>One frame.</summary>
        /// <param name="elapsed">Negative during the countdown, then seconds measured.</param>
        public void Step(double dx, double dy, double sec, double elapsed)
        {
            Game.Move(dx, dy, sec);
            if (!_measuring && elapsed >= 0) { _measuring = true; Game.ResetScore(); }
            _field.Update(sec);
            // Setting a text to what it already is costs nothing.
            _time.Text = Overlay.Countdown(elapsed, _duration);
            _combo.Text = Game.Combo > 1 ? Game.Combo + "x" : " ";
            _points.Text = Analyzer.Num(Game.Points);
            _hint.Text = elapsed < 0 ? "Move the mouse in quick circles to catch the numbers"
                : Math.Abs(Game.Turns) < 0.8 ? "Circle faster" : "Measuring. Keep circling.";
        }
    }
}
