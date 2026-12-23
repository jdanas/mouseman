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
            if (args.Length == 2 && args[0] == "--icon") return Render.Icon(args[1]);
            if (args.Length == 2 && args[0] == "--poster") return Poster.Draw(args[1]);

            Polling();
            Switches();
            Saving();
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

            Expect("no movement", new Fake { Seconds = 0.05 }, r => r.Verdict == Verdict.NotEnough);
            Check("empty run", Analyzer.Analyze(new RunData { DurationSec = 10 }).Verdict == Verdict.NotEnough, "");
            Check("99.96% is not shown as 100%", Analyzer.Pct(99.96) == "99.9%", Analyzer.Pct(99.96));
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
                File.WriteAllText(Path.Combine(dir, "other.csv"), "a,b\n1,2\n");
                var list = store.List();
                Check("history lists the run and skips other files", list.Count == 1 && list[0].Device == run.Device && list[0].Label == "front port" && list[0].Rate == "1,000 Hz", list.Count.ToString());
                RunResult again = Analyzer.Analyze(Store.Load(path));
                Check("a reopened run gives the same result", Show(again) == Show(r), Show(again));
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }
    }
}
