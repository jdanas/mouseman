using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MouseMan
{
    /// <summary>Feeds made-up mice with known faults through the analysis and checks what it says.</summary>
    static partial class Tests
    {
        static int _failed, _passed;

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--render") return Render.Pages(args[1]);
            if (args.Length == 2 && args[0] == "--render-dark") { Pixel.Dark = true; return Render.Pages(args[1]); }
            if (args.Length == 3 && args[0] == "--render") return Render.Run(args[1], args[2]);
            if (args.Length == 3 && args[0] == "--review") return Render.ReviewOf(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--icon") return Render.Icon(args[1]);
            if (args.Length == 2 && args[0] == "--poster") return Poster.Draw(args[1]);

            Polling();
            Switches();
            Saving();
            OldFiles();
            Clicking();
            Reviews();
            Travel();
            Looks();
            Circles();
            Damaged();
            Countries();
            Limits();
            ReviewPages();
            Console.WriteLine();
            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        static void Check(string what, bool ok, string got)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what + (ok ? "" : "   got: " + got));
        }

        static Color Colour(Brush b) { return ((SolidColorBrush)b).Color; }

        /// <summary>The two themes, and the mouse that moves.</summary>
        static void Looks()
        {
            Console.WriteLine();
            Console.WriteLine("Looks");
            string dir = Path.Combine(Path.GetTempPath(), "MouseManLooks" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Store(dir);
                Check("a new user gets Cherry Classic", !store.Dark && !Pixel.Dark, store.Dark.ToString());
                var m = new MainScreen(store);
                Color day = Colour(m.Window.Background);
                var ink = Colour(m.Window.Foreground);
                Pixel.Dark = true;
                Check("dark mode recolours a page that is already open", day == Color.FromRgb(0xFF, 0xF0, 0xD4) && Colour(m.Window.Background) == Color.FromRgb(0x0C, 0x0C, 0x0C)
                    && Colour(m.Window.Foreground) != ink, day + " " + Colour(m.Window.Background));
                Pixel.Dark = false;
                Check("and back", Colour(m.Window.Background) == day, Colour(m.Window.Background).ToString());
                var box = (System.Windows.Controls.CheckBox)m.Window.FindName("DarkMode");
                box.IsChecked = true;
                Check("the switch turns dark mode on, and the choice is kept", Pixel.Dark && new Store(dir).Dark, Pixel.Dark + " " + new Store(dir).Dark);
                box.IsChecked = false;
                Check("and off again", !Pixel.Dark && !new Store(dir).Dark, Pixel.Dark + " " + new Store(dir).Dark);
                Check("the history skips the settings", store.List().Count == 0, store.List().Count.ToString());
            }
            finally
            {
                Pixel.Dark = false;
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }

            var mouse = new Mascot();
            mouse.Pour(9.6);
            double full = mouse.Level;
            Check("a steady mouse is fully charged", mouse.Mood == Verdict.Steady && full > 0.85, mouse.Mood + " " + full);
            mouse.Pour(2);
            Check("an unreliable one is nearly drained", mouse.Mood == Verdict.Unreliable && mouse.Level < full / 3, mouse.Mood + " " + mouse.Level);
            for (int i = 0; i < 400; i++) mouse.Tick();
            Check("a mouse that shows a score stays awake", !mouse.Asleep, "asleep");
            mouse.Moved(5);
            Check("a mouse that is moved is awake", !mouse.Asleep, "asleep");
            for (int i = 0; i < 400; i++) mouse.Tick();
            Check("left alone it falls asleep", mouse.Asleep, "awake");
            mouse.Press("L");
            Check("a click wakes it", !mouse.Asleep, "asleep");
            Check("it is in colour in Cherry Classic", Coloured(mouse) > 0, "grey");
            Pixel.Dark = true;
            Check("and black, grey and white in dark mode", Coloured(mouse) == 0, Coloured(mouse) + " coloured pixels");
            int doors = 0;
            foreach (string door in new[] { "steady", "good", "uneven", "unreliable" }) doors += Coloured(new Sprite { Picture = "door-" + door, Fades = true });
            Check("so are the vault doors", doors == 0, doors + " coloured pixels");
            foreach (int size in new[] { 16, 24, 32 })
                Check("the program icon of " + size + " keeps its colours", Coloured(new Sprite { Picture = "icon-" + size }) > 0, "grey");
            Pixel.Dark = false;
        }

        /// <summary>How many pixels of a drawing are not a shade of grey.</summary>
        static int Coloured(FrameworkElement what)
        {
            what.Measure(new Size(500, 500));
            what.Arrange(new Rect(what.DesiredSize));
            what.UpdateLayout();
            var bmp = new RenderTargetBitmap((int)what.ActualWidth, (int)what.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(what);
            var px = new byte[bmp.PixelWidth * bmp.PixelHeight * 4];
            bmp.CopyPixels(px, bmp.PixelWidth * 4, 0);
            int n = 0;
            for (int i = 0; i < px.Length; i += 4) if (px[i] != px[i + 1] || px[i] != px[i + 2]) n++;
            return n;
        }

        // ---- made-up mice ----

        public class Fake
        {
            public double Hz = 1000, Seconds = 10, JitterUs = 20, Counts = 10;
            public Func<int, double, bool> Drop = (i, us) => false;     // report never arrives
            public Func<double, double> Hold = us => us;                // report arrives later
            public Func<double, double> Speed = us => 1;                // 1 = full speed
            public int Expected;

            public RunData Make()
            {
                var rnd = new Random(42);
                var t = new List<double>();
                var dx = new List<int>();
                double slot = 1e6 / Hz, last = 0, carry = 0;
                for (int i = 0; i * slot < Seconds * 1e6; i++)
                {
                    double us = i * slot;
                    carry += Counts * Speed(us);
                    int move = (int)carry;
                    if (move == 0) continue;        // nothing moved, nothing to send
                    carry -= move;
                    if (Drop(i, us)) continue;
                    double at = Hold(us) + rnd.NextDouble() * JitterUs;
                    if (at <= last) at = last + 5;  // held reports are handed over back to back
                    if (at >= Seconds * 1e6) break;
                    last = at;
                    t.Add(at);
                    dx.Add(move);
                }
                return new RunData { Device = "Fake", DurationSec = Seconds, ExpectedHz = Expected, T = t.ToArray(), Dx = dx.ToArray(), Dy = new int[t.Count] };
            }
        }

        static string Show(RunResult r)
        {
            return r.Verdict + ", " + r.RateHz + " Hz, delivered " + r.DeliveredPct.ToString("0.00") + ", on time " + r.OnTimePct.ToString("0.00")
                + ", lost " + r.Lost + ", delayed " + r.Delayed + ", freezes " + r.Freezes + ", longest " + r.LongestGapMs.ToString("0.00")
                + ", moving " + r.MovingSec.ToString("0.0") + (r.TooSlow ? ", too slow" : "");
        }

        static void Expect(string what, Fake f, Func<RunResult, bool> ok)
        {
            RunResult r = Analyzer.Analyze(f.Make());
            Check(what, ok(r), Show(r));
        }

        // ---- the circle game ----

        /// <summary>Plays the game with a hand that draws circles, 60 frames a second.</summary>
        static CircleGame Play(double turnsPerSec, double counts, double seconds, Func<double, double> drift = null, Func<double, double> way = null, double fps = 60)
        {
            var g = new CircleGame(5);
            Hand(g, turnsPerSec, counts, seconds, drift, way, fps);
            return g;
        }

        public static void Hand(CircleGame g, double turnsPerSec, double counts, double seconds, Func<double, double> drift = null, Func<double, double> way = null, double fps = 60, Action<double, double> step = null)
        {
            double angle = 0, x = counts, y = 0;
            for (int i = 1; i <= seconds * fps; i++)
            {
                double t = i / fps;
                angle += turnsPerSec * 2 * Math.PI / fps * (way == null ? 1 : way(t));
                double nx = counts * Math.Cos(angle) + (drift == null ? 0 : drift(t)), ny = counts * Math.Sin(angle);
                double dx = Math.Round(nx) - Math.Round(x), dy = Math.Round(ny) - Math.Round(y);
                if (step == null) g.Move(dx, dy, 1 / fps); else step(dx, dy);
                x = nx;
                y = ny;
            }
        }

        static void Circles()
        {
            Console.WriteLine("Circle game");
            Func<CircleGame, string> show = g => g.Caught + " caught, " + g.Missed + " missed, best " + g.BestCombo + ", " + g.Points + " points, " + g.Turns.ToString("0.00") + " turns a second";
            // Hands and mice differ: small and large circles, slow and quick ones, 400 to 6,400 DPI.
            foreach (double turns in new[] { 1.0, 2, 4 })
                foreach (double counts in new[] { 100.0, 800, 6000 })
                {
                    CircleGame g = Play(turns, counts, 10);
                    // On average there is a circle every 100 degrees.
                    Check(turns + " turns a second, " + counts + " counts wide, catches them", g.Caught > 10 * turns * 3 && g.Missed <= 3 && Math.Abs(g.Turns - turns) < 0.15 * turns, show(g));
                }
            CircleGame left = Play(-2, 800, 10);
            Check("the other way round works as well", left.Caught > 60 && left.Missed <= 3 && left.Direction == -1, show(left));
            CircleGame moving = Play(2, 800, 10, t => 400 * t);
            Check("a hand that drifts keeps its circles", moving.Caught > 60 && moving.Missed <= 3, show(moving));
            CircleGame turned = Play(2, 800, 10, null, t => t < 5 ? 1 : -1);
            Check("turning round costs nothing", turned.Caught > 55 && turned.Missed <= 5 && turned.Direction == -1, show(turned));
            CircleGame slowPc = Play(2, 800, 10, null, null, 20);
            Check("20 frames a second is enough to play", slowPc.Caught > 50, show(slowPc));

            CircleGame still = Play(0, 800, 10);
            Check("without moving nothing is caught or missed", still.Caught + still.Missed == 0 && Math.Abs(still.Turns) < 0.01, show(still));
            var line = new CircleGame(5);
            for (int i = 0; i < 600; i++) line.Move(Math.Round(200 * Math.Cos(i / 60.0 * 4 * Math.PI)), 0, 1 / 60.0);
            Check("going back and forth does not play itself", line.Caught < 20, show(line));

            CircleGame reset = Play(2, 800, 3);
            reset.ResetScore();
            Check("practice in the countdown does not count", reset.Caught + reset.Missed + reset.Points + reset.Combo + reset.BestCombo == 0 && reset.Spots.Count == CircleGame.Ahead, show(reset));
            foreach (bool play in new[] { true, false })
            {
                // Without the capture running there is nothing to show yet, but the window must build.
                var overlay = new Overlay(new Capture(new RECT { Right = 800, Bottom = 600 }, 1), 10, new RECT { Right = 800, Bottom = 600 }, play);
                Check("the test screen with the game " + (play ? "on" : "off") + " builds", (overlay.Game != null) == play, "no");
                overlay.Close();
            }
            CircleGame sum = Play(2, 800, 10);
            Check("every catch is worth 100 or 300", sum.Points % 100 == 0 && sum.Points >= 100 * sum.Caught && sum.Points <= 300 * sum.Caught && sum.BestCombo <= sum.Caught, show(sum));
            string fine = MainScreen.GameResult(sum, Verdict.Steady), poor = MainScreen.GameResult(sum, Verdict.Uneven);
            Check("a poor result with the game on suggests the plain screen", poor.Contains("plain screen") && !fine.Contains("plain screen"), poor);
        }

        static void Polling()
        {
            Console.WriteLine("Polling");
            foreach (int hz in Analyzer.StandardRates)
            {
                int want = hz;
                Expect("steady " + hz + " Hz", new Fake { Hz = hz, JitterUs = 100000.0 / hz },
                    r => r.RateHz == want && r.Verdict == Verdict.Steady && r.Lost == 0);
            }
            Expect("Bluetooth 133 Hz keeps its own rate", new Fake { Hz = 133.33, JitterUs = 500 },
                r => r.RateHz == 133 && r.Verdict == Verdict.Steady);

            var rnd = new Random(7);
            Expect("2% of reports lost at 1000 Hz", new Fake { Drop = (i, us) => rnd.NextDouble() < 0.02 },
                r => r.RateHz == 1000 && Math.Abs(r.DeliveredPct - 98) < 0.6 && r.Verdict == Verdict.Uneven);
            Expect("30% lost is unreliable", new Fake { Drop = (i, us) => rnd.NextDouble() < 0.3 },
                r => r.RateHz == 1000 && Math.Abs(r.DeliveredPct - 70) < 2 && r.Verdict == Verdict.Unreliable);

            // The PC is busy for 4 ms of every 20 ms and then hands over everything at once.
            Expect("reports held up by the PC count as late, not lost",
                new Fake { Hold = us => us % 20000 > 16000 ? us - us % 20000 + 20000 : us },
                r => r.RateHz == 1000 && r.Lost == 0 && r.Delayed > 1000 && r.DeliveredPct == 100 && r.Tips.Exists(x => x.Contains("PC being busy")));
            Expect("pairs of reports still read as 1000 Hz",
                new Fake { Hold = us => Math.Ceiling(us / 2000 - 0.01) * 2000 },
                r => r.RateHz == 1000 && r.Lost < 5);

            foreach (int ms in new[] { 15, 25, 150 })
            {
                double until = 4e6 + ms * 1000;
                Expect("one " + ms + " ms hiccup of the PC is not a freeze of the mouse", new Fake { Hold = us => us > 4e6 && us < until ? until : us },
                    r => r.Freezes == 0 && r.Lost == 0 && r.Verdict <= Verdict.Good && !r.Tips.Exists(x => x.Contains("went silent")));
            }
            Expect("a 100 ms hiccup at 8000 Hz is not a freeze either", new Fake { Hz = 8000, JitterUs = 8, Hold = us => us > 4e6 && us < 4.1e6 ? 4.1e6 : us },
                r => r.Freezes == 0 && r.Lost == 0);
            Expect("a freeze is found when the PC hiccups elsewhere",
                new Fake { Drop = (i, us) => us > 6e6 && us < 6.025e6, Hold = us => us > 4e6 && us < 4.025e6 ? 4.025e6 : us },
                r => r.Freezes == 1 && r.Lost > 20 && r.Lost < 27 && r.Score <= 4);
            Expect("a 150 ms dropout mid-swipe is a freeze", new Fake { Drop = (i, us) => us > 4e6 && us < 4.15e6 },
                r => r.Freezes == 1 && r.Lost > 140 && r.LongestGapMs > 149 && r.Verdict >= Verdict.Uneven);
            Expect("a mouse that dies mid-swipe is a freeze", new Fake { Drop = (i, us) => us > 6e6 },
                r => r.Freezes == 1 && r.Verdict >= Verdict.Uneven);

            // Swipe left, stop, swipe right: speed falls to nothing and the hand rests for a while.
            Expect("stopping your hand is not a fault",
                new Fake { Speed = us => Math.Max(0, Math.Sin(us / 1e6 * Math.PI * 2)) },
                r => r.Freezes == 0 && r.Lost <= 2 && r.Verdict == Verdict.Steady && r.MovingSec > 4 && r.MovingSec < 6);

            Expect("8000 Hz moved too slowly is still 8000 Hz",
                new Fake { Hz = 8000, JitterUs = 8, Counts = 0.6 },
                r => r.RateHz == 8000 && r.TooSlow && r.Lost < 5);

            foreach (int hz in new[] { 1000, 8000 })
            {
                var lose = new Random(3);
                Expect("8% lost at " + hz + " Hz can't hide behind slow movement", new Fake { Hz = hz, JitterUs = 8, Counts = 1, Drop = (i, us) => lose.NextDouble() < 0.08 },
                    r => r.Verdict == Verdict.NotEnough && r.TooSlow && r.Headline == "Moved too slowly to judge" && r.Tips[0].Contains("times as fast"));
                lose = new Random(3);
                Expect("the same loss at " + hz + " Hz is judged at 2 counts a report", new Fake { Hz = hz, JitterUs = 8, Counts = 2, Drop = (i, us) => lose.NextDouble() < 0.08 },
                    r => r.Verdict == Verdict.Unreliable && !r.TooSlow && Math.Abs(r.DeliveredPct - 92) < 1);
            }
            var half = new Random(3);
            Expect("slow parts are left out, and don't water down the loss in the fast ones",
                new Fake { Counts = 4, Speed = us => us % 2e6 < 1e6 ? 1 : 0.25, Drop = (i, us) => half.NextDouble() < 0.08 },
                r => Math.Abs(r.DeliveredPct - 92) < 1.5 && r.MovingSec > 4.5 && r.MovingSec < 5.5 && r.Tips.Exists(x => x.Contains("left out")));
            Expect("a mouse that never skips is judged, however slow", new Fake { Counts = 1 }, r => r.Verdict == Verdict.Steady && r.MovingSec > 9);
            Expect("nor do a few skips in a slow test matter", new Fake { Counts = 1, Drop = (i, us) => i % 2000 == 1000 }, r => r.Verdict == Verdict.Steady && r.MovingSec > 9);

            Expect("a 1000 Hz mouse sold as 4000 is called out", new Fake { Expected = 4000 },
                r => r.Headline == "Polling at 1,000 Hz, not 4,000 Hz" && r.Verdict >= Verdict.Uneven);

            CloserLook();
            Scores();
            Figures();

            Expect("no movement", new Fake { Seconds = 0.05 }, r => r.Verdict == Verdict.NotEnough);
            Check("empty run", Analyzer.Analyze(new RunData { DurationSec = 10 }).Verdict == Verdict.NotEnough, "");
            Check("99.96% is not shown as 100%", Analyzer.Pct(99.96) == "99.9%", Analyzer.Pct(99.96));
        }

        static void CloserLook()
        {
            // One report lost at 3 s, and a 150 ms freeze at 6 s.
            RunData run = new Fake { Drop = (i, us) => i == 3000 || (us > 6e6 && us < 6.15e6) }.Make();
            RunResult r = Analyzer.Analyze(run);
            Check("every counted report is sorted once", r.OnTime + r.Early + r.Late == r.Counted, r.OnTime + "+" + r.Early + "+" + r.Late + " of " + r.Counted);
            int lost = 0;
            foreach (int l in r.LostBefore) lost += l;
            Check("missing reports are pinned to their place", lost == r.Lost, lost + " of " + r.Lost);
            Check("the worst moments are listed longest first", r.Worst.Count == 2 && Math.Abs(run.T[r.Worst[0]] / 1e6 - 6.15) < 0.01 && Math.Abs(run.T[r.Worst[1]] / 1e6 - 3) < 0.01, r.Worst.Count.ToString());

            Moment m = Analyzer.Around(run, r, 3.0, 3.1, 100);
            Check("a closer look shows the lost report", m.Lost == 1 && m.Late == 1 && m.Reports == 99 && m.FromSec < 3 && m.ToSec > 3, m.Reports + " reports, " + m.Lost + " lost");
            m = Analyzer.Around(run, r, 6.0, 6.1, 100);
            Check("a closer look widens to show a whole freeze", m.FromSec < 6 && m.ToSec > 6.15 && m.LongestMs > 149, m.FromSec + " to " + m.ToSec);
            m = Analyzer.Around(run, r, 9.9, 10, 100);
            Check("a closer look stays inside the test", m.ToSec <= 10 && m.Lost == 0 && m.Reports >= 99, m.FromSec + " to " + m.ToSec);
            Check("a few bad reports never show as 0.0%", Analyzer.Share(1, 20000) == "<0.1%" && Analyzer.Share(0, 20000) == "0.0%", Analyzer.Share(1, 20000));
        }

        /// <summary>The figures that describe a test without changing its score.</summary>
        static void Figures()
        {
            Func<double, double> waves = us => 1 + 0.6 * Math.Sin(us / 3e5);
            Expect("a perfect mouse keeps its rate in the slowest 1%", new Fake { JitterUs = 0 }, r => Math.Abs(r.LowHz - 1000) < 1 && r.MostLost == 0 && r.WorstSecondPct == 100);
            Expect("a lost report every 50 shows as half the rate in the slowest 1%", new Fake { Drop = (i, us) => i % 50 == 0 },
                r => Math.Abs(r.LowHz - 500) < 15 && r.MostLost == 1);
            Expect("the worst second is found", new Fake { Drop = (i, us) => us > 4e6 && us < 5e6 && i % 5 == 0 },
                r => r.WorstSecondAt == 4 && Math.Abs(r.WorstSecondPct - 60) < 3);
            Expect("every judged wait is in the spread once", new Fake { Drop = (i, us) => i % 9 == 0 },
                r => Sum(r.Spread) == r.Counted && r.Spread[10] > 0.85 * r.Counted && r.Spread[20] > 0.1 * r.Counted);
            var rnd = new Random(5);
            Expect("losses that have nothing to do with speed look the same at every speed", new Fake { Speed = waves, Drop = (i, us) => rnd.NextDouble() < (us % 1e6 < 2e5 ? 0.3 : 0) },
                r => Math.Abs(r.Speeds[0].OnTimePct - r.Speeds[2].OnTimePct) < 5 && r.Speeds[1].Counted > 1000);
            Expect("a mouse that fails when moved fast is caught", new Fake { Speed = waves, Drop = (i, us) => waves(us) > 1.45 && i % 5 == 0 },
                r => r.Speeds[2].OnTimePct < r.Speeds[1].OnTimePct - 10 && r.Speeds[0].OnTimePct > 99);
            RunResult even = Analyzer.Analyze(new Fake { Drop = (i, us) => i % 9 == 0 }.Make());
            Check("the thirds add up to the whole", even.Speeds[0].Counted + even.Speeds[1].Counted + even.Speeds[2].Counted == even.Counted, "");
        }

        static int Sum(int[] a) { int s = 0; foreach (int v in a) s += v; return s; }

        static TestRecord Tested(string device, string name, int minute, Fake f)
        {
            return new TestRecord { Device = device, Name = name, ExpectedHz = f.Expected, When = new DateTime(2026, 1, 2, 15, minute, 0), Result = Analyzer.Analyze(f.Make()) };
        }

        static void Reviews()
        {
            Console.WriteLine("Review");
            Check("no faults in 30 clicks still allows 9.5%", Math.Abs(Reviewer.AtMostPct(0, 30) - 9.503) < 0.01, Reviewer.AtMostPct(0, 30).ToString());
            Check("1 fault in 100 allows 4.7%", Math.Abs(Reviewer.AtMostPct(1, 100) - 4.656) < 0.01, Reviewer.AtMostPct(1, 100).ToString());
            Check("nothing but faults allows 100%", Reviewer.AtMostPct(3, 3) == 100 && Reviewer.AtMostPct(0, 0) == 100, "");

            var tests = new List<TestRecord>();
            for (int i = 0; i < 4; i++) tests.Add(Tested("Receiver", i == 3 ? "Fast one" : "", i, new Fake { JitterUs = 20 }));
            tests.Add(Tested("Receiver", "", 5, new Fake { Drop = (i, us) => i % 3 == 0 }));   // one bad test
            tests.Add(Tested("Receiver", "", 6, new Fake { Hz = 4000, JitterUs = 5 }));
            tests.Add(Tested("Other", "", 7, new Fake { Hz = 500, Expected = 1000 }));
            tests.Add(Tested("Other", "", 8, new Fake { Seconds = 0.05 }));
            var checks = new List<CheckRecord>();
            for (int i = 0; i < 2; i++)
            {
                var c = new CheckRecord { Kind = "buttons", Device = "Receiver", When = new DateTime(2026, 1, 1) };
                c.Lines.Add(new CheckLine { Part = "Left", Count = 50, Faults = i, HoldMs = 80 + 20 * i });
                checks.Add(c);
            }
            List<MouseReview> mice = Reviewer.Build(tests, checks);
            Check("tests are grouped by mouse, newest first", mice.Count == 2 && mice[0].Name == "Other" && mice[1].Name == "Fast one", mice.Count + " " + mice[0].Name);
            MouseReview m = mice[1];
            Check("a name reaches back to older tests", m.Tests == 6, m.Tests.ToString());
            Check("one bad test doesn't sink the review", m.Best.Score > 9 && m.Best.Lowest < 4, m.Best.Score + " from " + m.Best.Lowest);
            Check("a rate with one test doesn't win over one with five", m.Best.RateHz == 1000 && m.Rates.Count == 2, m.Best.RateHz.ToString());
            Check("very different tests are called out", m.Trust == "It varies", m.Trust);
            Check("checks of the same button add up", m.Buttons.Count == 1 && m.Buttons[0].Count == 100 && m.Buttons[0].Faults == 1 && m.Buttons[0].HoldMs == 90, m.Buttons[0].Count.ToString());
            Check("the overall score is the lowest tested part", m.Parts.Count == 2 && m.Weakest.Name == "Buttons" && Math.Abs(m.Score - 7) < 0.01, m.Score.ToString());
            Check("a rate below the set one is mentioned", mice[0].Findings.Exists(f => !f.Good && f.Text == "Slower than the rate it was set to in 1 test.") && mice[0].Tests == 1, "");
            Func<bool, string> said = good => string.Join(" ", m.Findings.FindAll(f => f.Good == good).ConvertAll(f => f.Text).ToArray());
            Check("a false click is a weak point, no freezes a good one", said(false).Contains("Left button: 1 false click in 100.") && said(true).Contains("No freezes."), said(true) + " / " + said(false));
            Check("tests that differ are a weak point", said(false).Contains("5 tests scored "), said(false));
            Check("the graphs show the middle test, not the bad one", m.Best.Typical.Result.Score == m.Best.Score, m.Best.Typical.Result.Score.ToString());
            Check("the waits are those of the middle test, the missing ones of all", Math.Abs(m.Best.TypicalMs - 1) < 0.05 && m.Best.Lost > 3000, m.Best.TypicalMs + " " + m.Best.Lost);
            Check("the text has the good and weak points", Reviewer.AsText(m).Contains("**Good**") && Reviewer.AsText(m).Contains("- Left button: 1 false click in 100."), Reviewer.AsText(m));
            tests.Add(Tested("Receiver", "Slow one", 9, new Fake()));
            Check("two names on one receiver stay apart", Reviewer.Build(tests, checks).Count == 4, Reviewer.Build(tests, checks).Count.ToString());
            Check("the text has a line for each rate", Reviewer.AsText(m).Contains("| 4,000 Hz | 1 |") && Reviewer.AsText(m).Contains("| 1,000 Hz | 5 |"), Reviewer.AsText(m));
            tests.Add(Tested("Slow hand", "", 10, new Fake { Counts = 1, Drop = (i, us) => i % 12 == 0 }));
            Check("a test that was too slow to judge stays out of the review", Reviewer.Build(tests, checks).Count == 4, Reviewer.Build(tests, checks).Count.ToString());
            Check("a mouse with only a button check is reviewed too", Reviewer.Build(new List<TestRecord>(), checks)[0].Best == null, "");

            string dir = Path.Combine(Path.GetTempPath(), "mouseman-check-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Store(dir);
                var s = new MainScreen(store);
                double ms = 0;
                Action<int, int> click = (button, times) =>
                {
                    for (int i = 0; i < times; i++, ms += 200)
                    {
                        s.Count("Clicker", new RawMouse { ButtonFlags = (ushort)(1 << 2 * button) }, ms, true, false);
                        s.Count("Clicker", new RawMouse { ButtonFlags = (ushort)(2 << 2 * button) }, ms + 70, true, false);
                    }
                };
                click(0, 10); click(1, 10);
                s.SaveChecks();
                Check("a half-done check is not saved", store.Checks().Count == 0, "");
                click(2, 10); s.SaveChecks(); s.SaveChecks();
                click(0, 5); s.SaveChecks();
                List<CheckRecord> saved = store.Checks();
                Check("a check that goes on replaces itself", saved.Count == 1 && saved[0].Lines.Count == 3 && saved[0].Lines[0].Count == 15 && saved[0].Lines[0].HoldMs == 70 && saved[0].Device == "Clicker", saved.Count.ToString());
                for (int i = 0; i < 40; i++) s.Count("Clicker", new RawMouse { ButtonFlags = 0x400, ButtonData = (short)(i < 20 ? -120 : 120) }, i * 500, false, true);
                s.SaveChecks();
                Check("the wheel check is saved beside it", store.Checks().Count == 2, store.Checks().Count.ToString());
                Check("checks stay out of the history", store.List().Count == 0, store.List().Count.ToString());
                s.Count("Another", new RawMouse { ButtonFlags = 1 }, 0, true, false);
                s.SaveChecks();
                Check("another mouse starts its own count", store.Checks().Count == 2, store.Checks().Count.ToString());
                RunData run = new Fake().Make();
                run.Name = "My mouse"; run.Device = "Clicker";
                store.Save(run, Analyzer.Analyze(run));
                List<MouseReview> all = new ReviewLoader(store).Load();
                Check("saved tests and checks come back as one mouse", all.Count == 1 && all[0].Name == "My mouse" && all[0].Parts.Count == 3 && store.List()[0].Mouse == "My mouse", all.Count.ToString());
                s.ShowReviews(all);
                Check("the review opens the whole recording for its graphs", all[0].Recording != null && all[0].Recording.Result.Waits.Length == all[0].Recording.Run.T.Length && all[0].Recording.Run.T.Length > 0, "");
                Check("reading again keeps it open", new Func<bool>(() => { var l = new ReviewLoader(store); return l.Load()[0].Recording == l.Load()[0].Recording; })(), "read twice");
                Check("the page shows it", ((System.Windows.Controls.TextBlock)s.Window.FindName("ReviewName")).Text == "My mouse", "");
                s.ShowReviews(new List<MouseReview>());
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        static void Scores()
        {
            Expect("a perfect mouse scores 10", new Fake { JitterUs = 0 }, r => r.Score == 10 && Analyzer.Ten(r.Score) == "10.0");
            Expect("one freeze caps the score at 4", new Fake { Drop = (i, us) => us > 4e6 && us < 4.05e6 },
                r => r.Score <= 4 && r.Parts.Count == 4);
            Func<double, Fake> freezing = sec => new Fake { Seconds = sec, Drop = (i, us) => us % 1e7 > 4e6 && us % 1e7 < 4.05e6 };
            Expect("a freeze every 10 s scores 4 in a 10 s test", freezing(10), r => r.Freezes == 1 && r.Score == 4);
            Expect("and 4 in a 60 s test", freezing(60), r => r.Freezes == 6 && r.Score == 4);
            Expect("one freeze in 60 s still costs as much", new Fake { Seconds = 60, Drop = (i, us) => us > 4e6 && us < 4.05e6 }, r => r.Freezes == 1 && r.Score == 4);
            Check("more freezes in the same time score lower", Analyzer.FreezeGrade(2, 10) < 4 && Analyzer.FreezeGrade(2, 10) == Analyzer.FreezeGrade(12, 60) && Analyzer.FreezeGrade(4, 10) == 0, Analyzer.FreezeGrade(2, 10).ToString());
            Expect("a wobbly rhythm shows even when all reports arrive", new Fake { JitterUs = 900 },
                r => r.Lost < 20 && r.DriftPct > 15 && r.Score < 9 && Analyzer.Ten(r.Score) != "10.0");
            Expect("the score is the weakest part", new Fake { Drop = (i, us) => i % 200 == 0 },
                r => r.Parts.TrueForAll(p => p.Grade >= r.Score && p.Grade <= 10) && r.Weakest.Grade == r.Score && r.Score < 9);
            RunData slow = new Fake { Hz = 125 }.Make();
            Moment all = Analyzer.Around(slow, Analyzer.Analyze(slow), 5, 5, 2000);
            Check("a closer look is never longer than the test", all.FromSec == 0 && all.ToSec == 10, all.FromSec + " to " + all.ToSec);
            // A look at one wait must stay on that wait at every zoom.
            RunData run = new Fake { Drop = (i, us) => i == 3000 }.Make();
            RunResult res = Analyzer.Analyze(run);
            Moment m = Analyzer.Around(run, res, 2.9, 3.1, 2000);
            foreach (int zoom in new[] { 500, 100, 50 }) m = Analyzer.Around(run, res, m.FocusSec, m.FocusSec, zoom);
            Check("zooming in keeps the same wait in view", m.Lost == 1 && m.ToSec - m.FromSec < 0.06, m.FromSec + " to " + m.ToSec);
        }

        static void Clicking()
        {
            Console.WriteLine("Clicking");
            var m = new MainScreen(new Store(Path.Combine(Path.GetTempPath(), "MouseMan-no-such-folder")));
            Func<string, object> get = m.Window.FindName;
            Action<string> press = name => ((System.Windows.Controls.Button)get(name)).RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Func<string> when = () => ((System.Windows.Controls.TextBlock)get("LookWhen")).Text;
            RunData run = new Fake { Drop = (i, us) => i == 3000 || (us > 6e6 && us < 6.012e6) }.Make();
            m.ShowResult(run, Analyzer.Analyze(run));
            Check("a result opens on its worst moment", when().StartsWith("5.95"), when());

            var chart = (Chart)((System.Windows.Controls.Border)get("GapChart")).Child;
            chart.Measure(new System.Windows.Size(600, 150));
            chart.Arrange(new System.Windows.Rect(0, 0, 600, 150));
            // The plot runs from 62 to 592, so 3.05 s of 10 is here.
            chart.Pick(new System.Windows.Point(62 + 530 * 0.305, 60));
            Check("clicking the graph opens the late report there", when().StartsWith("2.950 s to 3.050 s"), when());
            press("Later");
            Check("Later moves on", when().StartsWith("3.030 s to 3.130 s"), when());
            press("Earlier");
            Check("Earlier moves back", when().StartsWith("2.950 s"), when());
            var zoom = (System.Windows.Controls.Panel)get("Zoom");
            ((System.Windows.Controls.RadioButton)zoom.Children[2]).IsChecked = true;
            Check("showing more reports keeps the place", when().StartsWith("2.750 s to 3.250 s"), when());
            chart.Pick(new System.Windows.Point(0, 0));
            Check("clicking left of the graph means the start", when().StartsWith("0.000 s"), when());
        }

        static void OldFiles()
        {
            string dir = Path.Combine(Path.GetTempPath(), "MouseMan-old-" + Guid.NewGuid().ToString("N"));
            var store = new Store(dir);
            RunData run = new Fake().Make();
            string path = store.Save(run, Analyzer.Analyze(run));
            string[] lines = Array.FindAll(File.ReadAllLines(path), l => !l.StartsWith("# score="));
            File.WriteAllLines(path, lines);
            string broken = Path.Combine(dir, "broken.csv");
            File.WriteAllLines(broken, new[] { "# when=2026-01-02T15:04:00", "time_us,dx,dy" });
            List<SavedRun> list = store.List();
            Check("a run from 1.0.0 gets its score, a broken file is skipped", list.Count == 1 && list[0].Score.StartsWith("9."), list.Count.ToString());
            Check("the old file itself is left alone", string.Join("|", File.ReadAllLines(path)) == string.Join("|", lines), "changed");
            File.Delete(path); File.Delete(broken); Directory.Delete(dir);
        }

        static void Switches()
        {
            Console.WriteLine("Buttons and wheel");
            var b = new ButtonStats();
            for (int i = 0; i < 20; i++) { b.Press(i * 150); b.Release(i * 150 + 70); }
            Check("normal clicking has no bounces", b.Presses == 20 && b.Bounces == 0, b.Bounces.ToString());

            b = new ButtonStats();
            b.Press(0); b.Release(60);
            bool bounced = b.Press(68); b.Release(120);
            Check("a press 8 ms after release is a bounce", bounced && b.Bounces == 1 && b.FastestRepressMs == 8, b.Bounces.ToString());

            int clicks = 0, bounces = 0;
            for (int stall = 0; stall <= 300; stall += 50)
                for (int from = 0; from < 240; from++)
                {
                    b = BehindBy(stall, from, 60, 60);
                    clicks += b.Presses;
                    bounces += b.Bounces;
                }
            Check("clicks read late by a busy PC are not bounces", clicks == 7 * 240 * 5 && bounces == 0, bounces + " in " + clicks);
            b = BehindBy(0, 0, 60, 24);
            Check("without a stall the exact time counts", b.Bounces == 4, b.Bounces.ToString());
            b = BehindBy(200, 100, 60, 5);
            Check("a real bounce is found even when read late", b.Bounces == 4, b.Bounces.ToString());
            Check("the clock of Windows may start over", RawInput.Arrived(1000, int.MinValue + 50, int.MaxValue - 49) == 916, RawInput.Arrived(1000, int.MinValue + 50, int.MaxValue - 49).ToString());

            var k = new MouseKeys();
            for (int i = 0; i < 2; i++)
            {
                k.Key(0x12, false, true); k.Key(0x27, false, true); k.Key(0x27, false, true);
                k.Key(0x27, false, false); k.Key(0x12, false, false);
            }
            Check("a button set to Alt + Right is two presses, not more", k.Presses == 2 && k.Last == "Alt + Right", k.Presses + " " + k.Last);
            k.Key(0x225, true, true); k.Key(0, true, false);
            Check("a button set to a media key is named", k.Presses == 3 && k.Last == "the Forward key", k.Presses + " " + k.Last);

            var w = new WheelStats();
            for (int i = 0; i < 10; i++) w.Step(-120, i * 40);
            Check("scrolling one way has no jumps", w.Down == 10 && w.Jumps == 0, w.Jumps.ToString());
            w.Step(120, 400); w.Step(-120, 440); w.Step(-120, 480);
            Check("one step the wrong way is one jump", w.Jumps == 1, w.Jumps.ToString());

            w = new WheelStats();
            w.Step(-120, 0); w.Step(-120, 40); w.Step(120, 600); w.Step(120, 640); w.Step(-120, 1200);
            Check("changing direction on purpose is not a jump", w.Jumps == 0, w.Jumps.ToString());
        }

        /// <summary>Five clicks, read by a program that does nothing for a while. Times are in milliseconds.</summary>
        static ButtonStats BehindBy(int stall, double from, double hold, double gap)
        {
            Func<double, int> tick = ms => (int)(Math.Floor(ms / 15.625) * 15.625);
            Func<double, double> read = ms => ms > from && ms < from + stall ? from + stall : ms;
            var b = new ButtonStats();
            for (int i = 0; i < 5; i++)
            {
                double down = i * (hold + gap), up = down + hold;
                b.Press(RawInput.Arrived(read(down), tick(read(down)), tick(down)));
                b.Release(RawInput.Arrived(read(up), tick(read(up)), tick(up)));
            }
            return b;
        }

        // ---- magnetic buttons ----

        /// <summary>A Keychron's answer to "how far are the buttons pressed", byte by byte as its software reads it.</summary>
        public static byte[] TravelAnswer(int left, int right, bool magnetic = true)
        {
            var b = new byte[64];
            b[0] = 0xB4; b[1] = 0x65; b[2] = 2;
            for (int i = 0; i < 2; i++)
            {
                int at = 3 + 22 * i;
                b[at] = (byte)(2 * i);
                b[at + 5] = (byte)(25 + 20 * i);                    // actuation
                b[at + 7] = (byte)(15 + 20 * i);
                b[at + 10] = (byte)(i == 0 ? left : right);
                b[at + 12] = (byte)((i == 0 ? 0x10 : 0) | (magnetic ? 2 : 1));
                b[at + 13] = 10; b[at + 15] = 15;                   // rapid trigger, on for the left button
            }
            return b;
        }

        static byte[] Hex(string s) { return Array.ConvertAll(s.Split(' '), x => Convert.ToByte(x, 16)); }

        /// <summary>A made-up mouse on the other end of the line, which answers as its rule says.</summary>
        class FakeMouse : Stream
        {
            readonly System.Collections.Concurrent.BlockingCollection<byte[]> _out = new System.Collections.Concurrent.BlockingCollection<byte[]>();
            public readonly List<string> Asked = new List<string>();
            public Action<FakeMouse, byte[]> Rule;
            public int Travel;
            public bool Gone;

            public void Say(byte[] report)
            {
                Array.Resize(ref report, 64);
                _out.Add(report);
            }

            public override void Write(byte[] b, int offset, int count)
            {
                if (Gone) throw new IOException("unplugged");
                lock (Asked) Asked.Add(count + ":" + BitConverter.ToString(b, 0, 7));
                Rule(this, b);
            }

            public override int Read(byte[] b, int offset, int count)
            {
                byte[] r = _out.Take();
                Array.Copy(r, 0, b, offset, Math.Min(r.Length, count));
                return Math.Min(r.Length, count);
            }

            public override bool CanRead { get { return true; } }
            public override bool CanWrite { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long o, SeekOrigin s) { throw new NotSupportedException(); }
            public override void SetLength(long v) { throw new NotSupportedException(); }
        }

        static FakeMouse Keychron(int version, int flags)
        {
            return new FakeMouse { Rule = (m, b) =>
            {
                m.Say(new byte[] { 0xB4, 0xE2, 0, 1, 0, 80 });      // something nobody asked for
                var a = new byte[64];
                a[0] = 0xB4; a[1] = b[1];
                if (b[0] == 0xB5 && b[1] == 2) { a[2] = (byte)version; if (version >= 6) a[13] = (byte)flags; }
                else if (b[0] == 0xB3 && b[1] == 6) a[54] = (byte)flags;
                else if (b[0] == 0xB3 && b[1] == 0x65) a = TravelAnswer(m.Travel++ % 66, 0);
                else return;
                m.Say(a);
            } };
        }

        /// <summary>Lets the reader loose on a made-up mouse until it says something or enough samples came.</summary>
        static string Follow(FakeMouse mouse, TravelDriver driver, int wanted, bool unplug)
        {
            var said = new List<string>();
            var done = new System.Threading.ManualResetEvent(false);
            int samples = 0;
            var link = new MouseLink { Path = "fake", Name = "Fake", Id = "3434:D086", InLength = 64, OutLength = 64, Driver = driver, Open = () => mouse };
            var r = new TravelReader(() => new List<MouseLink> { link });
            r.Changed += (s, l) => { lock (said) said.Add(s.ToString()); if (s != TravelStatus.Live) done.Set(); };
            r.Sampled += (ms, b) => { if (++samples == wanted) { if (unplug) mouse.Gone = true; else done.Set(); } };
            r.Start();
            bool intime = done.WaitOne(10000);
            r.Stop();
            lock (said) return (intime ? "" : "too late ") + string.Join(",", said.ToArray()) + " " + samples;
        }

        /// <summary>
        /// Someone presses left slowly six times and then right, while an unknown mouse sends reports every
        /// so many ms. Returns what the finder makes of it. The report is written from both depths, 0 to 1.
        /// </summary>
        static DepthFinder Listen(double every, Func<double, double, double, byte[]> report)
        {
            var f = new DepthFinder();
            var down = new bool[2];
            for (double ms = 0; ms < 26000; ms += 1)
            {
                double[] depth = { 0, 0 };
                int turn = (int)(ms / 2000);
                double at = ms % 2000;
                if (turn < 12 && at > 700 && at < 1700) depth[turn / 6] = (0.8 + 0.03 * (turn % 6)) * Math.Sin((at - 700) / 1000 * Math.PI);
                for (int i = 0; i < 2; i++)
                    if (depth[i] >= 0.4 != down[i]) { down[i] = !down[i]; f.Click(i == 1, down[i], ms); }
                if (ms % every == 0) { byte[] b = report(ms, depth[0], depth[1]); if (b != null) f.Hear("x", ms, b); }
            }
            return f;
        }

        static string Show(DepthFinder.Field f) { return f == null ? "nothing" : f.At + "/" + f.Size + " rest " + f.Rest + " deep " + f.Deep + " clicks " + f.Percent(f.Clicks) + "%"; }

        static void Travel()
        {
            Console.WriteLine("Magnetic buttons");
            List<ButtonTravel> b = KeychronDriver.Read(TravelAnswer(42, 7));
            Check("Keychron: both buttons are read", b.Count == 2 && !b[0].Right && b[0].Scale.Text(b[0].Travel) == "0.42 mm" && b[0].Actuation == 250 && b[1].Right && b[1].Travel == 70 && b[1].Actuation == 450, b.Count.ToString());
            Check("Keychron: rapid trigger is read", b[0].Rapid == "On" && b[0].RapidNote == "lets go 0.15 mm up, clicks again 0.10 mm down" && b[1].Rapid == "Off", b[0].RapidNote);
            Check("Keychron: a button in optical mode is told apart", b[0].NoDepth == null && KeychronDriver.Read(TravelAnswer(0, 0, false))[0].NoDepth != null, "");
            Check("Keychron: travel never goes past the end", KeychronDriver.Read(TravelAnswer(200, 0))[0].Travel == 650, "");
            var cut = new byte[30];
            Array.Copy(TravelAnswer(42, 7), cut, 30);
            Check("Keychron: an answer that is cut short gives what is whole", KeychronDriver.Read(cut).Count == 1, "");
            Check("Keychron: no answer gives nothing", KeychronDriver.Read(null).Count == 0 && KeychronDriver.Read(new byte[64]).Count == 0, "");
            Check("Keychron: levels match its software", KeychronDriver.Level(4) == 0 && KeychronDriver.Level(5) == 1 && KeychronDriver.Level(10) == 1 && KeychronDriver.Level(25) == 4 && KeychronDriver.Level(65) == 12, "");

            FakeMouse mouse = Keychron(6, 0x40);
            string got = Follow(mouse, new KeychronDriver(), 5, false);
            Check("Keychron: a magnetic mouse is followed", got.StartsWith("Live ") && !got.EndsWith(" 0"), got);
            Check("Keychron: it is only ever asked to report", mouse.Asked.TrueForAll(a => a.StartsWith("64:B5-02-00") || a.StartsWith("64:B3-06-00") || a.StartsWith("64:B3-65-00")), string.Join(" ", mouse.Asked.ToArray()));
            got = Follow(Keychron(5, 0x08), new KeychronDriver(), 5, false);
            Check("Keychron: an older mouse is followed too", got.StartsWith("Live "), got);
            mouse = Keychron(6, 0);
            got = Follow(mouse, new KeychronDriver(), 1, false);
            Check("Keychron: a mouse with ordinary switches is left alone", got == "NotMagnetic 0" && !mouse.Asked.Exists(a => a.StartsWith("64:B3-65")), got);
            got = Follow(Keychron(6, 0x20), new KeychronDriver(), 1, false);
            Check("Keychron: a mouse that only works by light is named as such", got == "OpticalOnly 0", got);
            got = Follow(Keychron(6, 0x40), new KeychronDriver(), 3, true);
            Check("pulling the plug is noticed", got == "Live,Silent 3", got);

            // These three reports came from a real Starlight X.
            var fm = new FinalmouseDriver();
            byte[] mode = Hex("02 08 1F 06 01 01 00 02 02 02"), set = Hex("02 0A 35 08 0A 00 0A 00 DC 00 DC 00");
            byte[] pressed = Hex("02 12 1E 10 00 00 D5 02 01 01 00 01 CF 00 0A 01 00 00");
            Array.Resize(ref pressed, 64);
            fm.Read(mode); fm.Read(set);
            b = fm.Read(pressed);
            Check("Finalmouse: depth and settings are read", b.Count == 2 && !b[1].Right && b[1].Travel == 725 && b[1].Actuation == 100 && b[1].Rapid == "On" && b[1].RapidNote == "sensitivity 0.22 mm" && b[0].Right && b[0].Travel == 0,
                b.Count == 2 ? b[1].Travel + " " + b[1].Actuation + " " + b[1].RapidNote : b.Count.ToString());
            Check("Finalmouse: its battery is not a depth", fm.Read(Hex("02 05 26 03 2C 04 0F")).Count == 0 && fm.Read(Hex("02 12 1E 10 00")).Count == 0, "");
            mouse = new FakeMouse { Rule = (m, q) =>
            {
                if (q[2] == 0x9F) m.Say(mode); else if (q[2] == 0xB5) m.Say(set);
                else if (q[2] == 0x9D && q[4] != 0) for (int i = 0; i < 5; i++) m.Say(pressed);
            } };
            got = Follow(mouse, new FinalmouseDriver(), 5, false);
            Check("Finalmouse: the mouse is followed", got.StartsWith("Live "), got);
            Check("Finalmouse: it is only ever asked to report", mouse.Asked.TrueForAll(a => a.StartsWith("64:01-02-9F-00") || a.StartsWith("64:01-02-B5-00") || a.StartsWith("64:01-04-9D-02")), string.Join(" ", mouse.Asked.ToArray()));

            Action<FakeMouse, byte[]> logitech = (m, q) =>
            {
                byte[] a = { 0x11, q[1], q[2], q[3], 0, 0, 0, 0 };
                if (q[2] == 0) a[4] = 9;
                else if (q[3] >> 4 == 0) { a[5] = 2; a[6] = 10 << 2; a[7] = 5 << 2; }
                else if (q[3] >> 4 == 2) { a[5] = 4 << 2; a[6] = 3 << 2 | 1; }
                m.Say(a);
                if (q[2] == 9 && q[3] >> 4 == 3) m.Say(new byte[] { 0x11, q[1], 9, 0, 7, 0 });
            };
            ButtonTravel lg = null;
            var link = new MouseLink { InLength = 64, OutLength = 64, Open = () => new FakeMouse { Rule = logitech } };
            var stop = new System.Threading.ManualResetEvent(false);
            using (var talk = new MouseTalk(link, stop)) new LogitechDriver().Follow(talk, link, x => { if (x[0].Travel > 0) { lg = x[0]; stop.Set(); } });
            Check("Logitech: depth and settings are read", lg != null && lg.Travel == 7 && lg.Scale.Text(7) == "7 of 10" && lg.Actuation == 4 && lg.Rapid == "On" && lg.RapidNote == "sensitivity 3", lg == null ? "nothing" : lg.Travel + " " + lg.RapidNote);
            got = Follow(new FakeMouse { Rule = (m, q) => m.Say(new byte[] { 0x11, q[1], q[2], q[3], 0 }) }, new LogitechDriver(), 1, false);
            Check("Logitech: other devices are passed over", got == "NoMouse 0", got);

            // Mice nobody told us about, each with its own idea of a report.
            DepthFinder f = Listen(10, (ms, l, r) => new byte[] { 7, 1, (byte)(ms / 10), (byte)(l * 200), (byte)(r * 200), 90 });
            Check("unknown: one byte per button is found", f.Find(false) != null && f.Find(false).At == 3 && f.Find(false).Size == 1 && f.Find(true) != null && f.Find(true).At == 4, Show(f.Find(false)) + ", " + Show(f.Find(true)));
            Check("unknown: the click point is measured", Math.Abs(f.Find(false).Percent(f.Find(false).Clicks) - 43) <= 3, Show(f.Find(false)));
            f = Listen(50, (ms, l, r) => { int x = (int)(l * 3000), y = (int)(r * 3000); return new byte[] { 2, 9, 0x1E, (byte)x, (byte)(x >> 8), (byte)y, (byte)(y >> 8) }; });
            Check("unknown: two bytes per button are found", f.Find(false) != null && f.Find(false).At == 3 && f.Find(false).Size == 2 && f.Find(true) != null && f.Find(true).At == 5 && f.Find(true).Size == 2, Show(f.Find(false)) + ", " + Show(f.Find(true)));
            f = Listen(20, (ms, l, r) => { int x = 40000 - (int)(l * 9000), y = 40000 - (int)(r * 9000); return new byte[] { 2, (byte)(x >> 8), (byte)x, (byte)(y >> 8), (byte)y }; });
            Check("unknown: counting down, high byte first, is found", f.Find(false) != null && f.Find(false).At == 1 && f.Find(false).Size == -2 && f.Find(true) != null && f.Find(true).At == 3, Show(f.Find(false)) + ", " + Show(f.Find(true)));
            f = Listen(10, (ms, l, r) => ms % 1000 == 0 ? new byte[] { 2, 0x26, 3, 60, 0 } : new byte[] { 2, 0x1E, 4, (byte)(l * 60), (byte)(r * 60) });
            Check("unknown: other reports in between do no harm", f.Find(false) != null && f.Find(false).At == 3, Show(f.Find(false)));
            double lastL = 0;
            f = Listen(20, (ms, l, r) => { bool say = l > 0 || lastL > 0; lastL = l; return say ? new byte[] { 0x11, 1, 9, 0, (byte)Math.Round(l * 10), 0 } : null; });
            Check("unknown: a mouse that is silent at rest is found", f.Find(false) != null && f.Find(false).At == 4, Show(f.Find(false)));
            var rnd = new Random(5);
            bool quick = false;
            f = Listen(100, (ms, l, r) =>
            {
                int x = (int)(l * 1000) + rnd.Next(4), y = (int)(r * 1000) + rnd.Next(4);
                return new byte[] { 2, 0x12, 0x1E, 16, (byte)y, (byte)(y >> 8), (byte)x, (byte)(x >> 8), 1, 1, (byte)(r > 0.4 ? 1 : 0), (byte)(l > 0.4 ? 1 : 0), 0xCF, 0, 0xCD, 0 };
            });
            Check("unknown: a Starlight X would be found without knowing it", f.Find(false) != null && f.Find(false).At == 6 && f.Find(false).Size == 2 && f.Find(true) != null && f.Find(true).At == 4, Show(f.Find(false)) + ", " + Show(f.Find(true)));
            f = Listen(10, (ms, l, r) => new byte[] { 2, (byte)(ms / 10), (byte)(ms / 2560), (byte)(80 - ms / 2000), (byte)rnd.Next(256), (byte)(l > 0.4 ? 1 : r > 0.4 ? 2 : 0), (byte)(l > 0.4 ? 200 : 0) });
            Check("unknown: ordinary switches, clocks, batteries and noise are no depth", f.Find(false) == null && f.Find(true) == null, Show(f.Find(false)) + ", " + Show(f.Find(true)));
            f = new DepthFinder();
            string wrong = "";
            for (int n = 0, ms = 0; n < 300; n++)
            {
                // Someone just clicking away on ordinary switches, slow and fast. It is asked after each click.
                int hold = 30 + rnd.Next(400), gap = 30 + rnd.Next(600);
                for (int i = 0; i < hold + gap; i++, ms++)
                {
                    if (i == 0 || i == hold) f.Click(false, i == 0, ms);
                    if (ms % 8 == 0) f.Hear("x", ms, new byte[] { 2, (byte)(ms / 8), (byte)(ms / 2048), (byte)rnd.Next(256), (byte)(i < hold ? 1 : 0), (byte)rnd.Next(12) });
                }
                if (f.Find(false) != null) wrong = "click " + n + ": " + Show(f.Find(false));
            }
            Check("unknown: clicking away on ordinary switches never gives a depth", wrong == "", wrong);
            f = new DepthFinder();
            for (int ms = 0; ms < 14000; ms++)
            {
                bool fast = ms < 3000;
                double at = ms % (fast ? 150 : 2000), depth = fast ? Math.Max(0, Math.Sin(at / 150 * 2 * Math.PI)) : at > 700 && at < 1700 ? Math.Sin((at - 700) / 1000 * Math.PI) : 0;
                bool is_ = depth >= 0.4;
                if (is_ != quick) { quick = is_; f.Click(false, is_, ms); }
                if (ms % 10 == 0) f.Hear("x", ms, new byte[] { 2, 1, (byte)(depth * 200), 0 });
            }
            Check("unknown: quick clicks before the slow ones do no harm", f.Find(false) != null && f.Find(false).At == 2, Show(f.Find(false)));
            f = Listen(10, (ms, l, r) => new byte[] { 2, 1, (byte)(l * 200), 0 });
            Check("unknown: a depth belongs to one button only", f.Find(false) != null && f.Find(true) == null, Show(f.Find(true)));

            var screen = new MainScreen(new Store(Path.Combine(Path.GetTempPath(), "MouseMan-none")));
            Func<string, string> text = n => { screen.MoveTravelCharts(100); return ((PixelText)screen.Window.FindName(n)).Text; };
            screen.OnTravelButtons("3434:D086", 1, 0);
            screen.ShowTravelStatus(TravelStatus.Live, new MouseLink { Name = "Fake HE", Id = "3434:D086" });
            screen.OnTravelButtons("046D:C08B", 1, 10);
            screen.ShowTravel(20, KeychronDriver.Read(TravelAnswer(42, 0)));
            Check("clicks of another mouse do not count", text("LeftTravelState") == "Not pressed", text("LeftTravelState"));
            screen.OnTravelButtons("3434:D086", 1, 30);
            Check("the page shows depth and click", text("LeftTravelFigure") == "0.42" && text("LeftTravelState") == "Pressed" && text("RightTravelState") == "Not pressed", text("LeftTravelFigure") + " " + text("LeftTravelState"));
            screen.OnTravelButtons("3434:D086", 2, 90);
            Check("letting go is shown", text("LeftTravelState") == "Not pressed", text("LeftTravelState"));

            var c = new ClickTiming();
            c.Release(5);
            Check("on/off: a release without a press is nothing", c.Clicks == 0 && double.IsNaN(c.Last) && double.IsNaN(c.Held(9)), "");
            c.Press(100); c.Release(180); c.Press(220); c.Release(250); c.Press(900);
            Check("on/off: presses and gaps are timed", c.Clicks == 3 && c.ShortestPress == 30 && c.ShortestGap == 40 && c.Last == 30 && c.Held(960) == 60, c.ShortestPress + " " + c.ShortestGap);
            Check("on/off: clicks per second fade, the best stays", c.PerSecond(1000) == 3 && c.PerSecond(1150) == 2 && c.PerSecond(3000) == 0 && c.Best == 3, c.Best.ToString());
            c.Reset(); c.Release(5000);
            Check("on/off: a press from before the reset is not counted", c.Clicks == 0 && double.IsNaN(c.ShortestPress) && !c.Down, c.ShortestPress.ToString());
            c.Press(6000);
            Check("on/off: nor is the gap after it", double.IsNaN(c.ShortestGap), c.ShortestGap.ToString());
            c.Press(7000); c.Release(7000);
            Check("on/off: a missed release and a press without length give no times", double.IsNaN(c.ShortestGap) && double.IsNaN(c.ShortestPress) && c.Clicks == 2, "");

            Func<string, Visibility> seen = n => ((FrameworkElement)screen.Window.FindName(n)).Visibility;
            Func<string, string> plain = n => ((System.Windows.Controls.TextBlock)screen.Window.FindName(n)).Text;
            screen.ShowTravelStatus(TravelStatus.NoMouse, null);
            Check("on/off: shown when there is no depth", seen("TravelBody") == Visibility.Visible && seen("ListenBox") == Visibility.Visible && seen("OtherMouse") == Visibility.Collapsed && text("LeftTravelFigure") == "-", text("LeftTravelFigure"));
            screen.OnTravelButtons("1111:2222", 1, 10, "Any mouse");
            Check("on/off: any mouse will do", text("LeftTravelState") == "Pressed" && text("LeftTravelFigure") == "90" && plain("TravelWho") == "On and off only: Any mouse", text("LeftTravelFigure") + " " + plain("TravelWho"));
            screen.OnTravelButtons("1111:2222", 2, 55, "Any mouse");
            screen.ShowTravelStatus(TravelStatus.NoMouse, null);
            Check("on/off: looking for mice again keeps what was measured", text("LeftTravelFigure") == "45" && text("LeftTravelState") == "Not pressed", text("LeftTravelFigure"));
            screen.OnTravelButtons("3333:4444", 4, 60, "Other mouse");
            Check("on/off: another mouse starts its own", text("LeftTravelFigure") == "-" && text("RightTravelState") == "Pressed" && plain("TravelWho").EndsWith("Other mouse"), text("LeftTravelFigure"));
            screen.ShowTravelStatus(TravelStatus.Live, new MouseLink { Name = "Fake HE", Id = "3434:D086" });
            screen.ShowTravel(90, KeychronDriver.Read(TravelAnswer(42, 0)));
            Check("a mouse with a depth takes over", text("LeftTravelFigure") == "0.42" && text("RightTravelState") == "Not pressed" && seen("ListenBox") == Visibility.Collapsed && seen("TravelWho") == Visibility.Collapsed, text("LeftTravelFigure"));
        }

        static void Saving()
        {
            Console.WriteLine("Saving");
            string dir = Path.Combine(Path.GetTempPath(), "mouseman-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = new Store(dir);
                Check("empty history", store.List().Count == 0, "");
                RunData run = new Fake { Expected = 1000 }.Make();
                run.Device = "Mouse, with = signs";
                run.Label = "front port";
                RunResult r = Analyzer.Analyze(run);
                string path = store.Save(run, r);
                Check("the file is named after the mouse", path.EndsWith(" Mouse, with = signs.csv"), path);
                foreach (var name in new[] { new[] { "A/B: \"Pro\" <2.4G>?", " A B Pro 2.4G.csv" }, new[] { new string('x', 59) + " long", " " + new string('x', 59) + ".csv" }, new[] { "", ".csv" } })
                {
                    string other = store.Save(new RunData { Device = name[0], When = new DateTime(2026, 1, 2, 15, 4, 5), DurationSec = 1 }, new RunResult { Verdict = Verdict.NotEnough });
                    Check("a mouse called '" + name[0] + "' gets a valid file name", Path.GetFileName(other) == "2026-01-02 15-04-05" + name[1], other);
                    File.Delete(other);
                }
                string own = store.Save(new RunData { Device = "Receiver", Name = "My mouse", When = new DateTime(2026, 1, 2, 15, 4, 5), DurationSec = 1 }, new RunResult { Verdict = Verdict.NotEnough });
                Check("your own name for a mouse is in the file name", own.EndsWith(" My mouse.csv"), own);
                File.Delete(own);
                File.WriteAllText(Path.Combine(dir, "other.csv"), "a,b\n1,2\n");
                var list = store.List();
                Check("history lists the run and skips other files", list.Count == 1 && list[0].Device == run.Device && list[0].Label == "front port" && list[0].Rate == "1,000 Hz", list.Count.ToString());
                RunResult again = Analyzer.Analyze(Store.Load(path));
                Check("a reopened run gives the same result", Show(again) == Show(r), Show(again));

                var m = new MainScreen(store);
                m.ShowResult(run, r);
                string picture = Path.ChangeExtension(path, ".png");
                m.SaveCharts(picture);
                System.Windows.Media.Imaging.BitmapFrame png;
                using (var f = File.OpenRead(picture))
                    png = System.Windows.Media.Imaging.BitmapFrame.Create(f, System.Windows.Media.Imaging.BitmapCreateOptions.None, System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                // Three charts of 150, 150 and 170 high and what is written around them, at double size.
                Check("the charts are saved as a picture", png.PixelWidth == 1520 && png.PixelHeight > 2 * 470, png.PixelWidth + " x " + png.PixelHeight);
                Check("the history does not list the picture", store.List().Count == 1, store.List().Count.ToString());
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
