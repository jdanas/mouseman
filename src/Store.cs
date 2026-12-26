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
        public string Name { get; set; }
        /// <summary>The user's own name for it, or else the one it gives itself.</summary>
        public string Mouse { get { return Name == "" ? Device : Name; } }
        public string Label { get; set; }
        public string Rate { get; set; }
        public string Delivered { get; set; }
        public string OnTime { get; set; }
        public string LongestGap { get; set; }
        public string Score { get; set; }
        public string Verdict { get; set; }
        public string WhenText { get { return When.ToString("d MMM yyyy, HH:mm"); } }
    }

    /// <summary>What one button or the wheel did in a check.</summary>
    public class CheckLine
    {
        public string Part;
        public int Count, Faults;
        public double HoldMs = double.NaN;
    }

    /// <summary>A finished button or wheel check.</summary>
    public class CheckRecord
    {
        public string Path, Kind = "", Device = "", Name = "";      // the kind is "buttons" or "wheel"
        public DateTime When = DateTime.Now;
        public List<CheckLine> Lines = new List<CheckLine>();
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

        string SettingsPath { get { return Path.Combine(_folder, "settings.txt"); } }

        /// <summary>Whether dark mode was on last time.</summary>
        public bool Dark
        {
            get
            {
                try { return File.Exists(SettingsPath) && File.ReadAllLines(SettingsPath).Contains("theme=dark"); }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            }
        }

        public void SaveDark(bool dark)
        {
            Directory.CreateDirectory(_folder);
            File.WriteAllText(SettingsPath, "theme=" + (dark ? "dark" : "cherry") + Environment.NewLine);
        }

        public string Save(RunData run, RunResult r)
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, FileName(run.When, run.Name, run.Device) + ".csv");
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                Head(w, "when", run.When.ToString("o", Inv));
                Head(w, "device", run.Device);
                Head(w, "name", run.Name);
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

        /// <summary>When it was and which mouse it was, by the user's own name if there is one, without the characters Windows does not allow in a name.</summary>
        static string FileName(DateTime when, string name, string device)
        {
            string[] parts = (string.IsNullOrEmpty(name) ? device ?? "" : name).Split(Path.GetInvalidFileNameChars().Concat(new[] { ' ' }).ToArray(), StringSplitOptions.RemoveEmptyEntries);
            string mouse = string.Join(" ", parts);
            if (mouse.Length > 60) mouse = mouse.Substring(0, 60);
            return (when.ToString("yyyy-MM-dd HH-mm-ss", Inv) + " " + mouse).TrimEnd(' ', '.');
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
                            Name = Get(h, "name"),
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
                catch (OverflowException) { }
                catch (KeyNotFoundException) { }
            }
            return list.OrderByDescending(x => x.When).ToList();
        }

        /// <summary>Runs saved by 1.0.0 have no score yet. Works it out once, and leaves the file as it is.</summary>
        string OldScore(string path)
        {
            string score;
            lock (_scores) if (_scores.TryGetValue(path, out score)) return score;
            RunResult r = Analyzer.Analyze(Load(path));
            lock (_scores) return _scores[path] = r.Verdict == Verdict.NotEnough ? "–" : Analyzer.Ten(r.Score);
        }

        /// <summary>Saves a button or wheel check. Saving the same one again replaces it.</summary>
        public void SaveCheck(CheckRecord c)
        {
            Directory.CreateDirectory(_folder);
            if (c.Path == null) c.Path = Path.Combine(_folder, FileName(c.When, c.Name, c.Device) + " " + c.Kind + ".csv");
            using (var w = new StreamWriter(c.Path, false, new UTF8Encoding(false)))
            {
                // Not "when", which marks a polling test.
                Head(w, "checked", c.When.ToString("o", Inv));
                Head(w, "kind", c.Kind);
                Head(w, "device", c.Device);
                Head(w, "name", c.Name);
                w.WriteLine("part,count,faults,typical_hold_ms");
                foreach (CheckLine l in c.Lines)
                    w.WriteLine(l.Part + "," + l.Count.ToString(Inv) + "," + l.Faults.ToString(Inv) + ","
                        + (double.IsNaN(l.HoldMs) ? "" : l.HoldMs.ToString("0.0", Inv)));
            }
        }

        /// <summary>All saved button and wheel checks, newest first.</summary>
        public List<CheckRecord> Checks()
        {
            var list = new List<CheckRecord>();
            if (!Directory.Exists(_folder)) return list;
            foreach (string path in Directory.GetFiles(_folder, "*.csv"))
            {
                try
                {
                    using (var reader = new StreamReader(path))
                    {
                        var h = ReadHead(reader);
                        if (!h.ContainsKey("checked")) continue;
                        var c = new CheckRecord { Path = path, When = DateTime.Parse(h["checked"], Inv, DateTimeStyles.RoundtripKind),
                            Kind = Get(h, "kind"), Device = Get(h, "device"), Name = Get(h, "name") };
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            string[] p = line.Split(',');
                            if (p.Length != 4) continue;
                            c.Lines.Add(new CheckLine { Part = p[0], Count = int.Parse(p[1], Inv), Faults = int.Parse(p[2], Inv),
                                HoldMs = p[3] == "" ? double.NaN : double.Parse(p[3], Inv) });
                        }
                        list.Add(c);
                    }
                }
                catch (IOException) { }
                catch (FormatException) { }
                catch (OverflowException) { }
            }
            return list.OrderByDescending(x => x.When).ToList();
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
                    Name = Get(h, "name"),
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
