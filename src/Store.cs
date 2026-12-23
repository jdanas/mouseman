using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace MouseMan
{
    /// <summary>What the History page shows for a saved run.</summary>
    public class SavedRun
    {
        public string Path { get; set; }
        public DateTime When { get; set; }
        public string Device { get; set; }
        public string Label { get; set; }
        public string Rate { get; set; }
        public string Delivered { get; set; }
        public string OnTime { get; set; }
        public string LongestGap { get; set; }
        public string Score { get; set; }
        public string Verdict { get; set; }
        public string WhenText { get { return When.ToString("d MMM yyyy, HH:mm"); } }
    }

    /// <summary>
    /// One CSV per run in Documents\MouseMan. The summary sits in "# key=value" lines on top, so the
    /// history list never has to read a whole recording.
    /// </summary>
    public class Store
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        readonly string _folder;
        readonly Dictionary<string, string> _scores = new Dictionary<string, string>();

        public Store(string folder) { _folder = folder; }

        public static Store Default()
        {
            return new Store(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "MouseMan"));
        }

        public string Folder { get { return _folder; } }

        public string Save(RunData run, RunResult r)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, FileName(run) + ".csv");
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                Head(w, "when", run.When.ToString("o", Inv));
                Head(w, "device", run.Device);
                Head(w, "label", run.Label);
                Head(w, "duration_s", run.DurationSec.ToString(Inv));
                Head(w, "expected_hz", run.ExpectedHz.ToString(Inv));
                bool judged = r.Verdict != Verdict.NotEnough;
                Head(w, "verdict", judged ? r.Verdict.ToString() : "Not enough movement");
                Head(w, "score", judged ? Analyzer.Ten(r.Score) : "–");
                Head(w, "rate", judged ? Analyzer.Num(r.RateHz) + " Hz" : "–");
                Head(w, "delivered", judged ? Analyzer.Pct(r.DeliveredPct) : "–");
                Head(w, "on_time", judged ? Analyzer.Pct(r.OnTimePct) : "–");
                Head(w, "longest_gap", judged ? r.LongestGapMs.ToString("0.00", Inv) + " ms" : "–");
                w.WriteLine("time_us,dx,dy");
                for (int i = 0; i < run.T.Length; i++)
                {
                    w.Write(run.T[i].ToString("0.0", Inv));
                    w.Write(',');
                    w.Write(run.Dx[i].ToString(Inv));
                    w.Write(',');
                    w.WriteLine(run.Dy[i].ToString(Inv));
                }
            }
            return path;
        }

        /// <summary>When the test was and which mouse it was, without the characters Windows does not allow in a name.</summary>
        static string FileName(RunData run)
        {
            string[] parts = (run.Device ?? "").Split(Path.GetInvalidFileNameChars().Concat(new[] { ' ' }).ToArray(), StringSplitOptions.RemoveEmptyEntries);
            string mouse = string.Join(" ", parts);
            if (mouse.Length > 60) mouse = mouse.Substring(0, 60);
            return (run.When.ToString("yyyy-MM-dd HH-mm-ss", Inv) + " " + mouse).TrimEnd(' ', '.');
        }

        static void Head(TextWriter w, string key, string value)
        {
            w.WriteLine("# " + key + "=" + (value ?? "").Replace('\r', ' ').Replace('\n', ' '));
        }

        /// <summary>All saved runs, newest first. Files that are not ours are skipped.</summary>
        public List<SavedRun> List()
        {
            var list = new List<SavedRun>();
            if (!Directory.Exists(_folder)) return list;
            foreach (string path in Directory.GetFiles(_folder, "*.csv"))
            {
                try
                {
                    using (var reader = new StreamReader(path))
                    {
                        var h = ReadHead(reader);
                        if (!h.ContainsKey("when")) continue;
                        list.Add(new SavedRun
                        {
                            Path = path,
                            When = DateTime.Parse(h["when"], Inv, DateTimeStyles.RoundtripKind),
                            Device = Get(h, "device"),
                            Label = Get(h, "label"),
                            Rate = Get(h, "rate"),
                            Delivered = Get(h, "delivered"),
                            OnTime = Get(h, "on_time"),
                            LongestGap = Get(h, "longest_gap"),
                            Score = h.ContainsKey("score") ? h["score"] : OldScore(path),
                            Verdict = Get(h, "verdict")
                        });
                    }
                }
                catch (IOException) { }
                catch (FormatException) { }
                catch (KeyNotFoundException) { }
            }
            return list.OrderByDescending(x => x.When).ToList();
        }

        /// <summary>Runs saved by 1.0.0 have no score yet. Works it out once, and leaves the file as it is.</summary>
        string OldScore(string path)
        {
            string score;
            if (_scores.TryGetValue(path, out score)) return score;
            RunResult r = Analyzer.Analyze(Load(path));
            return _scores[path] = r.Verdict == Verdict.NotEnough ? "–" : Analyzer.Ten(r.Score);
        }

        public static RunData Load(string path)
        {
            using (var reader = new StreamReader(path))
            {
                var h = ReadHead(reader);   // also consumes the column names
                var t = new List<double>();
                var dx = new List<int>();
                var dy = new List<int>();
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] c = line.Split(',');
                    if (c.Length != 3) continue;
                    t.Add(double.Parse(c[0], Inv));
                    dx.Add(int.Parse(c[1], Inv));
                    dy.Add(int.Parse(c[2], Inv));
                }
                return new RunData
                {
                    When = DateTime.Parse(h["when"], Inv, DateTimeStyles.RoundtripKind),
                    Device = Get(h, "device"),
                    Label = Get(h, "label"),
                    DurationSec = double.Parse(h["duration_s"], Inv),
                    ExpectedHz = int.Parse(h["expected_hz"], Inv),
                    T = t.ToArray(),
                    Dx = dx.ToArray(),
                    Dy = dy.ToArray()
                };
            }
        }

        static Dictionary<string, string> ReadHead(TextReader reader)
        {
            var h = new Dictionary<string, string>();
            string line;
            while ((line = reader.ReadLine()) != null && line.StartsWith("# "))
            {
                int eq = line.IndexOf('=');
                if (eq > 2) h[line.Substring(2, eq - 2)] = line.Substring(eq + 1);
            }
            return h;
        }

        static string Get(Dictionary<string, string> h, string key)
        {
            string v;
            return h.TryGetValue(key, out v) ? v : "";
        }
    }
}
