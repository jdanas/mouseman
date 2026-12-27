using System;
using System.Collections.Generic;
using System.Globalization;

namespace MouseMan
{
    /// <summary>One recorded run: when each report arrived and how far it said the mouse moved.</summary>
    public class RunData
    {
        public string Device = "";
        public string Name = "";        // what the user calls this mouse, or empty
        public string Label = "";
        public DateTime When = DateTime.Now;
        public double DurationSec;
        public int ExpectedHz;          // 0 = the user left it on Auto
        public double[] T = new double[0];   // microseconds from the start of the measurement
        public int[] Dx = new int[0];
        public int[] Dy = new int[0];
    }

    public enum Verdict { NotEnough, Steady, Good, Uneven, Unreliable }

    /// <summary>What the wait before a report says.</summary>
    public enum Wait : byte { None, Paused, TooSlow, Early, OnTime, Late, Freeze }

    /// <summary>One thing the score looks at, graded from 0 to 10.</summary>
    public class Part
    {
        public string Name, Figure, Note;
        public double Grade;
    }

    /// <summary>The reports sent while the mouse moved at about one speed.</summary>
    public class Band
    {
        public int Counted, OnTime, Lost;
        public double OnTimePct { get { return Counted == 0 ? 0 : 100.0 * OnTime / (Counted + Lost); } }
        public void Add(Band b) { Counted += b.Counted; OnTime += b.OnTime; Lost += b.Lost; }
    }

    /// <summary>The numbers for one short stretch of a run.</summary>
    public class Moment
    {
        public double FromSec, ToSec;
        public double FocusSec;         // the middle of the wait it was opened for
        public int Reports, Late, Early, Lost;
        public double ShortestMs, TypicalMs, LongestMs;
        public double CountsPerSec;     // how fast the mouse was moving
    }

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
        public double LongestAtSec;     // when the longest wait ended
        public double TypicalMs;        // the median wait
        public double P99Ms;
        public double P999Ms;
        public double DriftMs;          // how far a wait typically is from the expected one
        public int Early;               // squeezed in behind another report
        public int Late;                // came after a gap
        public double CleanPct;         // share of the moving time slices with nothing late or missing

        public double LowHz;            // the rate during the slowest 1% of waits
        public double WorstSecondPct;   // reports on time in the worst second, or NaN when no second was full
        public double WorstSecondAt;
        public int MostLost;            // the most reports missing in a row
        public double FastCountsPerSec; // how fast the quickest movement was
        /// <summary>How many waits were 0, 0.1, 0.2 ... times the expected one. The last one is 3 times or more.</summary>
        public int[] Spread = new int[31];
        /// <summary>The slowest, middle and fastest third of the movement.</summary>
        public Band[] Speeds = { new Band(), new Band(), new Band() };

        // One entry per report: how the wait before it went, and how many reports never came in it.
        public Wait[] Waits = new Wait[0];
        public int[] LostBefore = new int[0];
        public List<int> Worst = new List<int>();   // the reports with the longest waits, longest first
        public bool TooSlow;

        // The score is the lowest part, so one weakness can't hide behind the rest.
        public List<Part> Parts = new List<Part>();
        public Part Weakest;
        public double Score { get { return Weakest == null ? 0 : Weakest.Grade; } }
        public double DriftPct { get { return SlotUs == 0 ? 0 : 100000 * DriftMs / SlotUs; } }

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
        // What to aim for instead, with some room for the slower parts of a circle.
        const double AimCounts = 2;
        const double MinMovingSec = 2.0;
        const int MinReports = 100;

        public static RunResult Analyze(RunData run)
        {
            var r = new RunResult();
            double[] t = run.T;
            int n = t.Length;
            r.Waits = new Wait[n];
            r.LostBefore = new int[n];
            if (n < MinReports || t[n - 1] == t[0])     // a damaged file can have the same time everywhere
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

            // A slow mouse skips reports because it has nothing to send, and a lost one looks the same. A few
            // skips can't hide much. With more of them, nothing that slow is judged: counting only the reports
            // that did come would make any mouse look good.
            const int Near = 3;
            var slowAt = new bool[n];
            double skipped = 0, activeUs = 0;
            for (int i = 1; i < n; i++)
            {
                if (dt[i] >= pauseUs) continue;
                activeUs += dt[i];
                slowAt[i] = Math.Min(MeanMag(sumMag, i - Near, i), MeanMag(sumMag, i + 1, i + 1 + Near)) < MinCounts;
                if (slowAt[i] && dt[i] > 1.5 * slot) skipped += Math.Max(1, Math.Round(dt[i] / slot) - 1);
            }
            bool leaveOutSlow = skipped > 0.001 * (n - 1 + skipped);

            var judged = new bool[n];
            double movingUs = 0;
            int slow = 0;
            var intervals = new List<double>(n);

            for (int i = 1; i < n; i++)
            {
                double d = dt[i];
                if (slowAt[i] && (leaveOutSlow || d > 1.5 * slot))
                {
                    slow++;
                    r.Waits[i] = Wait.TooSlow;
                    continue;
                }
                if (d > 1.5 * slot)
                {
                    if (d >= pauseUs)
                    {
                        // Skip report i itself: after a gap it can carry all the movement that piled up.
                        double weakest = Math.Min(MeanMag(sumMag, i - side, i), MeanMag(sumMag, i + 1, i + 1 + side));
                        if (weakest < MinCounts || weakest < 0.3 * medianMag)
                        {
                            r.Waits[i] = Wait.Paused;
                            continue;
                        }
                    }

                    int missing = Math.Max(1, (int)Math.Round(d / slot) - 1);
                    int lost = LostSlots(t, i, missing, slot);
                    r.Lost += lost;
                    r.Delayed += missing - lost;
                    r.LostBefore[i] = lost;
                    r.Late++;
                    // Reports that came late were sent on time, so the mouse was not silent for their slots.
                    bool freeze = d - (missing - lost) * slot >= pauseUs;
                    if (freeze) r.Freezes++;
                    r.Waits[i] = freeze ? Wait.Freeze : Wait.Late;
                }
                else if (d >= 0.5 * slot)
                {
                    r.OnTime++;
                    r.Waits[i] = Wait.OnTime;
                }
                else
                {
                    r.Early++;
                    r.Waits[i] = Wait.Early;
                }

                judged[i] = true;
                r.Counted++;
                movingUs += d;
                intervals.Add(d);
                if (d / 1000 > r.LongestGapMs) { r.LongestGapMs = d / 1000; r.LongestAtSec = t[i] / 1e6; }
            }

            // A mouse that goes silent mid-swipe and never comes back leaves no interval to judge.
            double tail = run.DurationSec * 1e6 - t[n - 1];
            if (tail > 200000)
            {
                double last = MeanMag(sumMag, n - side, n);
                if (last >= MinCounts && last >= 0.3 * medianMag)
                {
                    r.Freezes++;
                    if (tail / 1000 > r.LongestGapMs) { r.LongestGapMs = tail / 1000; r.LongestAtSec = run.DurationSec; }
                }
            }

            r.MovingSec = movingUs / 1e6;
            r.AverageHz = movingUs > 0 ? r.Counted / (movingUs / 1e6) : 0;
            if (intervals.Count > 0)
            {
                r.TypicalMs = Percentile(intervals, 50) / 1000;
                r.P99Ms = Percentile(intervals, 99) / 1000;
                r.P999Ms = Percentile(intervals, 99.9) / 1000;
                r.DriftMs = Percentile(intervals.ConvertAll(d => Math.Abs(d - slot)), 50) / 1000;
            }
            r.Worst = FindWorst(t, r);
            Describe(run, r, sumMag, side, intervals);
            r.TooSlow = slow > 0.1 * (r.Counted + slow);
            BuildBuckets(run, r, dt, judged);
            int slices = 0, clean = 0;
            foreach (double ms in r.BucketMaxGapMs)
            {
                if (double.IsNaN(ms)) continue;
                slices++;
                if (ms <= 1.5 * slot / 1000) clean++;
            }
            r.CleanPct = slices == 0 ? 0 : 100.0 * clean / slices;

            if (r.MovingSec < MinMovingSec && r.Freezes == 0)
            {
                if (r.TooSlow && activeUs / 1e6 >= MinMovingSec) TooSlow(r, sumMag[n] / (activeUs / 1e6));
                else NotEnough(r);
            }
            else Judge(run, r);
            return r;
        }

        /// <summary>The figures that don't count towards the score but say what kind of trouble there was.</summary>
        static void Describe(RunData run, RunResult r, double[] sumMag, int side, List<double> intervals)
        {
            double[] t = run.T;
            int n = t.Length;
            if (intervals.Count == 0) return;

            var slowest = new List<double>(intervals);
            slowest.Sort();
            int few = Math.Max(1, (int)Math.Ceiling(slowest.Count / 100.0));
            double sum = 0;
            for (int i = slowest.Count - few; i < slowest.Count; i++) sum += slowest[i];
            r.LowHz = 1e6 * few / sum;

            // The speed around each report: how far a usual report moves, in blocks of about 40 ms. Movement
            // divided by time would call every stretch with missing reports slow, and so hide them there.
            var speed = new double[n];
            for (int from = 0; from < n; from += 2 * side)
            {
                int to = Math.Min(n, from + 2 * side);
                var block = new double[to - from];
                for (int i = from; i < to; i++) block[i - from] = sumMag[i + 1] - sumMag[i];
                Array.Sort(block);
                int cut = block.Length / 4;
                double usual = 0;
                for (int k = cut; k < block.Length - cut; k++) usual += block[k];
                usual = usual / (block.Length - 2 * cut) * 1e6 / r.SlotUs;
                for (int i = from; i < to; i++) speed[i] = usual;
            }
            var speeds = new List<double>(n);
            for (int i = 1; i < n; i++)
            {
                if (r.Waits[i] < Wait.Early) continue;
                speeds.Add(speed[i]);
                r.Spread[(int)Math.Min(30, Math.Round((t[i] - t[i - 1]) / r.SlotUs * 10))]++;
                r.MostLost = Math.Max(r.MostLost, r.LostBefore[i]);
            }
            r.FastCountsPerSec = Percentile(speeds, 99);
            double low = Percentile(speeds, 100 / 3.0), high = Percentile(speeds, 200 / 3.0);

            var seconds = new Band[Math.Max(1, (int)Math.Ceiling(run.DurationSec))];
            for (int k = 0; k < seconds.Length; k++) seconds[k] = new Band();
            for (int i = 1; i < n; i++)
            {
                if (r.Waits[i] < Wait.Early) continue;
                var one = new Band { Counted = 1, OnTime = r.Waits[i] == Wait.OnTime ? 1 : 0, Lost = r.LostBefore[i] };
                r.Speeds[speed[i] <= low ? 0 : speed[i] <= high ? 1 : 2].Add(one);
                seconds[Math.Min(seconds.Length - 1, (int)(t[i] / 1e6))].Add(one);
            }
            r.WorstSecondPct = double.NaN;
            for (int k = 0; k < seconds.Length; k++)
            {
                // A second in which the hand mostly rested has too few reports to say anything.
                if (seconds[k].Counted + seconds[k].Lost < 0.5e6 / r.SlotUs) continue;
                if (seconds[k].OnTimePct >= r.WorstSecondPct) continue;
                r.WorstSecondPct = seconds[k].OnTimePct;
                r.WorstSecondAt = k;
            }
        }

        /// <summary>A stretch this long holds that many reports when all is well.</summary>
        public static double MomentSec(RunResult r, int reports) { return reports * r.SlotUs / 1e6; }

        /// <summary>The five longest late waits, far enough apart to be separate events.</summary>
        static List<int> FindWorst(double[] t, RunResult r)
        {
            var late = new List<int>();
            for (int i = 1; i < t.Length; i++) if (r.Waits[i] == Wait.Late || r.Waits[i] == Wait.Freeze) late.Add(i);
            late.Sort((a, b) => (t[b] - t[b - 1]).CompareTo(t[a] - t[a - 1]));
            var worst = new List<int>();
            foreach (int i in late)
            {
                if (worst.Exists(w => Math.Abs(t[w] - t[i]) < MomentSec(r, 100) * 1e6)) continue;
                worst.Add(i);
                if (worst.Count == 5) break;
            }
            return worst;
        }

        /// <summary>The first report at or after a time in microseconds.</summary>
        public static int FirstAt(double[] t, double us)
        {
            int i = Array.BinarySearch(t, us);
            return i >= 0 ? i : ~i;
        }

        /// <summary>
        /// The stretch around the longest judged wait between two times, or around their middle when
        /// nothing there was judged. Long enough to show that whole wait.
        /// </summary>
        public static Moment Around(RunData run, RunResult r, double fromSec, double toSec, int reports)
        {
            double[] t = run.T;
            double length = MomentSec(r, reports) * 1e6, middle = (fromSec + toSec) / 2 * 1e6, longest = 0;
            int end = Math.Min(t.Length - 1, FirstAt(t, toSec * 1e6));      // a wait can end just after
            for (int i = Math.Max(1, FirstAt(t, fromSec * 1e6)); i <= end; i++)
            {
                double d = t[i] - t[i - 1];
                if (r.Waits[i] < Wait.Early || d <= longest) continue;
                longest = d;
                middle = (t[i] + t[i - 1]) / 2;
            }
            length = Math.Max(length, 1.5 * longest);
            Moment m = Look(run, r, (middle - length / 2) / 1e6, length / 1e6);
            m.FocusSec = middle / 1e6;
            return m;
        }

        /// <summary>The numbers for a stretch, moved inside the run if it sticks out.</summary>
        public static Moment Look(RunData run, RunResult r, double fromSec, double lengthSec)
        {
            lengthSec = Math.Min(lengthSec, run.DurationSec);
            fromSec = Math.Max(0, Math.Min(run.DurationSec - lengthSec, fromSec));
            var m = new Moment { FromSec = fromSec, ToSec = fromSec + lengthSec, FocusSec = fromSec + lengthSec / 2 };
            var waits = new List<double>();
            double counts = 0;
            for (int i = FirstAt(run.T, m.FromSec * 1e6); i < run.T.Length && run.T[i] < m.ToSec * 1e6; i++)
            {
                m.Reports++;
                m.Lost += r.LostBefore[i];
                counts += Math.Sqrt((double)run.Dx[i] * run.Dx[i] + (double)run.Dy[i] * run.Dy[i]);
                if (r.Waits[i] == Wait.Late || r.Waits[i] == Wait.Freeze) m.Late++;
                if (r.Waits[i] == Wait.Early) m.Early++;
                if (r.Waits[i] >= Wait.Early) waits.Add((run.T[i] - run.T[i - 1]) / 1000);
            }
            m.CountsPerSec = counts / lengthSec;
            if (waits.Count > 0)
            {
                m.ShortestMs = Percentile(waits, 0);
                m.TypicalMs = Percentile(waits, 50);
                m.LongestMs = Percentile(waits, 100);
            }
            return m;
        }

        static void NotEnough(RunResult r)
        {
            r.Verdict = Verdict.NotEnough;
            r.Headline = "Not enough movement to judge";
            r.Detail = "Keep the mouse moving in quick circles for the whole test, then run it again.";
        }

        /// <summary>There was enough movement, but too little of it was fast enough to tell a lost report from one that was never sent.</summary>
        static void TooSlow(RunResult r, double countsPerSec)
        {
            double aim = AimCounts * r.RateHz;
            r.Verdict = Verdict.NotEnough;
            r.Headline = "Moved too slowly to judge";
            r.Detail = "You moved at about " + Num(countsPerSec) + " counts per second. At " + Num(r.RateHz) + " Hz, aim for "
                + Num(aim) + " or more.";
            r.Tips.Add(countsPerSec < aim
                ? "Move " + (Math.Ceiling(aim / countsPerSec * 10) / 10).ToString("0.0", CultureInfo.InvariantCulture) + " times as fast, or raise the DPI by as much."
                : "Keep the same speed all the way around, or raise the DPI.");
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
            // More keep coming while the PC works through the late ones, so look a quarter further than the gap.
            int ahead = missing + missing / 4 + 3;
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
            r.Parts.Add(new Part { Name = "Delivery", Figure = Pct(delivered), Grade = DeliveryGrade(delivered),
                Note = r.Lost == 0 ? "No report went missing." : Num(r.Lost) + (r.Lost == 1 ? " report" : " reports") + " never came." });
            r.Parts.Add(new Part { Name = "Timing", Figure = Pct(onTime), Grade = TimingGrade(onTime),
                Note = "Within half a beat of when it was due." });
            r.Parts.Add(new Part { Name = "Rhythm", Figure = Pct(100 - r.DriftPct), Grade = Grade(r.DriftPct, 0, 10, 25, 40, 50),
                Note = "How closely the gaps between reports match each other." });
            r.Parts.Add(new Part { Name = "Freezes", Figure = Num(r.Freezes), Grade = FreezeGrade(r.Freezes, run.DurationSec),
                Note = r.Freezes == 0 ? "It never went silent mid-movement." : "Times it went silent mid-movement." });
            foreach (Part p in r.Parts) if (r.Weakest == null || p.Grade < r.Weakest.Grade) r.Weakest = p;
            r.Verdict = VerdictFor(r.Score);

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
                r.Tips.Add("You moved slowly for part of the test. That part was left out, because a slow mouse has nothing to send at times. Move faster or raise the DPI for a clearer result.");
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
            if (r.Verdict >= Verdict.Uneven && r.Weakest.Name == "Rhythm")
                r.Tips.Add("Reports arrive, but the gaps between them keep changing. Try another USB port and close heavy apps, then test again.");
            if (r.Verdict >= Verdict.Uneven && r.RateHz >= 4000)
                r.Tips.Add("Rates of 4,000 Hz and up are hard on any PC. Test at 1,000 Hz too: if that is steady, the mouse itself is likely fine.");
            if (r.Tips.Count == 0)
                r.Tips.Add("Nothing here needs fixing. Run it again after changing a port, rate or cable to compare.");
        }

        public static Verdict VerdictFor(double score)
        {
            return score >= 9 ? Verdict.Steady : score >= 7 ? Verdict.Good : score >= 4 ? Verdict.Uneven : Verdict.Unreliable;
        }

        public static double DeliveryGrade(double pct) { return Grade(pct, 100, 99.9, 99, 95, 80); }
        public static double TimingGrade(double pct) { return Grade(pct, 100, 99, 95, 85, 50); }

        /// <summary>By how many there were in every 10 s, so a longer test isn't judged harder. A single one always costs as much as one in 10 s.</summary>
        public static double FreezeGrade(int freezes, double durationSec)
        {
            return Grade(freezes == 0 ? 0 : Math.Max(1, freezes / Math.Max(1, durationSec / 10)), 0, 0.1, 0.5, 1, 4);
        }

        /// <summary>Turns a figure into 0 to 10, given the figures that earn a 10, 9, 7, 4 and 0.</summary>
        public static double Grade(double v, params double[] at)
        {
            double[] marks = { 10, 9, 7, 4, 0 };
            int up = Math.Sign(at[0] - at[4]);
            for (int k = 1; k < 5; k++)
                if ((v - at[k]) * up >= 0)
                    return marks[k] + (marks[k - 1] - marks[k]) * Math.Min(1, (v - at[k]) / (at[k - 1] - at[k]));
            return 0;
        }

        /// <summary>Rounds down, so only a perfect 10 shows as 10.</summary>
        public static string Ten(double grade)
        {
            return (Math.Floor(grade * 10 + 1e-9) / 10).ToString("0.0", CultureInfo.InvariantCulture);
        }

        public static string Num(double v) { return v.ToString("#,0", CultureInfo.InvariantCulture); }

        /// <summary>Rounds down, so 99.96% never shows as a perfect 100%.</summary>
        public static string Pct(double v)
        {
            return (Math.Floor(v * 10 + 1e-9) / 10).ToString("0.0", CultureInfo.InvariantCulture) + "%";
        }

        /// <summary>A share that never hides a few bad reports behind 0.0%.</summary>
        public static string Share(int part, int whole)
        {
            double v = whole == 0 ? 0 : 100.0 * part / whole;
            return v > 0 && v < 0.1 ? "<0.1%" : Pct(v);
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
