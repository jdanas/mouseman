using System;
using System.Collections.Generic;
using System.Globalization;

namespace MouseMan
{
    /// <summary>One recorded run: when each report arrived and how far it said the mouse moved.</summary>
    public class RunData
    {
        public string Device = "";
        public string Label = "";
        public DateTime When = DateTime.Now;
        public double DurationSec;
        public int ExpectedHz;          // 0 = the user left it on Auto
        public double[] T = new double[0];   // microseconds from the start of the measurement
        public int[] Dx = new int[0];
        public int[] Dy = new int[0];
    }

    public enum Verdict { NotEnough, Steady, Good, Uneven, Unreliable }

    public class RunResult
    {
        public Verdict Verdict;
        public string Headline = "";
        public string Detail = "";
        public List<string> Tips = new List<string>();

        public double SlotUs;           // detected time between two reports
        public int RateHz;              // detected polling rate, snapped to a standard one when close
        public double AverageHz;        // reports per second while the mouse was moving
        public double MovingSec;
        public int Counted;             // intervals that were judged
        public int OnTime;
        public int Lost;                // report slots that never got a report
        public int Delayed;             // report slots that came late but did come
        public int Freezes;             // long silences in the middle of a fast movement
        public double LongestGapMs;
        public double P99Ms;
        public bool TooSlow;

        // Chart series, one value per bucket. NaN = the mouse was not moving.
        public double BucketSec;
        public double[] BucketRate = new double[0];
        public double[] BucketMaxGapMs = new double[0];

        public double DeliveredPct { get { return Counted == 0 ? 0 : 100.0 * Counted / (Counted + Lost); } }
        public double OnTimePct { get { return Counted == 0 ? 0 : 100.0 * OnTime / (Counted + Lost); } }
    }

    public static class Analyzer
    {
        public static readonly int[] StandardRates = { 125, 250, 500, 1000, 2000, 4000, 8000 };

        // Below this many counts per report the sensor may simply have had nothing to send.
        const double MinCounts = 1.5;
        const double MinMovingSec = 2.0;
        const int MinReports = 100;

        public static RunResult Analyze(RunData run)
        {
            var r = new RunResult();
            double[] t = run.T;
            int n = t.Length;
            if (n < MinReports)
            {
                NotEnough(r);
                return r;
            }

            var dt = new double[n];
            for (int i = 1; i < n; i++) dt[i] = t[i] - t[i - 1];

            var sumMag = new double[n + 1];
            var moving = new List<double>(n);
            for (int i = 0; i < n; i++)
            {
                double m = Math.Sqrt((double)run.Dx[i] * run.Dx[i] + (double)run.Dy[i] * run.Dy[i]);
                sumMag[i + 1] = sumMag[i] + m;
                if (m > 0) moving.Add(m);
            }
            if (moving.Count < MinReports)
            {
                NotEnough(r);
                return r;
            }
            double medianMag = Percentile(moving, 50);

            double slot = DetectSlot(t, dt);
            r.SlotUs = slot;
            r.RateHz = SnapRate(1e6 / slot);

            // Look at about 20 ms of movement on each side of a silence to tell a freeze from a pause.
            int side = Math.Max(3, (int)Math.Round(20000 / slot));
            double pauseUs = Math.Max(20000, 3 * slot);

            var judged = new bool[n];
            double movingUs = 0;
            int slow = 0;
            var intervals = new List<double>(n);

            for (int i = 1; i < n; i++)
            {
                double d = dt[i];
                if (d > 1.5 * slot)
                {
                    bool longGap = d >= pauseUs;
                    int look = longGap ? side : 3;
                    // Skip report i itself: after a gap it can carry all the movement that piled up.
                    double before = MeanMag(sumMag, i - look, i);
                    double after = MeanMag(sumMag, i + 1, i + 1 + look);
                    double weakest = Math.Min(before, after);
                    if (longGap)
                    {
                        if (weakest < MinCounts || weakest < 0.3 * medianMag) continue; // a normal pause
                        r.Freezes++;
                    }
                    else if (weakest < MinCounts)
                    {
                        slow++;
                        continue;
                    }

                    int missing = Math.Max(1, (int)Math.Round(d / slot) - 1);
                    int lost = LostSlots(t, i, missing, slot);
                    r.Lost += lost;
                    r.Delayed += missing - lost;
                }
                else if (d >= 0.5 * slot)
                {
                    r.OnTime++;
                }

                judged[i] = true;
                r.Counted++;
                movingUs += d;
                intervals.Add(d);
                if (d / 1000 > r.LongestGapMs) r.LongestGapMs = d / 1000;
            }

            // A mouse that goes silent mid-swipe and never comes back leaves no interval to judge.
            double tail = run.DurationSec * 1e6 - t[n - 1];
            if (tail > 200000)
            {
                double last = MeanMag(sumMag, n - side, n);
                if (last >= MinCounts && last >= 0.3 * medianMag)
                {
                    r.Freezes++;
                    r.LongestGapMs = Math.Max(r.LongestGapMs, tail / 1000);
                }
            }

            r.MovingSec = movingUs / 1e6;
            r.AverageHz = movingUs > 0 ? r.Counted / (movingUs / 1e6) : 0;
            r.P99Ms = intervals.Count > 0 ? Percentile(intervals, 99) / 1000 : 0;
            r.TooSlow = slow > 0.1 * (r.Counted + slow);
            BuildBuckets(run, r, dt, judged);

            if (r.MovingSec < MinMovingSec && r.Freezes == 0) NotEnough(r);
            else Judge(run, r);
            return r;
        }

        static void NotEnough(RunResult r)
        {
            r.Verdict = Verdict.NotEnough;
            r.Headline = "Not enough movement to judge";
            r.Detail = "Keep the mouse moving in quick circles for the whole test, then run it again.";
        }

        /// <summary>
        /// The time between reports when all is well. Starts from how many reports fit in the busiest
        /// 100 ms windows (immune to bunching), then refines with the intervals near that value.
        /// </summary>
        static double DetectSlot(double[] t, double[] dt)
        {
            int n = t.Length;
            var counts = new List<double>();
            int from = 0;
            while (from < n)
            {
                double end = t[from] + 100000;
                int to = from;
                while (to < n && t[to] < end) to++;
                if (end <= t[n - 1]) counts.Add(to - from);
                from = to;
            }
            double rate = counts.Count > 0
                ? Percentile(counts, 90) * 10
                : (n - 1) / ((t[n - 1] - t[0]) / 1e6);

            // A slowly moved fast mouse skips slots. If plenty of intervals still sit tightly around
            // a faster standard rate, that faster rate is the real one.
            for (int c = StandardRates.Length - 1; c >= 0; c--)
            {
                int hz = StandardRates[c];
                if (hz < rate * 1.3) break;
                double s = 1e6 / hz;
                if (ShareNear(dt, s, 0.15) >= 0.25) { rate = hz; break; }
            }

            double guess = 1e6 / rate;
            var near = new List<double>();
            for (int i = 1; i < n; i++)
                if (dt[i] > 0.7 * guess && dt[i] < 1.3 * guess) near.Add(dt[i]);
            if (near.Count >= 0.2 * (n - 1)) return Percentile(near, 50);

            foreach (int hz in StandardRates)
                if (Math.Abs(hz - rate) <= 0.1 * hz) return 1e6 / hz;
            return guess;
        }

        static double ShareNear(double[] dt, double slot, double tolerance)
        {
            int hit = 0;
            for (int i = 1; i < dt.Length; i++)
                if (Math.Abs(dt[i] - slot) <= tolerance * slot) hit++;
            return (double)hit / (dt.Length - 1);
        }

        public static int SnapRate(double hz)
        {
            foreach (int s in StandardRates)
                if (Math.Abs(hz - s) <= 0.05 * s) return s;
            return (int)Math.Round(hz);
        }

        /// <summary>
        /// How many of the slots skipped by interval i never got a report. If the reports next to the
        /// gap are squeezed together so that the count works out over a wider window, they were only late.
        /// </summary>
        static int LostSlots(double[] t, int i, int missing, double slot)
        {
            int best = missing;
            int ahead = Math.Min(missing, 400) + 3;
            for (int b = 0; b <= 2 && i - 1 - b >= 0; b++)
            {
                for (int f = 0; f <= ahead && i + f < t.Length; f++)
                {
                    double span = t[i + f] - t[i - 1 - b];
                    int lost = (int)Math.Round(span / slot) - (b + f + 1);
                    if (lost < best) best = lost;
                    if (best <= 0) return 0;
                }
            }
            return best;
        }

        /// <summary>Mean counts per report over [from, to), clipped to the recording.</summary>
        static double MeanMag(double[] sum, int from, int to)
        {
            from = Math.Max(0, from);
            to = Math.Min(sum.Length - 1, to);
            return to <= from ? 0 : (sum[to] - sum[from]) / (to - from);
        }

        static void BuildBuckets(RunData run, RunResult r, double[] dt, bool[] judged)
        {
            double width = r.SlotUs > 3000 ? 250000 : 100000;
            r.BucketSec = width / 1e6;
            int count = Math.Max(1, (int)Math.Round(run.DurationSec * 1e6 / width));
            var covered = new double[count];
            var reports = new double[count];
            r.BucketRate = new double[count];
            r.BucketMaxGapMs = new double[count];

            for (int i = 1; i < dt.Length; i++)
            {
                if (!judged[i]) continue;
                double a = run.T[i - 1], b = run.T[i];
                int first = Math.Min(count - 1, (int)(a / width));
                int last = Math.Min(count - 1, (int)(b / width));
                for (int k = first; k <= last; k++)
                {
                    double part = Math.Min(b, (k + 1) * width) - Math.Max(a, k * width);
                    if (part <= 0) continue;
                    covered[k] += part;
                    // Spread the report over the time it covers, so slow rates don't look jumpy.
                    reports[k] += dt[i] > 0 ? part / dt[i] : 0;
                    r.BucketMaxGapMs[k] = Math.Max(r.BucketMaxGapMs[k], dt[i] / 1000);
                }
            }
            for (int k = 0; k < count; k++)
            {
                if (covered[k] < 0.5 * width)
                {
                    r.BucketRate[k] = double.NaN;
                    r.BucketMaxGapMs[k] = double.NaN;
                }
                else r.BucketRate[k] = reports[k] / (covered[k] / 1e6);
            }
        }

        static void Judge(RunData run, RunResult r)
        {
            double delivered = r.DeliveredPct, onTime = r.OnTimePct;

            // These limits are MouseMan's own choice, not an industry standard. See README.
            if (r.Freezes == 0 && delivered >= 99.9 && onTime >= 99) r.Verdict = Verdict.Steady;
            else if (r.Freezes == 0 && delivered >= 99 && onTime >= 95) r.Verdict = Verdict.Good;
            else if (r.Freezes <= 1 && delivered >= 95 && onTime >= 85) r.Verdict = Verdict.Uneven;
            else r.Verdict = Verdict.Unreliable;

            string hz = Num(r.RateHz) + " Hz";
            bool wrongRate = run.ExpectedHz > 0 && Math.Abs(r.RateHz - run.ExpectedHz) > 0.1 * run.ExpectedHz;

            if (wrongRate)
            {
                r.Headline = "Polling at " + hz + ", not " + Num(run.ExpectedHz) + " Hz";
                if (r.RateHz < run.ExpectedHz && r.Verdict < Verdict.Uneven) r.Verdict = Verdict.Uneven;
            }
            else if (r.Verdict == Verdict.Steady) r.Headline = "Steady at " + hz;
            else if (r.Verdict == Verdict.Good) r.Headline = "Good at " + hz + ", with small hiccups";
            else if (r.Verdict == Verdict.Uneven) r.Headline = "Uneven at " + hz;
            else r.Headline = "Unreliable at " + hz;

            r.Detail = Pct(delivered) + " of reports arrived and " + Pct(onTime) + " were on time, over "
                + r.MovingSec.ToString("0.0", CultureInfo.InvariantCulture) + " s of movement.";

            if (r.TooSlow)
                r.Tips.Add("You moved slowly for part of the test, so the mouse had nothing to send at times. Move faster or raise the DPI for a clearer result.");
            if (wrongRate && r.RateHz < run.ExpectedHz)
                r.Tips.Add("Check the rate set in the mouse's own software. For 2,000 Hz and up, the receiver usually has to support it too.");
            if (r.Freezes > 0)
                r.Tips.Add("The mouse went silent mid-movement " + (r.Freezes == 1 ? "once" : r.Freezes + " times")
                    + ". Lifting the mouse looks the same, so rule that out first. If it is wireless, charge it and move the receiver closer, then test again.");
            if (r.Verdict >= Verdict.Uneven && (r.Lost > 0 || r.Delayed > 0))
            {
                if (r.Lost >= r.Delayed)
                    r.Tips.Add("Most of the trouble is reports that never came. That usually points to the mouse, its radio link or the USB port. Try another port, or the cable.");
                else
                    r.Tips.Add("Most late reports did arrive, bunched together. That usually points to the PC being busy. Close games and heavy apps, then test again.");
            }
            if (r.Verdict >= Verdict.Uneven && r.RateHz >= 4000)
                r.Tips.Add("Rates of 4,000 Hz and up are hard on any PC. Test at 1,000 Hz too: if that is steady, the mouse itself is likely fine.");
            if (r.Tips.Count == 0)
                r.Tips.Add("Nothing here needs fixing. Run it again after changing a port, rate or cable to compare.");
        }

        public static string Num(double v) { return v.ToString("#,0", CultureInfo.InvariantCulture); }

        /// <summary>Rounds down, so 99.96% never shows as a perfect 100%.</summary>
        public static string Pct(double v)
        {
            return (Math.Floor(v * 10 + 1e-9) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }

        public static double Percentile(List<double> values, double p)
        {
            var a = values.ToArray();
            Array.Sort(a);
            int k = (int)Math.Ceiling(p / 100 * a.Length) - 1;
            return a[Math.Max(0, Math.Min(a.Length - 1, k))];
        }
    }
}
