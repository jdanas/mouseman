using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading;

namespace MouseMan
{
    /// <summary>
    /// Records mouse reports on a thread that does nothing else. A plain full-screen window holds the
    /// focus and the pointer meanwhile, so nothing on the desktop reacts to the movement.
    /// </summary>
    public class Capture
    {
        const int MaxDevices = 8;

        public const double LeadInSec = 3;

        readonly RECT _area;
        readonly double _duration;
        readonly double _leadIn;

        readonly long[] _ticks;
        readonly int[] _dx, _dy;
        readonly byte[] _dev;
        readonly IntPtr[] _devices = new IntPtr[MaxDevices];
        int _count, _deviceCount;

        long _begin, _end;
        long _movedX, _movedY;          // everything so far, also during the countdown
        volatile string _stop;          // why the test ended early, or null
        IntPtr _window;
        WndProc _proc;                  // kept alive while Windows holds a pointer to it

        /// <summary>The covering window is up and the countdown has started.</summary>
        public event Action Ready;
        /// <summary>Finished. The run, or null plus the reason it stopped early.</summary>
        public event Action<RunData, string> Done;

        public Capture(RECT area, double durationSec, double leadInSec = LeadInSec)
        {
            _area = area;
            _duration = durationSec;
            _leadIn = leadInSec;
            // Room for an 8,000 Hz mouse plus a second one, so nothing is allocated while measuring.
            int max = (int)(durationSec * 20000) + 1000;
            _ticks = new long[max];
            _dx = new int[max];
            _dy = new int[max];
            _dev = new byte[max];
        }

        /// <summary>Negative during the countdown, then seconds measured.</summary>
        public double Elapsed
        {
            get { return (Stopwatch.GetTimestamp() - Interlocked.Read(ref _begin)) / (double)Stopwatch.Frequency; }
        }

        /// <summary>How far the mouse has moved in all since the window came up, in counts. For showing it, not for judging.</summary>
        public void Moved(out long x, out long y)
        {
            x = Interlocked.Read(ref _movedX);
            y = Interlocked.Read(ref _movedY);
        }

        public void Start()
        {
            var th = new Thread(Run);
            th.IsBackground = true;
            th.Priority = ThreadPriority.Highest;
            th.Name = "Mouse capture";
            th.Start();
        }

        void Run()
        {
            var oldMode = GCSettings.LatencyMode;
            POINT pointer;
            GetCursorPos(out pointer);
            RunData run = null;
            try
            {
                Open();
                GC.Collect();
                GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
                KeepMemory();

                _begin = Stopwatch.GetTimestamp() + (long)(_leadIn * Stopwatch.Frequency);
                _end = _begin + (long)(_duration * Stopwatch.Frequency);
                if (Ready != null) Ready();
                Loop();
                if (_stop == null) run = Collect();
            }
            catch (Exception e)
            {
                run = null;
                _stop = "The test could not run: " + e.Message;
            }
            finally
            {
                // The mode is a different one if the memory ran out and there was a collection after all.
                if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
                GCSettings.LatencyMode = oldMode;
                ClipCursor(IntPtr.Zero);
                SetCursorPos(pointer.X, pointer.Y);
                if (_window != IntPtr.Zero) DestroyWindow(_window);
            }
            if (Done != null) Done(run, _stop);
        }

        /// <summary>
        /// Sets memory aside for everything the screen needs during the test. A garbage collection would stop
        /// this thread as well, and the reports would look late.
        /// </summary>
        static void KeepMemory()
        {
            try { GC.TryStartNoGCRegion(100 << 20); }
            catch (ArgumentOutOfRangeException) { }     // more than this PC allows: then collections stay short, as set
        }

        void Open()
        {
            _proc = Handle;
            var wc = new WNDCLASS();
            wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc);
            wc.hInstance = GetModuleHandle(null);
            wc.hbrBackground = CreateSolidBrush(0x0C0B14);     // Pixel.Page, blue first
            wc.lpszClassName = "MouseManCapture" + Guid.NewGuid().ToString("N");
            if (RegisterClassW(ref wc) == 0) throw new Win32Exception();

            const uint TopmostTool = 0x8 | 0x80, Popup = 0x80000000;
            _window = CreateWindowExW(TopmostTool, wc.lpszClassName, "MouseMan test", Popup,
                _area.Left, _area.Top, _area.Right - _area.Left, _area.Bottom - _area.Top,
                IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
            if (_window == IntPtr.Zero) throw new Win32Exception();

            ShowWindow(_window, 5);
            UpdateWindow(_window);
            SetForegroundWindow(_window);
            SetFocus(_window);

            RawInput.Listen(_window, true);
            SetCursor(IntPtr.Zero);
            Pin();
            SetTimer(_window, (IntPtr)1, 50, IntPtr.Zero);
        }

        /// <summary>Holds the pointer on one spot. Movement still arrives; only the pointer stays put.</summary>
        void Pin()
        {
            int x = (_area.Left + _area.Right) / 2, y = _area.Bottom - 2;
            var spot = new RECT { Left = x, Top = y, Right = x + 1, Bottom = y + 1 };
            ClipCursor(ref spot);
        }

        void Loop()
        {
            MSG msg;
            bool started = false;
            while (_stop == null && GetMessageW(out msg, IntPtr.Zero, 0, 0) > 0)
            {
                long now = Stopwatch.GetTimestamp();
                if (msg.message == RawInput.WM_INPUT)
                {
                    RawMouse m;
                    if (now < _end && RawInput.Read(msg.lParam, out m) && !m.IsAbsolute)
                    {
                        if (now >= _begin) Record(now, ref m);
                        Interlocked.Add(ref _movedX, m.X);
                        Interlocked.Add(ref _movedY, m.Y);
                    }
                    DefWindowProcW(msg.hwnd, msg.message, msg.wParam, msg.lParam);
                }
                else if (msg.message == 0x100 && (int)msg.wParam == 0x1B) // Esc
                {
                    _stop = "Test cancelled.";
                }
                else DispatchMessageW(ref msg);

                if (!started && now >= _begin)
                {
                    started = true;
                    // Windows slows mouse reports down for windows that are not in front.
                    if (GetForegroundWindow() != _window) _stop = LostFocus;
                }
                if (now >= _end) return;
            }
        }

        const string LostFocus = "Test stopped: another window came to the front. Try again.";

        void Record(long now, ref RawMouse m)
        {
            if (_count >= _ticks.Length) return;
            int d = 0;
            while (d < _deviceCount && _devices[d] != m.Device) d++;
            if (d == _deviceCount)
            {
                if (d == MaxDevices) return;
                _devices[_deviceCount++] = m.Device;
            }
            _ticks[_count] = now;
            _dx[_count] = m.X;
            _dy[_count] = m.Y;
            _dev[_count] = (byte)d;
            _count++;
        }

        /// <summary>Keeps the mouse that reported most; a nudged second mouse must not mix in.</summary>
        RunData Collect()
        {
            var perDevice = new int[MaxDevices];
            for (int i = 0; i < _count; i++) perDevice[_dev[i]]++;
            int best = 0;
            for (int d = 1; d < _deviceCount; d++) if (perDevice[d] > perDevice[best]) best = d;

            int n = perDevice[best];
            var run = new RunData
            {
                Device = _deviceCount > 0 ? RawInput.DeviceName(_devices[best]) : "No mouse detected",
                DurationSec = _duration,
                T = new double[n],
                Dx = new int[n],
                Dy = new int[n]
            };
            double toUs = 1e6 / Stopwatch.Frequency;
            for (int i = 0, k = 0; i < _count; i++)
            {
                if (_dev[i] != best) continue;
                run.T[k] = (_ticks[i] - _begin) * toUs;
                run.Dx[k] = _dx[i];
                run.Dy[k] = _dy[i];
                k++;
            }
            return run;
        }

        IntPtr Handle(IntPtr h, uint msg, IntPtr w, IntPtr l)
        {
            if (msg == 0x06 && ((int)w & 0xFFFF) == 0 && _begin != 0) _stop = LostFocus;  // WM_ACTIVATE, going inactive
            if (msg == 0x20) { SetCursor(IntPtr.Zero); return (IntPtr)1; }                 // WM_SETCURSOR
            return DefWindowProcW(h, msg, w, l);
        }

        delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);

        [StructLayout(LayoutKind.Sequential)]
        struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public POINT pt; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASS
        {
            public uint style; public IntPtr lpfnWndProc; public int cbClsExtra, cbWndExtra;
            public IntPtr hInstance, hIcon, hCursor, hbrBackground;
            public string lpszMenuName, lpszClassName;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern ushort RegisterClassW(ref WNDCLASS c);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowExW(uint ex, string cls, string title, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool UpdateWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr SetFocus(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] static extern bool ClipCursor(ref RECT r);
        [DllImport("user32.dll")] static extern bool ClipCursor(IntPtr none);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] static extern int GetMessageW(out MSG m, IntPtr h, uint min, uint max);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessageW(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr h, uint msg, IntPtr w, IntPtr l);
        [DllImport("gdi32.dll")] static extern IntPtr CreateSolidBrush(uint color);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    }
}
