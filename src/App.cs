using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("MouseMan")]
[assembly: AssemblyVersion("1.1.1.0")]

namespace MouseMan
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            var app = new Application();
            Store store = Store.Default();
            Pixel.Dark = store.Dark;
            app.Run(new MainScreen(store).Window);
        }
    }

    public partial class MainScreen
    {
        public readonly Window Window;
        readonly Store _store;
        readonly Chart _rateChart = new Chart(), _gapChart = new Chart();
        readonly ReportChart _lookChart = new ReportChart();
        readonly SpreadChart _spreadChart = new SpreadChart();
        RunData _run;                   // the run on the page
        RunResult _result;
        Moment _look;                   // the stretch in the closer look
        int _zoom = 100;                // how many reports it shows
        readonly DispatcherTimer _live = new DispatcherTimer();

        IntPtr _handle;
        Capture _capture;
        Overlay _overlay;
        int _expected;
        int _duration = 10;
        bool _game = true;              // circles to catch during the test, or a plain dark screen

        // Live rate: what each mouse sent since the last refresh
        class Live { public int Count; public long First, Last; }
        readonly Dictionary<IntPtr, Live> _seen = new Dictionary<IntPtr, Live>();
        IntPtr _liveDevice = new IntPtr(-1);
        string _liveName;
        int _ticks;

        // Buttons and wheel steps. The letters are the parts of the mouse picture in Pixels.txt.
        const int ClicksWanted = 10, StepsWanted = 20;
        static readonly string[] ButtonNames = { "Left", "Right", "Middle", "Back", "Forward" };
        const string ButtonLetters = "LRMBF";
        ButtonStats[] _buttons;
        MouseKeys _keys;
        WheelStats _wheel;
        string _buttonsOf, _wheelOf;    // the mouse they were counted on, or null while there is nothing
        CheckRecord _buttonsSaved, _wheelSaved;
        readonly Dictionary<string, string> _names = new Dictionary<string, string>();  // what was typed as name for each mouse
        List<SavedRun> _runs = new List<SavedRun>();
        Verdict? _polling;
        bool _dirty;
        readonly Mascot _mascot;        // the one that follows the mouse in your hand
        string _held = "";              // its buttons that are down, as letters
        int _wheelLit;                  // refreshes left to keep the wheel lit after a step

        public MainScreen(Store store)
        {
            _store = store;
            Assembly me = Assembly.GetExecutingAssembly();
            using (var r = new StreamReader(me.GetManifestResourceStream("Main.xaml")))
                // The tests are a separate program with the same parts in it, so the name differs there.
                Window = (Window)XamlReader.Parse(r.ReadToEnd().Replace("assembly=MouseMan", "assembly=" + me.GetName().Name));
            Window.Icon = Picture("icon", 4);
            var dark = Get<CheckBox>("DarkMode");
            dark.IsChecked = Pixel.Dark;
            dark.Checked += delegate { SwitchTheme(true); };
            dark.Unchecked += delegate { SwitchTheme(false); };

            Get<Border>("RateChart").Child = _rateChart;
            Get<Border>("GapChart").Child = _gapChart;
            Get<Border>("LookChart").Child = _lookChart;
            Get<Border>("SpreadChart").Child = _spreadChart;
            SetUpReview();
            SetUpActuation();
            foreach (Chart c in new[] { _rateChart, _gapChart })
                c.Picked += (from, to) =>
                {
                    LookAt(from, to);
                    Get<PixelBox>("Look").BringIntoView();
                };
            Options("Zoom", new[] { 50, 100, 500, 2000 }, _zoom, v => Analyzer.Num(v), v => { _zoom = v; LookAt(_look.FocusSec, _look.FocusSec); });
            Get<Button>("Earlier").Click += delegate { MoveLook(-0.8); };
            Get<Button>("Later").Click += delegate { MoveLook(0.8); };

            Options("Expected", new[] { 0, 125, 250, 500, 1000, 2000, 4000, 8000 }, 0,
                v => v == 0 ? "Not sure" : Analyzer.Num(v), v => _expected = v);
            Options("Duration", new[] { 10, 30, 60 }, 10, v => v + " s", v => _duration = v);
            Options("TestScreen", new[] { 1, 0 }, 1, v => v == 1 ? "Circle game" : "Plain", v => _game = v == 1);

            Get<RadioButton>("TabCheckup").Checked += delegate { ShowPage("PageCheckup"); };
            Get<RadioButton>("TabActuation").Checked += delegate { ShowPage("PageActuation"); StartTravel(); };
            Get<RadioButton>("TabHistory").Checked += delegate { RefreshHistory(); ShowPage("PageHistory"); };
            Get<RadioButton>("TabReview").Checked += delegate { ShowPage("PageReview"); RefreshReview(); };
            Get<Button>("Next3").Click += delegate { Get<RadioButton>("TabReview").IsChecked = true; };
            Get<TextBox>("MouseName").TextChanged += delegate
            {
                if (_liveName != null) _names[_liveName] = Get<TextBox>("MouseName").Text.Trim();
            };
            Window.Closing += delegate { SaveChecks(); };
            _mascot = Get<Mascot>("LiveMascot");
            Window.StateChanged += delegate { Mascot.Resting = _capture != null || Window.WindowState == WindowState.Minimized; };
            // A button let go in another program is not reported here.
            Window.Deactivated += delegate { _held = ""; _mascot.Press(""); };
            for (int i = 1; i <= 3; i++)
            {
                int step = i;
                Get<RadioButton>("Step" + i).Checked += delegate { ShowStep(step); };
            }
            Get<Button>("Next1").Click += delegate { GoTo(2); };
            Get<Button>("Next2").Click += delegate { GoTo(3); };
            // Scrolling in the wheel box is the test itself and must not move the page.
            Get<PixelBox>("PadWheel").PreviewMouseWheel += (o, e) => e.Handled = true;
            Get<Button>("Start").Click += delegate { StartTest(); };
            Get<Button>("ResetButtons").Click += delegate { ResetButtons(); RefreshSteps(); };
            Get<Button>("ResetWheel").Click += delegate { ResetWheel(); RefreshSteps(); };
            Get<Button>("OpenFolder").Click += delegate
            {
                Directory.CreateDirectory(_store.Folder);
                Process.Start("explorer.exe", "\"" + _store.Folder + "\"");
            };
            var runs = Get<ListView>("Runs");
            runs.PreviewMouseLeftButtonUp += delegate { OpenSelected(); };
            runs.KeyDown += (o, e) => { if (e.Key == Key.Enter) OpenSelected(); };

            ResetWheel();
            ResetButtons();
            RefreshSteps();
            RefreshHistory();

            Window.SourceInitialized += delegate
            {
                _handle = new WindowInteropHelper(Window).Handle;
                PaintFrame();
                HwndSource.FromHwnd(_handle).AddHook(Hook);
                RawInput.Listen(_handle, false);
            };
            _live.Interval = TimeSpan.FromMilliseconds(100);
            _live.Tick += delegate
            {
                if (_dirty || _wheelLit > 0) RefreshSteps();
                if (++_ticks % 3 == 0) RefreshLive();
            };
            _live.Start();
        }

        void SwitchTheme(bool dark)
        {
            Pixel.Dark = dark;
            PaintFrame();
            try { _store.SaveDark(dark); }
            catch (Exception e)
            {
                // It still works until the app is closed.
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
            }
        }

        /// <summary>The title bar, which Windows draws. Windows 10 knows only light and dark, and ignores the colours.</summary>
        void PaintFrame()
        {
            if (_handle == IntPtr.Zero) return;
            const int Default = -1;
            Color bar = ((SolidColorBrush)Pixel.Bar).Color, ink = ((SolidColorBrush)Pixel.BarInk).Color;
            int night = 1, caption = Pixel.Dark ? Default : ColorRef(bar), text = Pixel.Dark ? Default : ColorRef(ink);
            DwmSetWindowAttribute(_handle, 20, ref night, 4);
            DwmSetWindowAttribute(_handle, 35, ref caption, 4);
            DwmSetWindowAttribute(_handle, 36, ref text, 4);
        }

        static int ColorRef(Color c) { return c.R | c.G << 8 | c.B << 16; }

        T Get<T>(string name) where T : class { return (T)Window.FindName(name); }

        /// <summary>One of our pixel pictures as an image, for the window and program icon.</summary>
        public static BitmapSource Picture(string name, int size)
        {
            var sprite = new Sprite { Picture = name, Size = size };
            sprite.Measure(new Size(1000, 1000));
            sprite.Arrange(new Rect(sprite.DesiredSize));
            // Size is in whole pixels of the picture, whatever the scaling of the screen it is made on.
            string[] rows = Pixel.Sprites[name];
            double dpi = 96 * rows[0].Length * size / sprite.DesiredSize.Width;
            var bmp = new RenderTargetBitmap(rows[0].Length * size, rows.Length * size, dpi, dpi, PixelFormats.Pbgra32);
            bmp.Render(sprite);
            return bmp;
        }

        void Options(string panel, int[] values, int selected, Func<int, string> text, Action<int> pick)
        {
            foreach (int v in values)
            {
                int value = v;
                var rb = new RadioButton
                {
                    Content = text(v),
                    GroupName = panel,
                    Style = (Style)Window.FindResource("Option"),
                    IsChecked = v == selected
                };
                rb.Checked += delegate { pick(value); };
                Get<Panel>(panel).Children.Add(rb);
            }
        }

        public void ShowPage(string page)
        {
            SaveChecks();
            if (page != "PageActuation") StopTravel();
            foreach (string p in new[] { "PageCheckup", "PageActuation", "PageReview", "PageHistory" })
                Get<FrameworkElement>(p).Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
        }

        void GoTo(int step)
        {
            Get<RadioButton>("Step" + step).IsChecked = true;
            Get<ScrollViewer>("StepsScroll").ScrollToTop();
        }

        public void ShowStep(int step)
        {
            SaveChecks();
            for (int i = 1; i <= 3; i++)
                Get<FrameworkElement>("Body" + i).Visibility = i == step ? Visibility.Visible : Visibility.Collapsed;
            RefreshSteps();
        }

        // ---- mouse reports while no test is running ----

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            RawMouse m;
            if (msg != RawInput.WM_INPUT || _capture != null) return IntPtr.Zero;
            if (!RawInput.Read(l, out m)) { OnKey(l); return IntPtr.Zero; }
            long now = Stopwatch.GetTimestamp();

            if (m.X != 0 || m.Y != 0)
            {
                Live s;
                if (!_seen.TryGetValue(m.Device, out s)) _seen[m.Device] = s = new Live();
                if (s.Count == 0) s.First = now;
                s.Last = now;
                s.Count++;
                _mascot.Moved(m.X);
            }
            if (m.ButtonFlags != 0)
            {
                double ms = RawInput.Arrived(now * 1000.0 / Stopwatch.Frequency);
                OnButtons(m, ms);
                Mimic(m);
                if (_travelMoving) OnTravelButtons(RawInput.DeviceId(m.Device), m.ButtonFlags, ms, RawInput.DeviceName(m.Device));
            }
            return IntPtr.Zero;
        }

        /// <summary>Lets the mouse in the side column do what the one in your hand does.</summary>
        void Mimic(RawMouse m)
        {
            for (int i = 0; i < 5; i++)
            {
                string letter = ButtonLetters[i].ToString();
                if ((m.ButtonFlags & (1 << (2 * i))) != 0 && !_held.Contains(letter)) _held += letter;
                if ((m.ButtonFlags & (2 << (2 * i))) != 0) _held = _held.Replace(letter, "");
            }
            _mascot.Press(_held);
            if ((m.ButtonFlags & 0x400) != 0) _mascot.Scroll(m.ButtonData < 0);
        }

        void RefreshLive()
        {
            IntPtr best = IntPtr.Zero;
            Live top = null;
            foreach (var kv in _seen)
                if (top == null || kv.Value.Count > top.Count) { top = kv.Value; best = kv.Key; }
            if (top != null && top.Count >= 10 && top.Last > top.First)
            {
                double hz = (top.Count - 1) * (double)Stopwatch.Frequency / (top.Last - top.First);
                Get<PixelText>("LiveRate").Text = Analyzer.Num(hz) + " Hz";
                if (best != _liveDevice)
                {
                    _liveDevice = best;
                    string name = RawInput.DeviceName(best);
                    Get<TextBlock>("LiveDevice").Text = name;
                    _liveName = null;           // filling in the name is not typing it
                    Get<TextBox>("MouseName").Text = NameFor(name);
                    Get<FrameworkElement>("NameBox").Visibility = Visibility.Visible;
                    _liveName = name;
                }
            }
            _seen.Clear();
        }

        /// <summary>What the user calls this mouse: as typed now, or else as saved last time.</summary>
        string NameFor(string device)
        {
            string typed;
            if (_names.TryGetValue(device, out typed)) return typed;
            SavedRun named = _runs.Find(r => r.Device == device && r.Name != "");
            return named == null ? "" : named.Name;
        }

        // ---- polling test ----

        void StartTest()
        {
            if (_capture != null) return;
            Say(null);
            MONITORINFO mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            GetMonitorInfoW(MonitorFromWindow(_handle, 2), ref mi);

            Get<Button>("Start").IsEnabled = false;
            Mascot.Resting = true;
            var c = _capture = new Capture(mi.rcMonitor, _duration);
            c.Ready += () => Window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_capture != c) return;
                _overlay = new Overlay(c, _duration, mi.rcMonitor, _game);
                _overlay.Show();
            }));
            c.Done += (run, why) => Window.Dispatcher.BeginInvoke(new Action(() => TestDone(run, why)));
            c.Start();
        }

        void TestDone(RunData run, string why)
        {
            _capture = null;
            _held = "";
            _mascot.Press("");
            Mascot.Resting = false;
            CircleGame game = null;
            if (_overlay != null) { game = _overlay.Game; _overlay.Close(); _overlay = null; }
            RawInput.Listen(_handle, false);
            Window.Activate();
            Get<Button>("Start").IsEnabled = true;
            if (run == null) { Say(why); return; }

            run.ExpectedHz = _expected;
            run.Label = Get<TextBox>("RunLabel").Text.Trim();
            run.Name = NameFor(run.Device);
            RunResult r = Analyzer.Analyze(run);
            ShowResult(run, r);
            if (game != null && game.Caught + game.Missed > 0) Say(GameResult(game, r.Verdict));
            if (r.Verdict == Verdict.NotEnough) return;     // nothing worth keeping
            string what = "result";
            try
            {
                string path = _store.Save(run, r);
                what = "picture of the charts";
                SaveCharts(Path.ChangeExtension(path, ".png"));
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Say("The " + what + " could not be saved: " + e.Message);
            }
            RefreshHistory();
        }

        /// <summary>How the game went, in words. Kept apart from the result of the mouse, which it says nothing about.</summary>
        public static string GameResult(CircleGame g, Verdict mouse)
        {
            return "You caught " + Analyzer.Num(g.Caught) + " of " + Analyzer.Num(g.Caught + g.Missed) + " circles, for " + Analyzer.Num(g.Points)
                + " points. Your longest run was " + Analyzer.Num(g.BestCombo) + ". This doesn't count toward the mouse's score."
                // Drawing takes some of the PC's time. On a slow or busy one that could look like a fault of the mouse.
                + (mouse == Verdict.Steady || mouse == Verdict.NotEnough ? "" : " To rule out that the game slowed your PC down, test once more with the plain screen.");
        }

        void Say(string text)
        {
            var m = Get<TextBlock>("Message");
            m.Text = text ?? "";
            m.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        public void ShowResult(RunData run, RunResult r)
        {
            _polling = r.Verdict;
            Get<FrameworkElement>("Result").Visibility = Visibility.Visible;
            RefreshSteps();
            Get<PixelText>("Headline").Text = r.Headline;
            Get<TextBlock>("Detail").Text = r.Detail;
            Get<TextBlock>("RunInfo").Text = (run.Name == "" ? run.Device : run.Name) + ", " + run.When.ToString("d MMM yyyy, HH:mm")
                + (run.Label == "" ? "" : ", " + run.Label);

            var tips = Get<StackPanel>("Tips");
            tips.Children.Clear();
            foreach (string tip in r.Tips)
                tips.Children.Add(new TextBlock { Text = tip, Style = (Style)Window.FindResource("Body"), Margin = new Thickness(0, 0, 0, 6) });

            bool numbers = r.Verdict != Verdict.NotEnough;
            foreach (string part in new[] { "Dials", "Numbers" })
                Get<FrameworkElement>(part).Visibility = numbers ? Visibility.Visible : Visibility.Collapsed;
            if (!numbers) return;

            ShowDials(run, r);

            ShowGraphs(_rateChart, _gapChart, r);

            _run = run;
            _result = r;
            ShowReliability(r);
            ShowWorst();
            // Start at the worst moment: that is the one worth explaining.
            double at = r.Worst.Count > 0 ? MiddleOfWait(r.Worst[0]) : run.DurationSec / 2;
            LookAt(at, at);
        }

        static void ShowGraphs(Chart rate, Chart gap, RunResult r)
        {
            rate.Show(r.BucketRate, r.BucketSec, r.RateHz, "Expected " + Analyzer.Num(r.RateHz) + " Hz", v => Analyzer.Num(v) + " Hz");
            gap.Show(r.BucketMaxGapMs, r.BucketSec, r.SlotUs / 1000, "Expected " + Ms(r.SlotUs / 1000), Ms);
        }

        /// <summary>
        /// Saves every chart of the result on the page as one PNG. They are drawn afresh, so the picture is
        /// the same whatever the size of the window, how far it is scrolled, or the scaling of the screen.
        /// </summary>
        public void SaveCharts(string path)
        {
            const double width = 760, scale = 2;
            Chart rate = new Chart(), gap = new Chart();
            var look = new ReportChart();
            ShowGraphs(rate, gap, _result);
            rate.Mark(_look.FromSec, _look.ToSec);
            gap.Mark(_look.FromSec, _look.ToSec);
            look.Show(_run, _result, _look.FromSec, _look.ToSec);

            var sheet = new StackPanel { Margin = new Thickness(24) };
            sheet.Children.Add(new PixelText { Text = _result.Headline, Size = 3, HorizontalAlignment = HorizontalAlignment.Left });
            sheet.Children.Add(new TextBlock { Text = Get<TextBlock>("Detail").Text, Style = (Style)Window.FindResource("Body"), Margin = new Thickness(0, 16, 0, 0) });
            sheet.Children.Add(new TextBlock { Text = Get<TextBlock>("RunInfo").Text, Style = (Style)Window.FindResource("Note"), Margin = new Thickness(0, 2, 0, 4) });
            AddChart(sheet, rate, 150, "Reports per second", "A steady mouse stays on the dashed line. Gaps are moments you were not moving.");
            AddChart(sheet, gap, 150, "Longest wait between two reports", "Spikes are the moments a report came late or not at all.");
            AddChart(sheet, look, 170, "Closer look: " + Get<TextBlock>("LookWhen").Text,
                "The stretch marked in the graphs above. Each bar is one report, as tall as the wait before it. Bright bars came late. Hollow squares never came.");

            var page = new Border { Background = Window.Background, Child = sheet, UseLayoutRounding = true };
            TextElement.SetForeground(page, Window.Foreground);
            TextElement.SetFontFamily(page, Window.FontFamily);
            TextElement.SetFontSize(page, Window.FontSize);
            VisualTreeHelper.SetRootDpi(page, new DpiScale(scale, scale));
            page.Measure(new Size(width, double.PositiveInfinity));
            page.Arrange(new Rect(0, 0, width, page.DesiredSize.Height));
            page.UpdateLayout();

            var bmp = new RenderTargetBitmap((int)Math.Ceiling(page.ActualWidth * scale), (int)Math.Ceiling(page.ActualHeight * scale),
                96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bmp.Render(page);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(path)) png.Save(f);
        }

        void AddChart(Panel into, FrameworkElement chart, double height, string title, string note)
        {
            chart.Height = height;
            var parts = new StackPanel();
            parts.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            parts.Children.Add(new TextBlock { Text = note, Style = (Style)Window.FindResource("Note"), Margin = new Thickness(0, 0, 0, 8) });
            parts.Children.Add(chart);
            into.Children.Add(new PixelBox { Style = (Style)Window.FindResource("Inset"), Margin = new Thickness(0, 12, 0, 0), Child = parts });
        }

        void ShowDials(RunData run, RunResult r)
        {
            int goal = run.ExpectedHz > 0 ? run.ExpectedHz : r.RateHz;
            Get<PixelGauge>("RateDial").Value = r.AverageHz / goal;
            Get<PixelText>("RateFigure").Text = Analyzer.Num(r.RateHz);
            Get<TextBlock>("RateNote").Text = Analyzer.Num(r.AverageHz) + " reports a second"
                + (run.ExpectedHz > 0 ? ", set to " + Analyzer.Num(run.ExpectedHz) : " on average");
            Get<PixelGauge>("ScoreDial").Value = r.Score / 10;
            Get<PixelText>("ScoreFigure").Text = Analyzer.Ten(r.Score);
            Get<TextBlock>("ScoreNote").Text = r.Score >= 10 ? "Nothing held it back" : "Weakest part: " + r.Weakest.Name.ToLowerInvariant();
            // The mouse goes by the score alone, like the dial beside it.
            Get<Mascot>("Face").Pour(r.Score);

            var parts = Get<Panel>("Parts");
            parts.Children.Clear();
            foreach (Part p in r.Parts) PartRow(parts, p, p == r.Weakest && r.Score < 10);
        }

        /// <summary>A graded part with its bar. Without a figure it was not tested, so it gets no grade.</summary>
        void PartRow(Panel into, Part p, bool bold)
        {
            var row = new Grid { MinHeight = 52 };
            foreach (double w in new[] { 0.0, 140, 86, 60 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var name = new StackPanel { Margin = new Thickness(0, 4, 16, 4) };
            name.Children.Add(new TextBlock { Text = p.Name, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal });
            name.Children.Add(new TextBlock { Text = p.Note, Style = (Style)Window.FindResource("Note") });
            var cells = new FrameworkElement[]
            {
                name,
                new PixelBar { Value = p.Grade / 10 },
                new TextBlock { Text = p.Figure, Style = (Style)Window.FindResource("Note"), HorizontalAlignment = HorizontalAlignment.Right },
                new PixelText { Text = p.Figure == "" ? "-" : Analyzer.Ten(p.Grade), Size = 2, HorizontalAlignment = HorizontalAlignment.Right }
            };
            for (int i = 0; i < cells.Length; i++)
            {
                cells[i].VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(cells[i], i);
                row.Children.Add(cells[i]);
            }
            into.Children.Add(row);
        }

        void ShowReliability(RunResult r)
        {
            var shares = Get<Panel>("Shares");
            shares.Children.Clear();
            int all = r.Counted + r.Lost;
            ShareRow(shares, "On time", r.OnTime, all);
            ShareRow(shares, "Early", r.Early, all);
            ShareRow(shares, "Late", r.Late, all);
            ShareRow(shares, "Never came", r.Lost, all);

            var waits = Get<Panel>("Waits");
            waits.Children.Clear();
            Row(waits, "Typical", "half the reports came within this", Ms(r.TypicalMs));
            Row(waits, "99%", "all but 1 in 100 came within this", Ms(r.P99Ms));
            Row(waits, "99.9%", "all but 1 in 1,000 came within this", Ms(r.P999Ms));
            Row(waits, "Longest", "at " + Sec(r.LongestAtSec, 2), Ms(r.LongestGapMs));
            Row(waits, "Drift", "how far a wait usually is from the expected " + Ms(r.SlotUs / 1000), Ms(r.DriftMs));
            Row(waits, "Clean time", "parts of the test with nothing late or missing", Analyzer.Pct(r.CleanPct));
            Row(waits, "1% low", "the rate during the slowest 1% of waits", Analyzer.Num(r.LowHz) + " Hz");
            if (!double.IsNaN(r.WorstSecondPct))
                Row(waits, "Worst second", "on time from " + Sec(r.WorstSecondAt, 0) + " to " + Sec(r.WorstSecondAt + 1, 0), Analyzer.Pct(r.WorstSecondPct));
            Row(waits, "Missing in a row", r.MostLost == 0 ? "nothing went missing" : "the most at once", Analyzer.Num(r.MostLost));
            Row(waits, "Top speed", "how fast you moved it, in counts per second", Analyzer.Num(r.FastCountsPerSec));

            _spreadChart.Show(Reviewer.SpreadPct(new List<RunResult> { r }), r.SlotUs / 1000);
            Get<TextBlock>("SpreadNote").Text = "One narrow peak at " + Ms(r.SlotUs / 1000) + " is a regular mouse. A second peak at " + Ms(2 * r.SlotUs / 1000) + " means it skips single reports.";
            SpeedRows(Get<Panel>("Speeds"), r.Speeds);
        }

        void ShareRow(Panel into, string label, int count, int all)
        {
            var row = new Grid { MinHeight = 36 };
            foreach (double w in new[] { 128.0, 0, 84, 84 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var parts = new FrameworkElement[]
            {
                new TextBlock { Text = label },
                new PixelBar { Value = all == 0 ? 0 : (double)count / all },
                new TextBlock { Text = Analyzer.Num(count), Style = (Style)Window.FindResource("Note"), HorizontalAlignment = HorizontalAlignment.Right },
                new PixelText { Text = Analyzer.Share(count, all), Size = 2, HorizontalAlignment = HorizontalAlignment.Right }
            };
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(parts[i], i);
                row.Children.Add(parts[i]);
            }
            into.Children.Add(row);
        }

        double MiddleOfWait(int i) { return (_run.T[i] + _run.T[i - 1]) / 2e6; }

        void ShowWorst()
        {
            var worst = Get<Panel>("Worst");
            worst.Children.Clear();
            Get<TextBlock>("WorstTitle").Text = _result.Worst.Count == 0 ? "No report came late in this test." : "Longest waits in this test";
            foreach (int i in _result.Worst)
            {
                double middle = MiddleOfWait(i);
                var b = new Button
                {
                    Content = Ms((_run.T[i] - _run.T[i - 1]) / 1000) + " at " + Sec(_run.T[i] / 1e6, 2),
                    Style = (Style)Window.FindResource("Plain"),
                    Margin = new Thickness(0, 0, 8, 8)
                };
                b.Click += delegate { LookAt(middle, middle); };
                worst.Children.Add(b);
            }
        }

        void MoveLook(double lengths)
        {
            double length = Analyzer.MomentSec(_result, _zoom);
            ShowLook(Analyzer.Look(_run, _result, (_look.FromSec + _look.ToSec - length) / 2 + lengths * length, length));
        }

        /// <summary>Centres the closer look on the longest wait between two times.</summary>
        void LookAt(double fromSec, double toSec)
        {
            ShowLook(Analyzer.Around(_run, _result, fromSec, toSec, _zoom));
        }

        public void ShowLook(Moment m)
        {
            _look = m;
            _rateChart.Mark(m.FromSec, m.ToSec);
            _gapChart.Mark(m.FromSec, m.ToSec);
            _lookChart.Show(_run, _result, m.FromSec, m.ToSec);
            Get<TextBlock>("LookWhen").Text = Sec(m.FromSec, 3) + " to " + Sec(m.ToSec, 3) + ", " + Ms((m.ToSec - m.FromSec) * 1000) + " of the test"
                + (m.ToSec - m.FromSec > 1.01 * Analyzer.MomentSec(_result, _zoom) ? ", widened to fit the whole wait" : "");
            Get<Button>("Earlier").IsEnabled = m.FromSec > 0;
            Get<Button>("Later").IsEnabled = m.ToSec < _run.DurationSec - 1e-6;

            var rows = Get<Panel>("LookRows");
            rows.Children.Clear();
            Row(rows, "Reports", m.Lost == 0 ? "none missing" : Analyzer.Num(m.Lost) + " never came", Analyzer.Num(m.Reports));
            Row(rows, "Late", m.Early == 0 ? "" : Analyzer.Num(m.Early) + " more came early, bunched together", Analyzer.Num(m.Late));
            Row(rows, "Typical wait", "shortest " + Ms(m.ShortestMs) + ", longest " + Ms(m.LongestMs), Ms(m.TypicalMs));
            Row(rows, "Mouse speed", "in counts per second", Analyzer.Num(m.CountsPerSec));
        }

        static string Sec(double sec, int digits) { return sec.ToString("F" + digits, CultureInfo.InvariantCulture) + " s"; }

        static string Ms(double ms)
        {
            return ms.ToString(ms >= 100 ? "0" : ms >= 10 ? "0.#" : ms >= 1 ? "0.##" : "0.###", CultureInfo.InvariantCulture) + " ms";
        }

        /// <summary>A line of a list: what it is, a remark, and the figure on the right.</summary>
        void Row(Panel into, string label, string note, string value)
        {
            var row = new Grid { MinHeight = 40 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var parts = new FrameworkElement[]
            {
                new TextBlock { Text = label },
                new TextBlock { Text = note, Style = (Style)Window.FindResource("Note"), Margin = new Thickness(0, 0, 12, 0) },
                new PixelText { Text = value, Size = 2 }
            };
            for (int i = 0; i < 3; i++)
            {
                parts[i].VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(parts[i], i);
                row.Children.Add(parts[i]);
            }
            into.Children.Add(row);
        }

        // ---- buttons, wheel and progress ----

        void ResetWheel()
        {
            SaveChecks();
            _wheel = new WheelStats();
            _wheelOf = null;
            _wheelSaved = null;
        }

        /// <summary>
        /// Keeps the button and wheel counts for the review, once a check is complete or found a fault.
        /// Runs whenever the user moves on. A check that went on after it was saved replaces its own file.
        /// </summary>
        public void SaveChecks()
        {
            if (_buttonsOf != null)
            {
                int wanted = 0;
                bool fault = false;
                var lines = new List<CheckLine>();
                for (int i = 0; i < 5; i++)
                {
                    ButtonStats b = _buttons[i];
                    if (i < 3) wanted += Math.Min(b.Presses, ClicksWanted);
                    fault |= b.Bounces > 0;
                    if (b.Presses > 0) lines.Add(new CheckLine { Part = ButtonNames[i], Count = b.Presses, Faults = b.Bounces, HoldMs = b.TypicalHoldMs });
                }
                if (fault || wanted == 3 * ClicksWanted) _buttonsSaved = SaveCheck(_buttonsSaved, "buttons", _buttonsOf, lines);
            }
            if (_wheelOf != null)
            {
                bool done = _wheel.Up >= StepsWanted && _wheel.Down >= StepsWanted;
                var line = new CheckLine { Part = "Wheel", Count = _wheel.Up + _wheel.Down, Faults = _wheel.Jumps };
                if (done || _wheel.Jumps > 0) _wheelSaved = SaveCheck(_wheelSaved, "wheel", _wheelOf, new List<CheckLine> { line });
            }
        }

        CheckRecord SaveCheck(CheckRecord saved, string kind, string device, List<CheckLine> lines)
        {
            int count = 0, before = 0;
            foreach (CheckLine l in lines) count += l.Count;
            if (saved != null) foreach (CheckLine l in saved.Lines) before += l.Count;
            if (count == before) return saved;
            CheckRecord c = saved ?? new CheckRecord { Kind = kind, Device = device };
            c.Name = NameFor(device);
            c.Lines = lines;
            try { _store.SaveCheck(c); }
            catch (Exception e)
            {
                if (!(e is IOException || e is UnauthorizedAccessException)) throw;
                Say("The " + kind + " check could not be saved: " + e.Message);
                return saved;
            }
            return c;
        }

        void ResetButtons()
        {
            SaveChecks();
            _buttonsOf = null;
            _buttonsSaved = null;
            _buttons = new ButtonStats[5];
            for (int i = 0; i < 5; i++) _buttons[i] = new ButtonStats();
            _keys = new MouseKeys();
        }

        /// <summary>Counts keys that come from the mouse itself. Keys from a real keyboard are ignored.</summary>
        void OnKey(IntPtr input)
        {
            IntPtr device;
            int code;
            bool media, down;
            if (!Get<PixelBox>("PadButtons").IsMouseOver || !RawInput.ReadKey(input, out device, out code, out media, out down)) return;
            string id = RawInput.DeviceId(device);
            if (id == "" || id != RawInput.DeviceId(_liveDevice)) return;
            _keys.Key(code, media, down);
            _dirty = true;
        }

        public void OnButtons(RawMouse m, double ms)
        {
            // Not over the box while it is hidden, so these also tell which step is open.
            bool clicks = Get<PixelBox>("PadButtons").IsMouseOver, scrolls = Get<PixelBox>("PadWheel").IsMouseOver;
            Count(RawInput.DeviceName(m.Device), m, ms, clicks, scrolls);
        }

        /// <summary>Counts what one report says about the buttons and the wheel. Another mouse starts a new count.</summary>
        public void Count(string device, RawMouse m, double ms, bool clicks, bool scrolls)
        {
            if (clicks && (m.ButtonFlags & 0x155) != 0 && _buttonsOf != device)
            {
                if (_buttonsOf != null) ResetButtons();
                _buttonsOf = device;
            }
            if (scrolls && (m.ButtonFlags & 0x400) != 0 && _wheelOf != device)
            {
                if (_wheelOf != null) ResetWheel();
                _wheelOf = device;
            }
            for (int i = 0; i < 5; i++)
            {
                // Each button has a "pressed" bit followed by a "released" bit.
                if ((m.ButtonFlags & (1 << (2 * i))) != 0 && clicks) { _buttons[i].Press(ms); _dirty = true; }
                if ((m.ButtonFlags & (2 << (2 * i))) != 0 && _buttons[i].Down) { _buttons[i].Release(ms); _dirty = true; }
            }
            if ((m.ButtonFlags & 0x400) != 0 && scrolls)
            {
                _wheel.Step(m.ButtonData, ms);
                _wheelLit = 2;
                _dirty = true;
            }
        }

        /// <summary>Puts made-up numbers on the page, for the pictures the tests draw.</summary>
        public void ShowCounts(ButtonStats[] buttons, MouseKeys keys, WheelStats wheel)
        {
            _buttons = buttons;
            _keys = keys;
            _wheel = wheel;
            RefreshSteps();
        }

        void RefreshSteps()
        {
            _dirty = false;
            if (_wheelLit > 0) _wheelLit--;

            // Buttons
            string pressed = "", tested = "", bad = "";
            int clicks = 0, wanted = 0;
            var rows = Get<Panel>("ButtonRows");
            rows.Children.Clear();
            for (int i = 0; i < 5; i++)
            {
                ButtonStats b = _buttons[i];
                clicks += b.Presses;
                if (i < 3) wanted += Math.Min(b.Presses, ClicksWanted);     // side buttons are optional
                if (b.Down) pressed += ButtonLetters[i];
                if (b.Presses > 0) tested += ButtonLetters[i];
                if (b.Bounces > 0) bad += (bad == "" ? "" : ", ") + ButtonNames[i].ToLowerInvariant();
                Row(rows, ButtonNames[i], b.Presses == 0 ? "not pressed yet" : b.Bounces == 0 ? "no false clicks"
                    : b.Bounces + (b.Bounces == 1 ? " false click" : " false clicks"), Analyzer.Num(b.Presses));
            }
            if (_keys.Presses > 0) Row(rows, "Set to a key", "sent " + _keys.Last, Analyzer.Num(_keys.Presses));
            Get<Sprite>("ButtonArt").Light(pressed, tested);
            var hint = Get<TextBlock>("ButtonHint");
            bool back = _buttons[3].Presses > 0, forward = _buttons[4].Presses > 0;
            hint.Text = _keys.Presses > 0
                ? "One of your buttons sends " + _keys.Last + " instead of a mouse click. The button works. To change what it does, use your mouse's own software."
                : back != forward
                ? "Pressed " + (back ? "Forward" : "Back") + " and nothing counted? Then nothing from it reached Windows. It may be set to change something inside the mouse, like DPI, or its switch may be broken."
                : "";
            hint.Visibility = hint.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            bool buttonsDone = wanted == 3 * ClicksWanted;
            if (bad != "")
                Verdicts("Button", "Possible double-click fault: " + bad, "A new press came less than " + ButtonStats.BounceMs
                    + " ms after letting go. Fingers are rarely that quick, so the switch is probably wearing out.");
            else if (clicks + _keys.Presses == 0)
                Verdicts("Button", "", "This looks for clicks you did not make.");
            else
                Verdicts("Button", buttonsDone ? "No faults found" : "No faults so far",
                    "Worn switches often misbehave only now and then, so more clicks make this more certain.");

            // Wheel
            int steps = _wheel.Up + _wheel.Down;
            var wheel = Get<Panel>("WheelRows");
            wheel.Children.Clear();
            Row(wheel, "Down", "", Analyzer.Num(_wheel.Down));
            Row(wheel, "Up", "", Analyzer.Num(_wheel.Up));
            Row(wheel, "Wrong way", "against your scrolling", Analyzer.Num(_wheel.Jumps));
            Get<Sprite>("WheelArt").Light(_wheelLit > 0 ? "M" : "", steps > 0 ? "M" : "");
            int scrolled = Math.Min(_wheel.Up, StepsWanted) + Math.Min(_wheel.Down, StepsWanted);
            bool wheelDone = scrolled == 2 * StepsWanted;
            if (_wheel.Jumps > 0)
                Verdicts("Wheel", "The wheel jumped the wrong way", "Single steps went against the direction you scrolled. Dust or a worn wheel sensor often causes this.");
            else if (steps == 0)
                Verdicts("Wheel", "", "This looks for steps that go against the direction you scroll.");
            else
                Verdicts("Wheel", wheelDone ? "No faults found" : "No faults so far", "Every step went the way you scrolled.");

            // Step markers
            string mark = null, status = "Not tested";
            switch (_polling)
            {
                case Verdict.Steady: case Verdict.Good: mark = "check"; status = _polling.ToString(); break;
                case Verdict.Uneven: mark = "warn"; status = "Uneven"; break;
                case Verdict.Unreliable: mark = "cross"; status = "Unreliable"; break;
                case Verdict.NotEnough: mark = "retry"; status = "Try again"; break;
            }
            Mark(1, mark, status);
            Mark(2, bad != "" ? "warn" : buttonsDone ? "check" : null, bad != "" ? "Possible fault" : buttonsDone ? "No faults" : clicks > 0 ? "Testing" : "Not tested");
            Mark(3, _wheel.Jumps > 0 ? "warn" : wheelDone ? "check" : null, _wheel.Jumps > 0 ? "Possible fault" : wheelDone ? "No faults" : steps > 0 ? "Testing" : "Not tested");

            // Side column
            bool polled = _polling != null && _polling != Verdict.NotEnough;
            var progress = Get<Panel>("Progress");
            progress.Children.Clear();
            Progress(progress, "Polling", polled ? 1 : 0, 1, polled ? "Done" : "To do");
            Progress(progress, "Buttons", wanted, 3 * ClicksWanted, wanted + " / " + 3 * ClicksWanted + " clicks");
            Progress(progress, "Wheel", scrolled, 2 * StepsWanted, scrolled + " / " + 2 * StepsWanted + " steps");
        }

        void Verdicts(string which, string title, string text)
        {
            var t = Get<TextBlock>(which + "Verdict");
            t.Text = title;
            t.Visibility = title == "" ? Visibility.Collapsed : Visibility.Visible;
            Get<TextBlock>(which + "Detail").Text = text;
        }

        /// <summary>The circle in front of a step: its number, or a sign once there is a result.</summary>
        void Mark(int step, string sign, string status)
        {
            var header = Get<RadioButton>("Step" + step);
            header.Content = status;
            bool open = header.IsChecked == true, good = sign == "check";
            var box = Get<PixelBox>("Mark" + step);
            box.Stroke = good ? Pixel.Lit : open || sign != null ? Pixel.Ink : Pixel.Rule;
            box.Fill = good ? Pixel.Lit : Pixel.Page;
            Brush ink = good ? Pixel.Page : open || sign != null ? Pixel.Ink : Pixel.Mid;
            FrameworkElement inside = sign != null
                ? (FrameworkElement)new Sprite { Picture = sign, Size = 2, Foreground = ink }
                : new PixelText { Text = step.ToString(), Size = 2, Foreground = ink };
            inside.HorizontalAlignment = HorizontalAlignment.Center;
            inside.VerticalAlignment = VerticalAlignment.Center;
            box.Child = inside;
        }

        void Progress(Panel into, string label, int done, int of, string text)
        {
            var line = new DockPanel { Margin = new Thickness(0, 12, 0, 6) };
            var right = new TextBlock { Text = text, Style = (Style)Window.FindResource("Note") };
            DockPanel.SetDock(right, Dock.Right);
            line.Children.Add(right);
            line.Children.Add(new TextBlock { Text = label, FontSize = 14 });
            into.Children.Add(line);
            into.Children.Add(new PixelBar { Value = (double)done / of });
        }

        // ---- history ----

        public void RefreshHistory()
        {
            List<SavedRun> runs;
            try { runs = _store.List(); }
            catch (UnauthorizedAccessException) { runs = new List<SavedRun>(); }
            _runs = runs;
            Get<ListView>("Runs").ItemsSource = runs;
            Get<ListView>("Runs").Visibility = runs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("HistoryEmpty").Visibility = runs.Count > 0 ? Visibility.Collapsed : Visibility.Visible;

            var recent = Get<Panel>("Recent");
            recent.Children.Clear();
            var note = (Style)Window.FindResource("Note");
            if (runs.Count == 0) recent.Children.Add(new TextBlock { Text = "Your polling tests will be listed here.", Style = note });
            for (int i = 0; i < runs.Count && i < 3; i++)
            {
                string verdict = runs[i].Verdict.ToLowerInvariant();
                var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                lines.Children.Add(new TextBlock { Text = runs[i].Rate + ", " + verdict, FontSize = 14 });
                lines.Children.Add(new TextBlock { Text = runs[i].WhenText, Style = note });
                var line = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
                if (Pixel.Sprites.ContainsKey("cap-" + verdict))
                    line.Children.Add(new Sprite { Picture = "cap-" + verdict, Size = 2, Fades = true, Margin = new Thickness(0, 0, 12, 0) });
                line.Children.Add(lines);
                recent.Children.Add(line);
            }

            Get<TextBlock>("HistoryNote").Text = "Click a run to open it. Each one is a CSV file and a picture of its charts in " + _store.Folder;
        }

        void OpenSelected()
        {
            var saved = Get<ListView>("Runs").SelectedItem as SavedRun;
            if (saved == null) return;
            try
            {
                RunData run = Store.Load(saved.Path);
                Say(null);
                ShowResult(run, Analyzer.Analyze(run));
            }
            catch (Exception e)
            {
                if (!(e is IOException || e is FormatException || e is OverflowException || e is KeyNotFoundException)) throw;
                Say("That run could not be opened: " + e.Message);
            }
            Get<RadioButton>("TabCheckup").IsChecked = true;
            GoTo(1);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MONITORINFO { public int cbSize; public RECT rcMonitor, rcWork; public uint dwFlags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFO info);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    }

    /// <summary>What is shown on top of the dark test window: a countdown, or the circle game. Never takes the focus.</summary>
    class Overlay : Window
    {
        readonly DispatcherTimer _timer = new DispatcherTimer();
        /// <summary>The game being played, or null.</summary>
        public readonly CircleGame Game;

        public Overlay(Capture capture, int duration, RECT monitor, bool play)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            Cursor = Cursors.None;
            Background = Pixel.Paint('k');     // dark in either theme, like the test window behind it
            Foreground = Pixel.Paint('w');
            FontFamily = new FontFamily("Segoe UI");
            if (play) Game = ShowGame(capture, duration);
            else ShowCountdown(capture, duration);

            SourceInitialized += delegate
            {
                IntPtr h = new WindowInteropHelper(this).Handle;
                const int ExStyle = -20, NoActivate = 0x08000000, ToolWindow = 0x80;
                SetWindowLongW(h, ExStyle, GetWindowLongW(h, ExStyle) | NoActivate | ToolWindow);
                // Twice: the first move can land on a monitor with another scale, which resizes it.
                for (int i = 0; i < 2; i++)
                    if (play) Fill(h, monitor); else Center(h, monitor);
            };
        }

        public static string Countdown(double elapsed, int duration)
        {
            return Math.Max(0, Math.Ceiling(elapsed < 0 ? -elapsed : duration - elapsed)).ToString("0");
        }

        void ShowCountdown(Capture capture, int duration)
        {
            Width = 560;
            Height = 220;
            var big = new PixelText { Size = 10, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 24) };
            var small = new TextBlock { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Center };
            var esc = new TextBlock { Text = "Esc to stop", FontSize = 14, Foreground = Pixel.Paint('t'), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 16, 0, 0) };
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            stack.Children.Add(big);
            stack.Children.Add(small);
            stack.Children.Add(esc);
            Content = stack;

            Action update = () =>
            {
                double e = capture.Elapsed;
                // Only changes once a second: drawing is work the measurement should not compete with.
                big.Text = Countdown(e, duration);
                small.Text = e < 0 ? "Start moving the mouse in quick circles" : "Measuring. Keep circling.";
            };
            update();
            _timer.Interval = TimeSpan.FromMilliseconds(100);
            _timer.Tick += delegate { update(); };
            _timer.Start();
            Closed += delegate { _timer.Stop(); };
        }

        CircleGame ShowGame(Capture capture, int duration)
        {
            var screen = new CircleScreen(new CircleGame(Environment.TickCount), duration);
            Content = screen;
            long lastX, lastY;
            capture.Moved(out lastX, out lastY);
            double last = capture.Elapsed;
            EventHandler frame = delegate
            {
                double now = capture.Elapsed;
                if (now - last < 0.0095) return;    // 60 to 100 frames a second will do, whatever the screen can show
                long x, y;
                capture.Moved(out x, out y);
                screen.Step(x - lastX, y - lastY, now - last, now);
                lastX = x;
                lastY = y;
                last = now;
            };
            CompositionTarget.Rendering += frame;
            Closed += delegate { CompositionTarget.Rendering -= frame; };
            return screen.Game;
        }

        /// <summary>
        /// Covers the monitor except for the bottom edge. The hidden pointer is held there, over the window
        /// below, which is as dark as this one.
        /// </summary>
        static void Fill(IntPtr h, RECT m)
        {
            SetWindowPos(h, new IntPtr(-1), m.Left, m.Top, m.Right - m.Left, m.Bottom - m.Top - 4, 0x10);
        }

        static void Center(IntPtr h, RECT m)
        {
            RECT r;
            GetWindowRect(h, out r);
            int x = (m.Left + m.Right - (r.Right - r.Left)) / 2, y = (m.Top + m.Bottom - (r.Bottom - r.Top)) / 2;
            SetWindowPos(h, new IntPtr(-1), x, y, 0, 0, 0x1 | 0x10);    // keep size, don't activate
        }

        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    }
}
