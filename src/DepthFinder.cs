using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace MouseMan
{
    /// <summary>
    /// Finds the depth of a button in reports nobody has explained to us. The user presses a button a few
    /// times, Windows says when, and the depth is the number that sinks with every press and comes back
    /// after it, with steps in between. An ordinary switch has no such number.
    /// </summary>
    public class DepthFinder
    {
        public const int PressesWanted = 5;
        /// <summary>A press has to be held this long to count. Quick clicks say too little about the depth.</summary>
        public const double SlowMs = 100;
        const int Kept = 4000;
        const double SpacingMs = 4, StillMs = 300;

        /// <summary>Where the depth is, and what it reads at rest and all the way down.</summary>
        public class Field
        {
            public string Kind;                 // which reports have it
            public int At, Size;                // position, and 1 byte, 2 bytes, or -2 for 2 bytes the other way round
            public double Rest, Deep, Clicks;   // Clicks is the reading at which Windows heard a click
            public int Values;                  // how many different depths were seen

            public double Raw(byte[] b) { return Number(b, At, Size); }
            public int Percent(double raw) { return (int)Math.Round(Math.Max(0, Math.Min(1, (raw - Rest) / (Deep - Rest))) * 100); }
            public bool IsIn(string link, byte[] b) { return b.Length >= At + Math.Abs(Size) && Array.IndexOf(Kinds(link, b), Kind) >= 0; }
        }

        class Press { public double From, To = double.MaxValue; }
        class Group
        {
            public List<double> T = new List<double>();
            public List<byte[]> B = new List<byte[]>();

            /// <summary>The reports from this time on, and the one before, which still held then.</summary>
            public Group Since(double ms)
            {
                int from = Math.Max(0, Last(T, ms));
                return new Group { T = T.GetRange(from, T.Count - from), B = B.GetRange(from, B.Count - from) };
            }
        }

        readonly Dictionary<string, Group> _groups = new Dictionary<string, Group>();
        readonly List<Press>[] _presses = { new List<Press>(), new List<Press>() };

        static double Number(byte[] b, int at, int size)
        {
            return size == 1 ? b[at] : size == 2 ? b[at] | b[at + 1] << 8 : b[at] << 8 | b[at + 1];
        }

        /// <summary>
        /// One mouse sends several kinds of report. What tells them apart is usually the report number and
        /// the bytes behind it, but one of those could be the depth itself, so each way is tried.
        /// </summary>
        static string[] Kinds(string link, byte[] b)
        {
            string one = link + "|" + b[0], two = b.Length > 1 ? one + "|" + b[1] : one;
            return new[] { b.Length > 2 ? two + "|" + b[2] : two + "|", two, one };
        }

        public void Hear(string link, double ms, byte[] b)
        {
            foreach (string kind in Kinds(link, b))
            {
                Group g;
                if (!_groups.TryGetValue(kind, out g))
                {
                    if (_groups.Count >= 600) continue;         // a mouse that sends noise must not fill the memory
                    _groups[kind] = g = new Group();
                }
                if (g.T.Count > 0 && ms - g.T[g.T.Count - 1] < SpacingMs) continue;
                if (g.T.Count == Kept) { g.T.RemoveRange(0, Kept / 4); g.B.RemoveRange(0, Kept / 4); }
                g.T.Add(ms);
                g.B.Add(b);
            }
        }

        public void Click(bool right, bool down, double ms)
        {
            List<Press> p = _presses[right ? 1 : 0];
            if (down) p.Add(new Press { From = ms });
            else if (p.Count > 0 && p[p.Count - 1].To == double.MaxValue) p[p.Count - 1].To = ms;
        }

        /// <summary>The depth of a button, or null while nothing follows its presses.</summary>
        public Field Find(bool right)
        {
            List<Press> all = _presses[right ? 1 : 0].FindAll(p => p.To < double.MaxValue);
            int older = all.Count - PressesWanted;
            if (older < 0) return null;
            // Only the last few count, so it does no harm to have clicked wildly before.
            List<Press> presses = all.GetRange(older, PressesWanted);
            if (presses.Exists(p => p.To - p.From < SlowMs)) return null;
            double since = Math.Max(older == 0 ? 0 : all[older - 1].To, presses[0].From - 1000);
            Field best = null;
            foreach (var kv in _groups)
            {
                Group g = kv.Value, finer;
                if (g.T.Count < 15) continue;
                // One kind of report under two names needs one look.
                string first = Array.Find(Kinds(kv.Key.Substring(0, kv.Key.IndexOf('|')), g.B[0]), n => _groups.TryGetValue(n, out finer) && finer.T.Count == g.T.Count);
                if (first != kv.Key) continue;
                g = g.Since(since);
                if (g.T.Count < 15) continue;
                int length = int.MaxValue;
                foreach (byte[] b in g.B) length = Math.Min(length, b.Length);
                foreach (int size in new[] { 1, 2, -2 })
                    for (int at = 1; at + Math.Abs(size) <= length; at++)
                    {
                        Field f = Judge(g, at, size, presses);
                        // More steps is the better reading: the upper half of a number looks like a rough depth too.
                        if (f == null || best != null && f.Values <= best.Values) continue;
                        f.Kind = kv.Key;
                        best = f;
                    }
            }
            return best;
        }

        static Field Judge(Group g, int at, int size, List<Press> presses)
        {
            var v = new double[g.B.Count];
            var values = new HashSet<double>();
            for (int i = 0; i < v.Length; i++) values.Add(v[i] = Number(g.B[i], at, size));
            if (values.Count < 5) return null;          // on and off, or a few settings

            // What it reads just before each press, and in the middle of a click.
            var rests = new List<double>();
            var clicks = new List<double>();
            var down = new List<double>();
            var up = new List<double>();
            foreach (Press p in presses)
            {
                int before = Last(g.T, p.From - StillMs), i = Last(g.T, p.From);
                if (before >= 0) rests.Add(v[before]);
                if (i >= 0 && i + 1 < v.Length && g.T[i + 1] - g.T[i] < 500)
                    clicks.Add(v[i] + (v[i + 1] - v[i]) * (p.From - g.T[i]) / (g.T[i + 1] - g.T[i]));
            }
            int k = 0;
            for (int i = 0; i < v.Length; i++)
            {
                while (k < presses.Count && presses[k].To < g.T[i]) k++;
                (k < presses.Count && g.T[i] >= presses[k].From ? down : up).Add(v[i]);
            }
            if (rests.Count < 3 || clicks.Count < 3 || down.Count < 10 || up.Count < 5) return null;

            double rest = Analyzer.Percentile(rests, 50), middle = Analyzer.Percentile(down, 50);
            bool falls = middle < rest;                 // some count down as the button sinks
            double deep = Analyzer.Percentile(down, falls ? 5 : 95), depth = Math.Abs(deep - rest);
            if (depth < 4) return null;
            foreach (double r in rests) if (Math.Abs(r - rest) > depth / 3) return null;   // does not come back
            if (Above(down, up, falls) < 0.93) return null;
            int between = 0;
            foreach (double x in values) if (Math.Abs(x - rest) > 0.1 * depth && Math.Abs(x - deep) > 0.1 * depth && (x > rest) != (x > deep)) between++;
            if (between < 3) return null;
            if (size != 1 && !BelongTogether(g, at, size, v, rest, depth)) return null;
            return new Field { At = at, Size = size, Rest = rest, Deep = deep, Clicks = Analyzer.Percentile(clicks, 50), Values = values.Count };
        }

        /// <summary>
        /// Whether two neighbouring bytes are one number. If they are, the lower one fills in the steps of
        /// the upper one, so the movement gets smoother. An unrelated byte only adds noise.
        /// </summary>
        static bool BelongTogether(Group g, int at, int size, double[] v, double rest, double depth)
        {
            double both = 0, upper = 0;
            for (int i = 1; i + 1 < v.Length; i++)
            {
                if (Math.Abs(v[i] - rest) < 0.1 * depth || g.T[i + 1] - g.T[i - 1] > 500) continue;
                Func<int, double> high = k => 256 * g.B[k][size == 2 ? at + 1 : at];
                both += Math.Abs(v[i] - (v[i - 1] + v[i + 1]) / 2);
                upper += Math.Abs(high(i) - (high(i - 1) + high(i + 1)) / 2);
            }
            return both < 0.7 * upper;
        }

        /// <summary>The last time not after the given one, or -1.</summary>
        static int Last(List<double> t, double ms)
        {
            int i = t.BinarySearch(ms);
            return i >= 0 ? i : ~i - 1;
        }

        /// <summary>How sure a reading while pressed is deeper than one while not pressed, from 0 to 1.</summary>
        static double Above(List<double> down, List<double> up, bool falls)
        {
            up.Sort();
            double wins = 0;
            foreach (double d in down)
            {
                int less = Count(up, d, false), notMore = Count(up, d, true);
                wins += (falls ? up.Count - notMore : less) + (notMore - less) / 2.0;
            }
            return wins / down.Count / up.Count;
        }

        /// <summary>How many of the sorted numbers are below x, or up to and including x.</summary>
        static int Count(List<double> sorted, double x, bool including)
        {
            int from = 0, to = sorted.Count;
            while (from < to)
            {
                int mid = (from + to) / 2;
                if (sorted[mid] < x || including && sorted[mid] == x) from = mid + 1; else to = mid;
            }
            return from;
        }
    }

    /// <summary>
    /// Listens to what any mouse tells its own software, without sending anything. Windows gives every
    /// program its own copy of these reports, so this works while that software is open and shows the depth.
    /// </summary>
    public class MouseListener
    {
        const int LookAgainMs = 3000;

        class Mouse
        {
            public readonly DepthFinder Finder = new DepthFinder();
            public readonly DepthFinder.Field[] Found = new DepthFinder.Field[2];
            public bool Check;                          // a button was let go, so look again
        }

        readonly Func<List<MouseLink>> _find;
        readonly ManualResetEvent _stop = new ManualResetEvent(false);
        readonly Dictionary<string, Mouse> _mice = new Dictionary<string, Mouse>();
        readonly ConcurrentQueue<Action> _clicks = new ConcurrentQueue<Action>();       // seen by the page, for the listener's thread

        /// <summary>From the listener's own thread: the depths of a mouse whose depth was found.</summary>
        public event Action<double, MouseLink, List<ButtonTravel>> Sampled;

        public MouseListener(Func<List<MouseLink>> find) { _find = find; }

        public void Start()
        {
            var th = new Thread(Run);
            th.IsBackground = true;
            th.Name = "Mouse listener";
            th.Start();
        }

        public void Stop() { _stop.Set(); }

        Mouse Of(string id)
        {
            Mouse m;
            if (!_mice.TryGetValue(id, out m)) _mice[id] = m = new Mouse();
            return m;
        }

        /// <summary>A click that Windows saw.</summary>
        public void Click(string id, bool right, bool down, double ms)
        {
            _clicks.Enqueue(() =>
            {
                Mouse m = Of(id);
                m.Finder.Click(right, down, ms);
                if (!down) m.Check = true;
            });
        }

        void Run()
        {
            var open = new Dictionary<string, KeyValuePair<MouseLink, MouseTalk>>();
            try
            {
                double looked = double.MinValue;
                while (!_stop.WaitOne(0))
                {
                    if (MouseTalk.NowMs() - looked > LookAgainMs)
                    {
                        looked = MouseTalk.NowMs();
                        foreach (MouseLink link in _find())
                        {
                            if (open.ContainsKey(link.Path) || open.Count >= 60) continue;      // Windows waits for 64 things at most
                            try { open[link.Path] = new KeyValuePair<MouseLink, MouseTalk>(link, new MouseTalk(link, _stop)); }
                            catch (IOException) { }                 // its software keeps it to itself
                            catch (UnauthorizedAccessException) { }
                        }
                    }
                    Listen(open);
                }
            }
            finally { foreach (var kv in open.Values) kv.Value.Dispose(); }
        }

        void Listen(Dictionary<string, KeyValuePair<MouseLink, MouseTalk>> open)
        {
            var from = new List<string>();
            var waits = new List<WaitHandle>();
            foreach (string path in new List<string>(open.Keys))
            {
                try { waits.Add(open[path].Value.Waiting); from.Add(path); }
                catch (IOException) { open[path].Value.Dispose(); open.Remove(path); }
            }
            waits.Add(_stop);
            int first = WaitHandle.WaitAny(waits.ToArray(), 100);
            // One busy mouse must not keep the others from being heard, so everyone gets a turn.
            if (first < from.Count)
                for (int i = first; i < from.Count; i++)
                {
                    if (!waits[i].WaitOne(0)) continue;
                    try { Heard(open[from[i]].Key, open[from[i]].Value.Take()); }
                    catch (IOException) { open[from[i]].Value.Dispose(); open.Remove(from[i]); }
                }
            Check();
        }

        void Heard(MouseLink link, byte[] b)
        {
            double now = MouseTalk.NowMs();
            var depths = new List<ButtonTravel>();
            Mouse m = Of(link.Id);
            m.Finder.Hear(link.Path, now, b);
            for (int i = 0; i < 2; i++)
            {
                DepthFinder.Field f = m.Found[i];
                if (f == null || !f.IsIn(link.Path, b)) continue;
                depths.Add(new ButtonTravel
                {
                    Right = i == 1,
                    Scale = TravelScale.Percent,
                    Travel = f.Percent(f.Raw(b)),
                    TravelNote = "of your deepest press",
                    Actuation = f.Percent(f.Clicks),
                    ActuationNote = "measured, from your presses"
                });
            }
            if (depths.Count > 0 && Sampled != null) Sampled(now, link, depths);
        }

        void Check()
        {
            Action click;
            while (_clicks.TryDequeue(out click)) click();
            foreach (Mouse m in _mice.Values)
            {
                if (!m.Check) continue;
                m.Check = false;
                for (int i = 0; i < 2; i++) if (m.Found[i] == null) m.Found[i] = m.Finder.Find(i == 1);
            }
        }
    }
}
