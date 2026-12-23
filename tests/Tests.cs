using System;
using System.Collections.Generic;
using System.IO;

namespace MouseMan
{
    /// <summary>Feeds made-up mice with known faults through the analysis and checks what it says.</summary>
    static class Tests
    {
        static int _failed, _passed;

        [STAThread]
        static int Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--render") return Render.Pages(args[1]);
            if (args.Length == 3 && args[0] == "--render") return Render.Run(args[1], args[2]);
            if (args.Length == 2 && args[0] == "--icon") return Render.Icon(args[1]);
            if (args.Length == 2 && args[0] == "--poster") return Poster.Draw(args[1]);

            Polling();
            Switches();
            Saving();
            OldFiles();
            Clicking();
            Console.WriteLine();
            Console.WriteLine(_passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        static void Check(string what, bool ok, string got)
        {
            if (ok) _passed++; else _failed++;
            Console.WriteLine((ok ? "  ok    " : "  FAIL  ") + what + (ok ? "" : "   got: " + got));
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

            Expect("a 1000 Hz mouse sold as 4000 is called out", new Fake { Expected = 4000 },
                r => r.Headline == "Polling at 1,000 Hz, not 4,000 Hz" && r.Verdict >= Verdict.Uneven);

            CloserLook();
            Scores();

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

        static void Scores()
        {
            Expect("a perfect mouse scores 10", new Fake { JitterUs = 0 }, r => r.Score == 10 && Analyzer.Ten(r.Score) == "10.0");
            Expect("one freeze caps the score at 4", new Fake { Drop = (i, us) => us > 4e6 && us < 4.05e6 },
                r => r.Score <= 4 && r.Parts.Count == 4);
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
