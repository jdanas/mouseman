using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MouseMan
{
    /// <summary>One polling test, without the recording itself.</summary>
    public class TestRecord
    {
        public DateTime When;
        public string Device = "", Name = "";
        public int ExpectedHz;
        public RunResult Result;
    }

    /// <summary>All tests of one mouse at one polling rate, taken together.</summary>
    public class RateReview
    {
        public int RateHz;
        public List<TestRecord> Tests = new List<TestRecord>();     // newest first
        public double Score, Lowest, Highest;                       // middle, worst and best test
        public double DeliveredPct, OnTimePct, LowHz, MovingSec, LongestGapMs;
        public double WorstSecondPct;
        public int Freezes;
        public Band[] Speeds = { new Band(), new Band(), new Band() };
        public double[] SpreadPct = new double[31];
    }

    /// <summary>All checks of one button, or of the wheel.</summary>
    public class PartReview
    {
        public string Part;
        public int Count, Faults;
        public double HoldMs = double.NaN;
        /// <summary>With this many tries, the real share of faults is almost surely (95%) below this.</summary>
        public double AtMostPct { get { return Reviewer.AtMostPct(Faults, Count); } }
    }

    /// <summary>Everything known about one mouse.</summary>
    public class MouseReview
    {
        public string Name;
        public DateTime Latest;
        public List<RateReview> Rates = new List<RateReview>();     // fastest first
        public RateReview Best;                                     // the rate it is judged by, or null
        public List<PartReview> Buttons = new List<PartReview>();
        public PartReview Wheel;                                    // null when not checked
        public List<Part> Parts = new List<Part>();                 // polling, buttons and wheel, as far as tested
        public Part Weakest;
        public double Score { get { return Weakest == null ? 0 : Weakest.Grade; } }
        public string Trust = "";
        public string TrustNote = "";
        public List<string> Findings = new List<string>();
        public List<string> ToDo = new List<string>();
        public int Tests { get { return Rates.Sum(r => r.Tests.Count); } }
        public double MovingSec { get { return Rates.Sum(r => r.MovingSec); } }
    }

    /// <summary>Puts all tests of a mouse together, so that one lucky or unlucky test doesn't decide what it is worth.</summary>
    public static class Reviewer
    {
        public const int EnoughTests = 3, PlentyOfTests = 5;

        public static List<MouseReview> Build(List<TestRecord> tests, List<CheckRecord> checks)
        {
            // Tests from before a mouse got its name belong to it too, as long as only one name was ever used.
            var names = new Dictionary<string, HashSet<string>>();
            Action<string, string> note = (device, name) =>
            {
                if (!names.ContainsKey(device)) names[device] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (name != "") names[device].Add(name);
            };
            foreach (TestRecord t in tests) note(t.Device, t.Name);
            foreach (CheckRecord c in checks) note(c.Device, c.Name);
            Func<string, string, string> nameOf = (device, name) =>
                name != "" ? name : names[device].Count == 1 ? names[device].First() : device;

            var mice = new Dictionary<string, MouseReview>(StringComparer.OrdinalIgnoreCase);
            Func<string, DateTime, MouseReview> mouse = (name, when) =>
            {
                MouseReview m;
                if (!mice.TryGetValue(name, out m)) mice[name] = m = new MouseReview { Name = name };
                if (when > m.Latest) m.Latest = when;
                return m;
            };

            foreach (TestRecord t in tests.OrderByDescending(t => t.When))
            {
                if (t.Result.Verdict == Verdict.NotEnough) continue;
                MouseReview m = mouse(nameOf(t.Device, t.Name), t.When);
                RateReview rate = m.Rates.Find(r => r.RateHz == t.Result.RateHz);
                if (rate == null) m.Rates.Add(rate = new RateReview { RateHz = t.Result.RateHz });
                rate.Tests.Add(t);
            }
            foreach (CheckRecord c in checks)
            {
                MouseReview m = mouse(nameOf(c.Device, c.Name), c.When);
                foreach (CheckLine l in c.Lines)
                {
                    PartReview p = c.Kind == "wheel" ? m.Wheel : m.Buttons.Find(b => b.Part == l.Part);
                    if (p == null)
                    {
                        p = new PartReview { Part = l.Part };
                        if (c.Kind == "wheel") m.Wheel = p; else m.Buttons.Add(p);
                    }
                    if (!double.IsNaN(l.HoldMs))
                        p.HoldMs = double.IsNaN(p.HoldMs) ? l.HoldMs : (p.HoldMs * p.Count + l.HoldMs * l.Count) / (p.Count + l.Count);
                    p.Count += l.Count;
                    p.Faults += l.Faults;
                }
            }
            foreach (MouseReview m in mice.Values) Judge(m);
            return mice.Values.OrderByDescending(m => m.Latest).ToList();
        }

        static void Judge(MouseReview m)
        {
            foreach (RateReview r in m.Rates) Sum(r);
            m.Rates.Sort((a, b) => b.RateHz.CompareTo(a.RateHz));
            m.Best = BestRate(m.Rates);

            if (m.Best != null)
                m.Parts.Add(new Part { Name = "Polling", Figure = Hz(m.Best.RateHz), Grade = m.Best.Score,
                    Note = m.Best.Tests.Count == 1 ? "The score of its only test at this rate." : "The middle score of " + m.Best.Tests.Count + " tests at this rate." });
            if (m.Buttons.Count > 0) m.Parts.Add(Faulty("Buttons", "false click", m.Buttons));
            if (m.Wheel != null) m.Parts.Add(Faulty("Wheel", "step the wrong way", new List<PartReview> { m.Wheel }));
            foreach (Part p in m.Parts) if (m.Weakest == null || p.Grade < m.Weakest.Grade) m.Weakest = p;

            Trust(m);
            Findings(m);
            ToDo(m);
        }

        static void Sum(RateReview r)
        {
            List<RunResult> all = r.Tests.ConvertAll(t => t.Result);
            r.Score = Middle(all.Select(x => x.Score));
            r.Lowest = all.Min(x => x.Score);
            r.Highest = all.Max(x => x.Score);
            // Counted over all reports, so a 60 s test weighs six times as much as one of 10 s.
            double due = all.Sum(x => (double)x.Counted + x.Lost);
            r.DeliveredPct = 100 * all.Sum(x => (double)x.Counted) / due;
            r.OnTimePct = 100 * all.Sum(x => (double)x.OnTime) / due;
            r.LowHz = Middle(all.Select(x => x.LowHz));
            r.MovingSec = all.Sum(x => x.MovingSec);
            r.LongestGapMs = all.Max(x => x.LongestGapMs);
            r.Freezes = all.Sum(x => x.Freezes);
            var seconds = all.Select(x => x.WorstSecondPct).Where(x => !double.IsNaN(x)).ToList();
            r.WorstSecondPct = seconds.Count == 0 ? double.NaN : seconds.Min();
            foreach (RunResult x in all) for (int k = 0; k < 3; k++) r.Speeds[k].Add(x.Speeds[k]);
            r.SpreadPct = SpreadPct(all);
        }

        public static double[] SpreadPct(List<RunResult> all)
        {
            var pct = new double[31];
            double total = all.Sum(x => (double)x.Spread.Sum());
            for (int k = 0; k < pct.Length; k++) pct[k] = total == 0 ? 0 : 100 * all.Sum(x => (double)x.Spread[k]) / total;
            return pct;
        }

        /// <summary>The fastest rate that scores about as well as any. Rates with enough tests go before the others.</summary>
        static RateReview BestRate(List<RateReview> rates)
        {
            List<RateReview> pick = rates.FindAll(r => r.Tests.Count >= EnoughTests);
            if (pick.Count == 0) pick = rates;
            if (pick.Count == 0) return null;
            double top = pick.Max(r => r.Score);
            return pick.Where(r => r.Score >= top - 0.5).OrderByDescending(r => r.RateHz).First();
        }

        static Part Faulty(string name, string fault, List<PartReview> parts)
        {
            int count = parts.Sum(p => p.Count), faults = parts.Sum(p => p.Faults);
            var bad = parts.FindAll(p => p.Faults > 0);
            // Like the polling limits, these are our own choice. See README.
            return new Part
            {
                Name = name,
                Figure = Analyzer.Num(faults) + " in " + Analyzer.Num(count),
                Grade = Analyzer.Grade(count == 0 ? 0 : 100.0 * faults / count, 0, 0.2, 1, 3, 10),
                Note = faults == 0 ? "No " + Many(fault) + "."
                    : Analyzer.Num(faults) + " " + (faults == 1 ? fault : Many(fault)) + (name == "Buttons" ? ": " + string.Join(", ", bad.ConvertAll(p => p.Part.ToLowerInvariant()).ToArray()) : "") + "."
            };
        }

        static string Many(string fault) { return fault.StartsWith("step") ? "steps" + fault.Substring(4) : fault + "s"; }

        static void Trust(MouseReview m)
        {
            int n = m.Best == null ? 0 : m.Best.Tests.Count;
            double range = n == 0 ? 0 : m.Best.Highest - m.Best.Lowest;
            m.Trust = n == 0 ? "None yet" : n == 1 ? "First look" : range > 2 ? "It varies" : n < EnoughTests ? "Early" : n < PlentyOfTests ? "Fair" : "Solid";
            m.TrustNote = n == 0 ? "No polling test yet" : n == 1 ? "1 test can be luck"
                : range > 2 ? "Tests differ by " + One(range) + " points" : n + " tests within " + One(range) + " points";
        }

        static void Findings(MouseReview m)
        {
            RateReview b = m.Best;
            if (b != null)
            {
                int n = b.Tests.Count;
                m.Findings.Add("At " + Hz(b.RateHz) + " it scores " + Analyzer.Ten(b.Score) + (n == 1 ? ", going by a single test."
                    : ", the middle of " + n + " tests that went from " + Analyzer.Ten(b.Lowest) + " to " + Analyzer.Ten(b.Highest) + "."));

                string weak;
                int times = Common(b.Tests, out weak);
                if (b.Score < 9 && 2 * times > n)
                    m.Findings.Add("What holds it back is " + weak.ToLowerInvariant() + (n == 1 ? "." : ", the weakest part in " + times + " of " + n + " tests."));

                double kept = 100 * b.LowHz / b.RateHz;
                m.Findings.Add("During the slowest 1% of waits the rate drops to " + Hz(b.LowHz) + ", " + Math.Floor(kept) + "% of what it should be. "
                    + (kept >= 80 ? "That is a small dip." : kept >= 50 ? "That is about one skipped beat at a time." : "Those dips are several beats long."));

                double middle = b.Speeds[1].OnTimePct, fast = b.Speeds[2].OnTimePct;
                if (b.Speeds[2].Counted > 0 && b.Speeds[1].Counted > 0)     // empty when all movement was equally fast
                    m.Findings.Add(fast < middle - 1
                        ? "It loses regularity when you move fast: " + Analyzer.Pct(fast) + " on time, against " + Analyzer.Pct(middle) + " at medium speed."
                        : "Moving fast doesn't upset it: " + Analyzer.Pct(fast) + " on time, against " + Analyzer.Pct(middle) + " at medium speed.");

                foreach (RateReview r in m.Rates)
                {
                    if (r == b || r.Tests.Count < EnoughTests) continue;
                    if (r.RateHz > b.RateHz)
                        m.Findings.Add("Going up to " + Hz(r.RateHz) + " costs " + One(b.Score - r.Score) + " points of regularity.");
                }
            }
            int wrong = m.Rates.Sum(r => r.Tests.Count(t => t.ExpectedHz > 0 && t.Result.RateHz < 0.9 * t.ExpectedHz));
            if (wrong > 0)
                m.Findings.Add("In " + wrong + (wrong == 1 ? " test" : " tests") + " it ran slower than the rate you said it was set to.");

            foreach (PartReview p in m.Buttons)
                if (p.Faults > 0) m.Findings.Add(p.Part + " button: " + p.Faults + (p.Faults == 1 ? " false click in " : " false clicks in ") + Analyzer.Num(p.Count) + ". The switch may be wearing out.");
            if (m.Wheel != null && m.Wheel.Faults > 0)
                m.Findings.Add("The wheel went the wrong way " + (m.Wheel.Faults == 1 ? "once" : m.Wheel.Faults + " times") + " in " + Analyzer.Num(m.Wheel.Count) + " steps.");
        }

        static void ToDo(MouseReview m)
        {
            if (m.Best == null) m.ToDo.Add("Run a polling test. Three or more at the same rate make a fair review.");
            foreach (RateReview r in m.Rates)
            {
                int more = (r == m.Best ? PlentyOfTests : EnoughTests) - r.Tests.Count;
                if (more > 0) m.ToDo.Add("Run " + more + " more polling " + (more == 1 ? "test" : "tests") + " at " + Hz(r.RateHz)
                    + (r == m.Best ? "." : ", so this rate can count too."));
            }
            if (m.Buttons.Count == 0) m.ToDo.Add("Check the buttons.");
            else if (m.Buttons.Sum(p => p.Count) < 100) m.ToDo.Add("Click more. A worn switch may slip only once in 100 clicks.");
            if (m.Wheel == null) m.ToDo.Add("Check the wheel.");
        }

        /// <summary>The part that was weakest most often.</summary>
        static int Common(List<TestRecord> tests, out string name)
        {
            var top = tests.Where(t => t.Result.Weakest != null).GroupBy(t => t.Result.Weakest.Name).OrderByDescending(g => g.Count()).FirstOrDefault();
            name = top == null ? null : top.Key;
            return top == null ? 0 : top.Count();
        }

        static double Middle(IEnumerable<double> values)
        {
            List<double> v = values.OrderBy(x => x).ToList();
            return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
        }

        /// <summary>
        /// The highest real share of faults, in percent, that would still show this few of them in 1 out
        /// of 20 checks (the exact one-sided 95% limit). No faults in 30 clicks still allows almost 10%.
        /// </summary>
        public static double AtMostPct(int faults, int count)
        {
            if (count == 0 || faults >= count) return 100;
            double low = 0, high = 1;
            for (int step = 0; step < 50; step++)
            {
                double p = (low + high) / 2, chance = 0, one = count * Math.Log(1 - p);     // log of the chance of exactly k faults
                for (int k = 0; k <= faults; k++)
                {
                    chance += Math.Exp(one);
                    one += Math.Log((double)(count - k) / (k + 1)) + Math.Log(p / (1 - p));
                }
                if (chance > 0.05) low = p; else high = p;
            }
            return 100 * high;
        }

        public static string Hz(double hz) { return Analyzer.Num(hz) + " Hz"; }
        static string One(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        /// <summary>The review as Markdown, to paste into an article or a forum.</summary>
        public static string AsText(MouseReview m)
        {
            var s = new StringBuilder();
            s.AppendLine("## " + m.Name).AppendLine();
            s.AppendLine("**" + Analyzer.Ten(m.Score) + " out of 10, " + Analyzer.VerdictFor(m.Score).ToString().ToLowerInvariant() + ".** Certainty: "
                + m.Trust.ToLowerInvariant() + " (" + m.TrustNote + ").").AppendLine();
            foreach (string f in m.Findings) s.AppendLine("- " + f);
            if (m.Rates.Count > 0)
            {
                s.AppendLine().AppendLine("| Rate | Tests | Score | Range | Arrived | On time | 1% low | Longest wait |").AppendLine("|---|---|---|---|---|---|---|---|");
                foreach (RateReview r in m.Rates)
                    s.AppendLine("| " + string.Join(" | ", new[] { Hz(r.RateHz), r.Tests.Count.ToString(), Analyzer.Ten(r.Score), Range(r), Analyzer.Pct(r.DeliveredPct),
                        Analyzer.Pct(r.OnTimePct), Hz(r.LowHz), Wait(r) }) + " |");
            }
            if (m.Buttons.Count > 0 || m.Wheel != null)
            {
                s.AppendLine().AppendLine("| Part | Tried | Faults | Real fault rate, 95% sure |").AppendLine("|---|---|---|---|");
                foreach (PartReview p in m.Buttons) s.AppendLine(Line(p));
                if (m.Wheel != null) s.AppendLine(Line(m.Wheel));
            }
            s.AppendLine().AppendLine("Measured with MouseMan: how regularly reports reach Windows, not the delay from a click to the screen.");
            return s.ToString();
        }

        static string Line(PartReview p) { return "| " + p.Part + " | " + Analyzer.Num(p.Count) + " | " + p.Faults + " | " + AtMost(p) + " |"; }
        public static string AtMost(PartReview p) { return "below " + (Math.Ceiling(p.AtMostPct * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "%"; }
        public static string Range(RateReview r) { return r.Tests.Count == 1 ? "–" : Analyzer.Ten(r.Lowest) + " to " + Analyzer.Ten(r.Highest); }
        public static string Wait(RateReview r) { return r.LongestGapMs.ToString("0.0#", CultureInfo.InvariantCulture) + " ms"; }
    }

    /// <summary>Reads all saved tests, and remembers each result so a test is worked out only once.</summary>
    public class ReviewLoader
    {
        readonly Store _store;
        readonly Dictionary<string, TestRecord> _known = new Dictionary<string, TestRecord>();

        public ReviewLoader(Store store) { _store = store; }

        public List<MouseReview> Load()
        {
            lock (_known)
            {
                var tests = new List<TestRecord>();
                foreach (SavedRun saved in _store.List())
                {
                    TestRecord t;
                    string key = saved.Path + "|" + File.GetLastWriteTimeUtc(saved.Path).Ticks;
                    if (!_known.TryGetValue(key, out t)) _known[key] = t = Read(saved.Path);
                    if (t != null) tests.Add(t);
                }
                return Reviewer.Build(tests, _store.Checks());
            }
        }

        static TestRecord Read(string path)
        {
            try
            {
                RunData run = Store.Load(path);
                RunResult r = Analyzer.Analyze(run);
                // Only the figures are needed. Without this, every report of every test would stay in memory.
                r.Waits = new Wait[0];
                r.LostBefore = new int[0];
                return new TestRecord { When = run.When, Device = run.Device, Name = run.Name, ExpectedHz = run.ExpectedHz, Result = r };
            }
            catch (IOException) { return null; }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
            catch (KeyNotFoundException) { return null; }
        }
    }
}
