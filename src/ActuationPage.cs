using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MouseMan
{
    /// <summary>The Actuation page: how far the magnetic buttons of a mouse are pressed, as it
    /// happens. For a mouse that does not say, when its buttons go on and off.</summary>
    public partial class MainScreen
    {
        /// <summary>One of the two buttons on the page.</summary>
        class TravelSide
        {
            public string Name;                 // Left or Right, also what its parts on the page start with
            public readonly TravelChart Chart = new TravelChart();
            public ButtonTravel Now;
            public ClickTiming Timing = new ClickTiming();      // as Windows sees it
            public int Deepest, Rate;
            public bool Dirty;
            public string Written = "";         // what the rows say, so they are only rebuilt when that changes
        }

        readonly TravelSide[] _sides = { new TravelSide { Name = "Left" }, new TravelSide { Name = "Right" } };
        TravelReader _reader;                   // asks mice that MouseMan knows
        MouseListener _listener;                // listens to the others, while there is none of those
        bool _travelMoving;
        double _travelDrawn;
        bool _listenOnly;                       // the user has a known mouse but wants to see another
        TravelStatus _travelStatus;
        string _travelId = "";                  // the mouse on the page, as RawInput.DeviceId
        string _tryId;                          // without a depth: the mouse that clicked last, or null
        string _tryName = "";
        readonly int[] _tries = new int[2];     // slow presses in a row, which is what listening needs

        void SetUpActuation()
        {
            foreach (TravelSide s in _sides) Get<Border>(s.Name + "TravelChart").Child = s.Chart;
            Get<Button>("ResetTravel").Click += delegate { ResetTravel(); };
            Get<Button>("OtherMouse").Click += delegate { StopTravel(); _listenOnly = true; StartTravel(); };
            Get<Button>("KnownMouse").Click += delegate { StopTravel(); _listenOnly = false; StartTravel(); };
            Window.StateChanged += delegate
            {
                // Out of sight, so leave the mouse alone.
                if (Window.WindowState == WindowState.Minimized) StopTravel();
                else if (Get<FrameworkElement>("PageActuation").IsVisible) StartTravel();
            };
            Window.Closed += delegate { StopTravel(); };
        }

        void StartTravel()
        {
            if (_travelMoving) return;
            _travelMoving = true;
            CompositionTarget.Rendering += MoveTravelCharts;
            // Nobody was watching the buttons in the meantime.
            _tryId = null;
            _tryName = "";
            ClearTravel();
            if (_listenOnly) { ShowTravelStatus(TravelStatus.NoMouse, null); return; }
            ShowTravelStatus(TravelStatus.Searching, null);
            var r = _reader = new TravelReader(MouseLink.Known);
            r.Changed += (status, link) => Window.Dispatcher.BeginInvoke(new Action(() => { if (_reader == r) TravelChanged(status, link); }));
            r.Sampled += (ms, buttons) => Window.Dispatcher.BeginInvoke(new Action(() => { if (_reader == r) ShowTravel(ms, buttons); }));
            r.Start();
        }

        void StopTravel()
        {
            if (!_travelMoving) return;
            _travelMoving = false;
            CompositionTarget.Rendering -= MoveTravelCharts;
            if (_reader != null) _reader.Stop();
            _reader = null;
            StopListening();
        }

        void TravelChanged(TravelStatus status, MouseLink link)
        {
            // A mouse whose depth was found by listening stays on the page until a known one answers.
            if (status == TravelStatus.Live || _listener == null || _travelId == "") ShowTravelStatus(status, link);
        }

        void StartListening()
        {
            if (_listener != null || !_travelMoving) return;
            _tries[0] = _tries[1] = 0;
            var l = _listener = new MouseListener(MouseLink.ToHear);
            l.Sampled += (ms, link, buttons) => Window.Dispatcher.BeginInvoke(new Action(() => { if (_listener == l) ShowHeard(ms, link, buttons); }));
            l.Start();
        }

        void StopListening()
        {
            if (_listener != null) _listener.Stop();
            _listener = null;
        }

        /// <summary>Depths found by listening, so without anything the mouse said about its settings.</summary>
        public void ShowHeard(double ms, MouseLink link, List<ButtonTravel> buttons)
        {
            // The mouse in use decides which one is shown.
            if (_travelId != link.Id && _tryId != link.Id && _tryId != null) return;
            if (_travelId != link.Id) ShowTravelStatus(TravelStatus.Live, link);
            ShowTravel(ms, buttons);
        }

        void MoveTravelCharts(object sender, EventArgs e)
        {
            // A fast screen asks for 240 pictures a second. The eye is fine with 30.
            double now = MouseTalk.NowMs();
            if (now - _travelDrawn < 30) return;
            _travelDrawn = now;
            MoveTravelCharts(now);
        }

        public void MoveTravelCharts(double nowMs)
        {
            foreach (TravelSide s in _sides)
            {
                s.Chart.MoveTo(nowMs);
                int rate = s.Timing.PerSecond(nowMs);
                if (s.Dirty || s.Timing.Down || rate != s.Rate) { s.Rate = rate; ShowSide(s, nowMs); }
                s.Dirty = false;
            }
        }

        void ResetTravel()
        {
            foreach (TravelSide s in _sides)
            {
                s.Timing.Reset();
                s.Deepest = 0;
                s.Dirty = true;
            }
        }

        void ClearTravel()
        {
            foreach (TravelSide s in _sides)
            {
                s.Now = null;
                s.Timing = new ClickTiming();
                s.Deepest = 0;
                s.Chart.Clear();
                s.Dirty = true;
            }
        }

        public void ShowTravelStatus(TravelStatus status, MouseLink link)
        {
            _travelStatus = status;
            string name = link == null ? "" : link.Name, title, text;
            switch (status)
            {
                case TravelStatus.Live:
                    title = name;
                    text = "Press a button slowly and watch how deep it goes.";
                    break;
                case TravelStatus.Searching:
                    title = "Looking for your mouse...";
                    text = "";
                    break;
                case TravelStatus.NotMagnetic:
                    title = "No magnetic clicks";
                    text = name + " says its buttons are ordinary switches. They only know on and off, so that is what you see here.";
                    break;
                case TravelStatus.OpticalOnly:
                    title = "No magnetic clicks";
                    text = name + " says its buttons work by light. They only know on and off, so that is what you see here.";
                    break;
                case TravelStatus.Silent:
                    title = "Your mouse is not answering";
                    text = "Found " + name + ", but it does not say how far its buttons are pressed. Turn it on, move it to wake it up, and close its own software if that is open. Until then you see when its buttons go on and off.";
                    break;
                default:
                    title = _listenOnly ? "Another mouse" : "No known magnetic mouse found";
                    text = "Here is what every mouse tells: when a button goes on and off, but not how deep it is. "
                        + (_listenOnly ? "The steps at the bottom may find the depth."
                        : "MouseMan can ask these mice for the depth: Finalmouse Starlight X, Keychron mice with HE in their name, and Logitech PRO X2 Superstrike, by cable or with their own receiver, not by Bluetooth. For any other mouse, try the steps at the bottom.");
                    break;
            }
            bool live = status == TravelStatus.Live, listen = !live && status != TravelStatus.Searching;
            Get<PixelText>("TravelTitle").Text = title;
            var t = Get<TextBlock>("TravelText");
            t.Text = text;
            t.Visibility = text == "" ? Visibility.Collapsed : Visibility.Visible;
            Get<FrameworkElement>("TravelBody").Visibility = live || listen ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("ListenBox").Visibility = listen ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("OtherMouse").Visibility = live && !_listenOnly ? Visibility.Visible : Visibility.Collapsed;
            Get<FrameworkElement>("TravelWho").Visibility = live ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>("TravelLegend").Text = live
                ? "The dashed line is where the button clicks. The dotted area is a press, and each block at the bottom is a click that reached Windows. Mice tell their depth only 10 to 20 times a second, so the peak of a quick click can be missed."
                : "The line is down while the button is pressed. The times are as Windows gets them and can be a few ms off. They can't show whether a button is magnetic: a fast finger on an ordinary switch looks the same as rapid trigger.";
            Get<FrameworkElement>("KnownMouse").Visibility = _listenOnly ? Visibility.Visible : Visibility.Collapsed;
            if (listen) StartListening();
            else if (link != null && link.Driver != null) StopListening();
            if (listen) ShowTries();
            ShowWho();

            string id = live ? link.Id : "";
            if (id == _travelId) return;
            _travelId = id;
            ClearTravel();
        }

        public void ShowTravel(double ms, List<ButtonTravel> buttons)
        {
            foreach (ButtonTravel b in buttons)
            {
                TravelSide s = _sides[b.Right ? 1 : 0];
                s.Now = b;
                if (b.NoDepth == null) s.Deepest = Math.Max(s.Deepest, b.Travel);
                s.Chart.Add(ms, b, s.Timing.Down);
                s.Dirty = true;
            }
        }

        /// <summary>
        /// Real clicks, from Windows. Mice tell their depth only now and then, so a quick click can fall
        /// between two answers. This way it still counts.
        /// </summary>
        public void OnTravelButtons(string id, ushort flags, double ms, string name = "")
        {
            bool live = _travelStatus == TravelStatus.Live;
            for (int i = 0; i < 2; i++)
            {
                TravelSide s = _sides[i];
                bool down = (flags & (1 << (2 * i))) != 0, up = (flags & (2 << (2 * i))) != 0;
                if (!down && !up) continue;
                if (_listener != null)
                {
                    if (down) _listener.Click(id, i == 1, true, ms);
                    if (up) _listener.Click(id, i == 1, false, ms);
                }
                if (!live && down && id != _tryId)
                {
                    // Without a depth, the page is about whichever mouse is in use.
                    _tryId = id;
                    _tryName = name;
                    _tries[0] = _tries[1] = 0;
                    ClearTravel();
                    ShowWho();
                }
                if (id != (live ? _travelId : _tryId)) continue;
                if (down) { s.Timing.Press(ms); s.Chart.Press(ms); }
                if (up && s.Timing.Down)
                {
                    s.Timing.Release(ms);
                    s.Chart.Release(ms);
                    if (!live) { _tries[i] = s.Timing.Last >= DepthFinder.SlowMs ? _tries[i] + 1 : 0; ShowTries(); }
                }
                s.Dirty = true;
            }
        }

        void ShowWho()
        {
            Get<TextBlock>("TravelWho").Text = _tryId == null ? "Click with your mouse to start."
                : "On and off only" + (_tryName == "" ? "" : ": " + _tryName);
        }

        void ShowTries()
        {
            int most = Math.Max(_tries[0], _tries[1]);
            Get<TextBlock>("ListenProgress").Text = most == 0 ? "Listening. No slow presses yet."
                : most <= DepthFinder.PressesWanted ? "Listening. Left " + _tries[0] + " of " + DepthFinder.PressesWanted + ", right " + _tries[1] + " of " + DepthFinder.PressesWanted + "."
                : "Nothing this mouse sends follows your presses yet. Its software may not be showing the depth, or the buttons are ordinary switches. MouseMan can't tell which.";
        }

        static string Time(double ms) { return double.IsNaN(ms) ? "-" : Analyzer.Num(ms) + " ms"; }

        void ShowSide(TravelSide s, double nowMs)
        {
            ButtonTravel b = s.Now;
            bool depth = b != null && b.NoDepth == null;
            ClickTiming t = s.Timing;
            double held = t.Held(nowMs);
            Get<TravelBar>(s.Name + "TravelBar").Show(depth ? b : null, t.Down);
            Get<PixelText>(s.Name + "TravelFigure").Text = depth ? b.Scale.Figure(b.Travel) : double.IsNaN(held) ? "-" : Analyzer.Num(held);
            Get<TextBlock>(s.Name + "TravelUnit").Text = !depth ? (t.Down ? "ms so far" : double.IsNaN(held) ? "no press yet" : "ms, the last press") : b.Scale.Unit + (b.TravelNote == "" ? "" : b.Scale.Unit == "%" ? " " + b.TravelNote : ", " + b.TravelNote);
            Get<PixelText>(s.Name + "TravelState").Text = t.Down ? "Pressed" : "Not pressed";
            s.Chart.OnOff = !depth;
            Get<Border>(s.Name + "TravelChart").Height = depth ? 190 : 100;
            var why = Get<TextBlock>(s.Name + "TravelWhy");
            why.Text = b != null ? b.NoDepth ?? "" : _travelId == "" ? "" : "For the depth, press this button slowly, " + DepthFinder.PressesWanted + " times.";
            why.Visibility = why.Text == "" ? Visibility.Collapsed : Visibility.Visible;

            string now = depth ? string.Join("|", t.Clicks, s.Deepest, b.Actuation, b.ActuationNote, b.Rapid, b.RapidNote)
                : string.Join("|", "on/off", t.Clicks, t.ShortestPress, t.ShortestGap, s.Rate, t.Best);
            if (now == s.Written) return;
            s.Written = now;
            var rows = Get<Panel>(s.Name + "TravelRows");
            rows.Children.Clear();
            if (depth)
            {
                if (b.Actuation > 0) Row(rows, "Clicks at", b.ActuationNote, b.Scale.Text(b.Actuation));
                if (b.Rapid != null) Row(rows, "Rapid trigger", b.RapidNote, b.Rapid);
                Row(rows, "Deepest", "", b.Scale.Text(s.Deepest));
            }
            else
            {
                Row(rows, "Shortest press", "from down to up", Time(t.ShortestPress));
                Row(rows, "Shortest gap", "from up to down again", Time(t.ShortestGap));
                Row(rows, "Clicks per second", "best " + t.Best, s.Rate.ToString());
            }
            Row(rows, "Clicks", "that reached Windows", Analyzer.Num(t.Clicks));
        }
    }

    /// <summary>
    /// A button seen from the side: it fills from the top as it is pressed. The arrows mark where it clicks.
    /// Without a depth it is either full or empty.
    /// </summary>
    public class TravelBar : FrameworkElement
    {
        ButtonTravel _b;                // null while the depth is unknown
        bool _down;

        public TravelBar() { RenderOptions.SetEdgeMode(this, EdgeMode.Aliased); }

        public void Show(ButtonTravel b, bool down)
        {
            if (down == _down && (b == _b || b != null && _b != null && b.Travel == _b.Travel && b.Actuation == _b.Actuation && b.Scale == _b.Scale)) return;
            _b = b;
            _down = down;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size available) { return new Size(72, 176); }

        protected override void OnRender(DrawingContext dc)
        {
            double u = Pixel.Snap(this, 2), side = 5 * u, w = ActualWidth - 2 * side, h = ActualHeight;
            dc.PushTransform(new TranslateTransform(side, 0));
            dc.DrawGeometry(Pixel.Rule, null, PixelShape.Box(w, h, u, new[] { 1 }, 0));
            dc.DrawRectangle(Pixel.Page, null, new Rect(u, u, w - 2 * u, h - 2 * u));
            Func<int, double> y = v => 2 * u + Math.Round((h - 4 * u) * Math.Min(v, _b.Scale.Full) / _b.Scale.Full / u) * u;
            if (_b != null && _b.Travel > 0) dc.DrawRectangle(_down ? Pixel.Lit : Pixel.Mid, null, new Rect(2 * u, 2 * u, w - 4 * u, Math.Max(u, y(_b.Travel) - 2 * u)));
            if (_b == null && _down) dc.DrawRectangle(Pixel.Lit, null, new Rect(2 * u, 2 * u, w - 4 * u, h - 4 * u));
            dc.Pop();
            if (_b == null || _b.Actuation <= 0) return;

            double line = y(_b.Actuation);
            // Light on dark and dark on light, so it shows above and below the fill.
            for (double x = side + 2 * u; x < side + w - 3 * u; x += 4 * u)
                dc.DrawRectangle(_b.Travel >= _b.Actuation ? Pixel.Page : Pixel.Mid, null, new Rect(x, line - u, 2 * u, u));
            for (int i = 0; i < 4; i++)
            {
                dc.DrawRectangle(Pixel.Ink, null, new Rect(i * u, line - u / 2 - (3.5 - i) * u, u, (7 - 2 * i) * u));
                dc.DrawRectangle(Pixel.Ink, null, new Rect(ActualWidth - (i + 1) * u, line - u / 2 - (3.5 - i) * u, u, (7 - 2 * i) * u));
            }
        }
    }

    /// <summary>The depth of a button over the last three seconds. Deeper is lower, as under the finger.
    /// Without a depth, it is only up or down.</summary>
    public class TravelChart : ChartBase
    {
        const double SpanMs = 3000, HoldMs = 400;

        struct Point3 { public double Ms; public int Travel; public bool Down; }
        readonly List<Point3> _points = new List<Point3>();
        class Span { public double From, To = double.MaxValue; }
        readonly List<Span> _presses = new List<Span>();
        double _now;
        ButtonTravel _last;
        Brush _dots;
        bool _idle, _onOff;

        /// <summary>Show only what Windows knows.</summary>
        public bool OnOff
        {
            get { return _onOff; }
            set { if (value != _onOff) _idle = false; _onOff = value; }
        }

        public void Add(double ms, ButtonTravel b, bool down)
        {
            // Some mice say nothing while nothing changes. Then the depth stayed what it was.
            if (_points.Count > 0 && ms - _points[_points.Count - 1].Ms > HoldMs)
                _points.Add(new Point3 { Ms = ms - 1, Travel = _points[_points.Count - 1].Travel, Down = down });
            _points.Add(new Point3 { Ms = ms, Travel = b.Travel, Down = down });
            _last = b;
            _idle = false;
        }

        public void Press(double ms)
        {
            Release(ms);                // in case that was missed
            _presses.Add(new Span { From = ms });
            _idle = false;
        }

        public void Release(double ms)
        {
            if (_presses.Count > 0) _presses[_presses.Count - 1].To = Math.Min(_presses[_presses.Count - 1].To, ms);
        }

        public void Clear()
        {
            _points.Clear();
            _presses.Clear();
            _last = null;
            _idle = false;
        }

        /// <summary>Slides the graph along, so that this moment is at its right edge.</summary>
        public void MoveTo(double nowMs)
        {
            _now = nowMs;
            // One point from before the left edge stays, so the line starts there.
            while (_points.Count > 1 && _points[1].Ms < nowMs - SpanMs) _points.RemoveAt(0);
            _presses.RemoveAll(p => p.To < nowMs - SpanMs);
            if (!_idle) InvalidateVisual();
            _idle = _points.Count == 0 && _presses.Count == 0;
        }

        double X(double ms) { return Math.Round(Left + PlotWidth * (ms - _now + SpanMs) / SpanMs); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, plot = Floor - Top;
            if (w < 150 || h < 60) return;
            if (_onOff) { DrawOnOff(dc, w, h); return; }
            if (_last == null) return;
            TravelScale scale = _last.Scale;
            Func<double, double> y = v => Math.Round(Top + plot * Math.Min(1, v / scale.Full / 1.08));      // a little room under the deepest

            double tick = NiceStep(scale.Full);
            for (double v = 0; v <= scale.Full; v += tick)
            {
                double gy = y(v) + 0.5;
                dc.DrawLine(Grid, new Point(Left, gy), new Point(w - Right, gy));
                var t = Text(scale.Unit.StartsWith("of") ? scale.Figure((int)v) : scale.Text((int)v), Pixel.Mid, 12);
                dc.DrawText(t, new Point(Left - 8 - t.Width, gy - t.Height / 2));
            }
            TimeLabels(dc);
            if (_points.Count == 0) return;

            double line = y(_last.Actuation);
            var area = new StreamGeometry();
            var trace = new StreamGeometry();
            using (var a = area.Open())
            using (var c = trace.Open())
            {
                for (int i = 0; i < _points.Count; i++)
                {
                    Point3 p = _points[i];
                    var at = new Point(X(p.Ms), y(p.Travel));
                    if (i == 0) { c.BeginFigure(at, false, false); continue; }
                    c.LineTo(at, true, false);
                    Point3 b = _points[i - 1];
                    double from = X(b.Ms), to = at.X;
                    if (!p.Down && !b.Down || to <= from) continue;
                    // Between the dashed line and the trace, while Windows holds the button for pressed.
                    a.BeginFigure(new Point(from, line), true, true);
                    a.LineTo(new Point(from, Math.Max(line, y(b.Travel))), false, false);
                    a.LineTo(new Point(to, Math.Max(line, at.Y)), false, false);
                    a.LineTo(new Point(to, line), false, false);
                }
                Point3 end = _points[_points.Count - 1];
                c.LineTo(new Point(X(_now), y(end.Travel)), true, false);
            }
            // What is half out of the three seconds is cut off at the edge.
            dc.PushClip(new RectangleGeometry(new Rect(Left, 0, PlotWidth, h)));
            dc.DrawGeometry(Dots, null, area);
            if (_last.Actuation > 0) Expected(dc, line, "");
            dc.DrawGeometry(null, Data, trace);
            foreach (Span p in _presses) dc.DrawRectangle(Pixel.Lit, null, new Rect(X(p.From) - 3, Floor - 6, 6, 6));
            dc.Pop();
        }

        Brush Dots { get { return _dots ?? (_dots = Pixel.Dots(Pixel.Snap(this, 2), true, Pixel.Mid)); } }

        void TimeLabels(DrawingContext dc)
        {
            for (int s = 3; s >= 0; s--) TimeLabel(dc, s == 0 ? "now" : "-" + s + " s", X(_now - s * 1000));
        }

        void DrawOnOff(DrawingContext dc, double w, double h)
        {
            double off = Top + 6, on = Floor - 12;
            foreach (bool down in new[] { false, true })
            {
                double y = down ? on : off;
                dc.DrawLine(Grid, new Point(Left, y + 0.5), new Point(w - Right, y + 0.5));
                var t = Text(down ? "pressed" : "up", Pixel.Mid, 12);
                dc.DrawText(t, new Point(Left - 8 - t.Width, y - t.Height / 2));
            }
            TimeLabels(dc);

            dc.PushClip(new RectangleGeometry(new Rect(Left, 0, PlotWidth, h)));
            double x = Left;
            foreach (Span p in _presses)
            {
                // A quick click is still one step wide.
                double from = X(p.From), to = Math.Max(from + 2, X(Math.Min(p.To, _now)));
                dc.DrawRectangle(Dots, null, new Rect(from, off, to - from, on - off));
                dc.DrawLine(Data, new Point(x, off), new Point(from, off));
                dc.DrawLine(Data, new Point(from, off), new Point(from, on));
                dc.DrawLine(Data, new Point(from, on), new Point(to, on));
                if (p.To <= _now) dc.DrawLine(Data, new Point(to, on), new Point(to, off));
                x = p.To <= _now ? to : w;
            }
            if (x < w - Right) dc.DrawLine(Data, new Point(x, off), new Point(w - Right, off));
            dc.Pop();
        }
    }
}
