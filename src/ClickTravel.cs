using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace MouseMan
{
    /// <summary>What a mouse measures its button depth in.</summary>
    public class TravelScale
    {
        public readonly int Full;       // the depth at the bottom of the picture
        public readonly string Unit;
        readonly double _per;           // steps in one unit
        readonly string _format;

        TravelScale(int full, string unit, double per, string format) { Full = full; Unit = unit; _per = per; _format = format; }

        /// <summary>In thousandths of a millimetre.</summary>
        public static TravelScale Micrometres(int full) { return new TravelScale(full, "mm", 1000, "0.00"); }
        public static TravelScale Steps(int full) { return new TravelScale(full, "of " + full, 1, "0"); }
        /// <summary>For a mouse whose own scale is unknown: from rest to the deepest it went.</summary>
        public static readonly TravelScale Percent = new TravelScale(100, "%", 1, "0");

        public string Figure(int travel) { return (travel / _per).ToString(_format, CultureInfo.InvariantCulture); }
        public string Text(int travel) { return Figure(travel) + (Unit == "%" ? "" : " ") + Unit; }
    }

    /// <summary>How far one button is pressed, and how it is set. Distances are in steps of the scale.</summary>
    public class ButtonTravel
    {
        public bool Right;
        public TravelScale Scale;
        public int Travel;
        public int Actuation;           // where it clicks, or 0 if unknown
        public string TravelNote = "", ActuationNote = "";
        public string Rapid;            // "On" or "Off", or null if the mouse does not say
        public string RapidNote = "";
        public string NoDepth;          // why there is no depth to show, or null
    }

    /// <summary>The part of a mouse or receiver that talks to its maker's software.</summary>
    public class MouseLink
    {
        public string Path = "", Name = "";
        public string Id = "";          // as RawInput.DeviceId, to recognise its clicks
        public ushort Page, Usage;
        public int InLength, OutLength; // of a report, with its number in front
        public TravelDriver Driver;     // knows how to ask this mouse, or null
        public Func<Stream> Open;

        /// <summary>Mice that MouseMan knows how to ask. Devices of other makers are left alone.</summary>
        public static List<MouseLink> Known()
        {
            List<MouseLink> links = Look(id => Array.Exists(TravelDriver.All, d => id.StartsWith(d.Vendor + ":")), true);
            foreach (MouseLink link in links) link.Driver = Array.Find(TravelDriver.All, d => d.Knows(link));
            return links.FindAll(l => l.Driver != null);
        }

        /// <summary>
        /// Everything a mouse sends that only its maker's software understands. Opened for reading only,
        /// so nothing can be sent.
        /// </summary>
        public static List<MouseLink> ToHear()
        {
            List<MouseLink> all = Look(id => id != "", false);
            return all.FindAll(l => l.Page >= 0xFF00 && l.InLength > 1 && all.Exists(m => m.Id == l.Id && m.Page == 1 && m.Usage == 2));
        }

        static List<MouseLink> Look(Predicate<string> wanted, bool write)
        {
            var links = new List<MouseLink>();
            foreach (string path in HidPaths())
            {
                string id = RawInput.IdOf(path);
                if (!wanted(id)) continue;
                // Access 0 is enough to ask what it is, also for the parts that Windows keeps to itself.
                using (SafeFileHandle h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero))
                {
                    IntPtr data;
                    if (h.IsInvalid || !HidD_GetPreparsedData(h, out data)) continue;
                    var caps = new ushort[32];      // usage, usage page, then the lengths in, out and feature
                    int ok = HidP_GetCaps(data, caps);
                    HidD_FreePreparsedData(data);
                    if (ok != 0x110000) continue;
                    string p = path;
                    links.Add(new MouseLink
                    {
                        Path = path, Id = id, Page = caps[1], Usage = caps[0], InLength = caps[2], OutLength = caps[3],
                        Name = caps[1] >= 0xFF00 ? RawInput.NameOf(path) : "", Open = () => OpenStream(p, write)
                    });
                }
            }
            return links;
        }

        static Stream OpenStream(string path, bool write)
        {
            const uint Read = 0x80000000, Write = 0x40000000, Overlapped = 0x40000000;
            SafeFileHandle h = CreateFileW(path, write ? Read | Write : Read, 3, IntPtr.Zero, 3, Overlapped, IntPtr.Zero);
            if (h.IsInvalid) throw new IOException("Windows would not open the mouse.");
            // A buffer of 1 means none: each read and write has to be exactly one report.
            return new FileStream(h, write ? FileAccess.ReadWrite : FileAccess.Read, 1, true);
        }

        static string[] HidPaths()
        {
            Guid hid;
            HidD_GetHidGuid(out hid);
            uint size;
            if (CM_Get_Device_Interface_List_SizeW(out size, ref hid, null, 0) != 0 || size < 2) return new string[0];
            var list = new char[size];
            // Fails if something was plugged in just now. The next look finds it.
            if (CM_Get_Device_Interface_ListW(ref hid, null, list, size, 0) != 0) return new string[0];
            return new string(list).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr tmpl);
        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out IntPtr data);
        [DllImport("hid.dll")] [return: MarshalAs(UnmanagedType.U1)] static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out uint size, ref Guid cls, string device, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string device, [Out] char[] list, uint size, uint flags);
    }

    /// <summary>An open line to a mouse. Reports have their number in front, at position 0.</summary>
    public class MouseTalk : IDisposable
    {
        readonly MouseLink _link;
        readonly Stream _stream;
        readonly WaitHandle _stop;
        Task<int> _reading;             // the read that waits for the next report
        byte[] _in;

        public MouseTalk(MouseLink link, WaitHandle stop)
        {
            _link = link;
            _stop = stop;
            _stream = link.Open();
        }

        public void Dispose() { _stream.Dispose(); }

        public static double NowMs() { return Stopwatch.GetTimestamp() * 1000.0 / Stopwatch.Frequency; }

        /// <summary>Goes off when there is a report to take, or when the mouse is gone.</summary>
        public WaitHandle Waiting
        {
            get
            {
                if (_reading == null)
                {
                    _in = new byte[_link.InLength];
                    _reading = _stream.ReadAsync(_in, 0, _in.Length);
                }
                return ((IAsyncResult)_reading).AsyncWaitHandle;
            }
        }

        /// <summary>The report that Waiting announced. Throws when the mouse is gone.</summary>
        public byte[] Take()
        {
            Task<int> done = _reading;
            _reading = null;
            int length = done.GetAwaiter().GetResult();
            if (length == 0) throw new EndOfStreamException();
            Array.Resize(ref _in, length);
            return _in;
        }

        /// <summary>The next report, or null if none came in time.</summary>
        public byte[] Next(double withinMs)
        {
            if (withinMs < 0 || WaitHandle.WaitAny(new[] { Waiting, _stop }, (int)withinMs) != 0) return null;
            return Take();
        }

        /// <summary>Waits without doing anything. False when it is time to stop.</summary>
        public bool Pause(double ms) { return !_stop.WaitOne((int)Math.Max(0, ms)); }

        public void Send(params byte[] report)
        {
            var whole = new byte[_link.OutLength];
            report.CopyTo(whole, 0);
            _stream.Write(whole, 0, whole.Length);
        }

        /// <summary>Sends a question and waits for its answer. Null if none came.</summary>
        public byte[] Ask(byte[] question, Predicate<byte[]> isAnswer, double withinMs)
        {
            Send(question);
            double until = NowMs() + withinMs;
            byte[] b;
            // The mouse also reports things nobody asked for, such as its battery.
            while ((b = Next(until - NowMs())) != null) if (isAnswer(b)) return b;
            return null;
        }
    }

    public enum TravelStatus { Searching, NoMouse, NotMagnetic, OpticalOnly, Silent, Live }

    /// <summary>Keeps asking a magnetic mouse how far its buttons are pressed, on its own thread.</summary>
    public class TravelReader
    {
        const int LookAgainMs = 2000;

        readonly Func<List<MouseLink>> _find;
        readonly ManualResetEvent _stop = new ManualResetEvent(false);

        /// <summary>Both come from the reader's own thread. The link is null when there is no mouse.</summary>
        public event Action<TravelStatus, MouseLink> Changed;
        /// <summary>The time in ms, as Stopwatch counts it, and the buttons.</summary>
        public event Action<double, List<ButtonTravel>> Sampled;

        public TravelReader(Func<List<MouseLink>> find) { _find = find; }

        public void Start()
        {
            var th = new Thread(Run);
            th.IsBackground = true;
            th.Name = "Click travel";
            th.Start();
        }

        public void Stop() { _stop.Set(); }

        class Answer { public TravelStatus Status; public double Until; }

        void Run()
        {
            var known = new Dictionary<string, Answer>();
            do
            {
                List<MouseLink> links = _find();
                foreach (string gone in new List<string>(known.Keys))
                    if (!links.Exists(l => l.Path == gone)) known.Remove(gone);

                TravelStatus status = TravelStatus.NoMouse;
                MouseLink about = null;
                foreach (MouseLink link in links)
                {
                    Answer a;
                    if (!known.TryGetValue(link.Path, out a) || a.Until < MouseTalk.NowMs())
                    {
                        a = new Answer { Status = Follow(link) };
                        if (_stop.WaitOne(0)) return;
                        // Mice without magnetic buttons are asked once, not over and over.
                        a.Until = a.Status == TravelStatus.Silent ? 0 : a.Status == TravelStatus.NoMouse ? MouseTalk.NowMs() + 10000 : double.MaxValue;
                        known[link.Path] = a;
                    }
                    // The most promising one is what the page talks about.
                    if (a.Status > status) { status = a.Status; about = link; }
                }
                if (Changed != null) Changed(status, about);
            }
            while (!_stop.WaitOne(LookAgainMs));
        }

        /// <summary>Reads one mouse until it stops answering. Returns why there is nothing (more) to read.</summary>
        TravelStatus Follow(MouseLink link)
        {
            try
            {
                using (var talk = new MouseTalk(link, _stop))
                {
                    bool live = false;
                    return link.Driver.Follow(talk, link, buttons =>
                    {
                        if (!live && Changed != null) Changed(TravelStatus.Live, link);
                        live = true;
                        if (Sampled != null) Sampled(MouseTalk.NowMs(), buttons);
                    });
                }
            }
            catch (IOException) { }                 // unplugged, or in use by a program that does not share it
            catch (UnauthorizedAccessException) { }
            return TravelStatus.Silent;
        }
    }
}
