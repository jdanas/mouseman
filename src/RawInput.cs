using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace MouseMan
{
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    /// <summary>One mouse report as Windows passes it on (64-bit layout of RAWINPUT for mice).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 48)]
    public struct RawMouse
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public IntPtr Device;
        [FieldOffset(24)] public ushort Flags;
        [FieldOffset(28)] public ushort ButtonFlags;
        [FieldOffset(30)] public short ButtonData;
        [FieldOffset(36)] public int X;
        [FieldOffset(40)] public int Y;

        /// <summary>Remote desktop, virtual machines and pens send positions, not movement.</summary>
        public bool IsAbsolute { get { return (Flags & 1) != 0; } }
    }

    public static class RawInput
    {
        public const int WM_INPUT = 0x00FF;
        const uint RID_INPUT = 0x10000003, RIDI_DEVICENAME = 0x20000007;
        const uint RIDEV_NOLEGACY = 0x30;

        [StructLayout(LayoutKind.Sequential)]
        struct RAWINPUTDEVICE { public ushort UsagePage, Usage; public uint Flags; public IntPtr Target; }

        [DllImport("user32.dll", SetLastError = true)]
        static extern bool RegisterRawInputDevices(RAWINPUTDEVICE[] d, uint count, uint size);
        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr h, uint cmd, out RawMouse data, ref uint size, uint headerSize);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern uint GetRawInputDeviceInfoW(IntPtr h, uint cmd, StringBuilder data, ref uint size);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint mode, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll")]
        static extern bool CloseHandle(IntPtr h);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetProductString(IntPtr h, StringBuilder s, int bytes);
        [DllImport("hid.dll", CharSet = CharSet.Unicode)]
        static extern bool HidD_GetManufacturerString(IntPtr h, StringBuilder s, int bytes);

        /// <summary>Sends every mouse report to this window. One window per program can have them.</summary>
        /// <param name="exclusive">Also stop ordinary clicks and moves from reaching this program.</param>
        public static void Listen(IntPtr window, bool exclusive)
        {
            var mouse = new RAWINPUTDEVICE { UsagePage = 1, Usage = 2, Flags = exclusive ? RIDEV_NOLEGACY : 0, Target = window };
            // Mouse buttons can be set to send a key or a media key, which arrive as these two instead.
            var d = exclusive ? new[] { mouse } : new[] { mouse,
                new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Target = window },
                new RAWINPUTDEVICE { UsagePage = 12, Usage = 1, Target = window } };
            if (!RegisterRawInputDevices(d, (uint)d.Length, (uint)Marshal.SizeOf(typeof(RAWINPUTDEVICE))))
                throw new Win32Exception();
        }

        public static bool Read(IntPtr lParam, out RawMouse m)
        {
            uint size = 48;
            uint got = GetRawInputData(lParam, RID_INPUT, out m, ref size, 24);
            return got != uint.MaxValue && got > 0 && m.Type == 0;
        }

        /// <summary>
        /// When the message being handled arrived, given the time now, both in milliseconds. Differs from now
        /// only when this program was too busy to read it at once.
        /// </summary>
        public static double Arrived(double now) { return Arrived(now, Environment.TickCount, GetMessageTime()); }

        public static double Arrived(double now, int tick, int messageTick)
        {
            // Windows stamps messages in steps of up to 16 ms, too coarse for a click. So a wait counts only beyond one step.
            return now - Math.Max(0, unchecked(tick - messageTick) - 16);
        }

        [DllImport("user32.dll")] static extern int GetMessageTime();

        [DllImport("user32.dll")]
        static extern uint GetRawInputData(IntPtr h, uint cmd, byte[] data, ref uint size, uint headerSize);

        /// <summary>Reads a key or media key. Code is the key, or the media key's number with Media set.</summary>
        public static bool ReadKey(IntPtr lParam, out IntPtr device, out int code, out bool media, out bool down)
        {
            device = IntPtr.Zero;
            code = 0;
            media = down = false;
            uint size = 0;
            GetRawInputData(lParam, RID_INPUT, null, ref size, 24);
            if (size < 32) return false;
            var b = new byte[size];
            if (GetRawInputData(lParam, RID_INPUT, b, ref size, 24) != b.Length) return false;
            device = new IntPtr(BitConverter.ToInt64(b, 8));
            int type = BitConverter.ToInt32(b, 0);
            if (type == 1 && b.Length >= 32)
            {
                code = BitConverter.ToUInt16(b, 30);
                down = (b[26] & 1) == 0;
                return code != 0 && code != 0xFF;       // 255 is padding around some keys
            }
            if (type == 2 && b.Length >= 35)
            {
                // One byte of report number, then the media key's number, or 0 when it is let go.
                code = b[33] | (b.Length > 34 ? b[34] << 8 : 0);
                media = true;
                down = code != 0;
                return true;
            }
            return false;
        }

        /// <summary>Maker and product number, the same for every part of one mouse. Empty if unknown.</summary>
        public static string DeviceId(IntPtr device)
        {
            return IdOf(DevicePath(device));
        }

        /// <summary>The same, from the path that Windows knows a device by.</summary>
        public static string IdOf(string path)
        {
            Match m = IdPattern.Match(path);
            return m.Success ? Tail4(m.Groups[1].Value) + ":" + m.Groups[2].Value.ToUpperInvariant() : "";
        }

        static readonly Regex IdPattern = new Regex(@"VID[_&]([0-9A-F]+).*?PID[_&]([0-9A-F]{4})", RegexOptions.IgnoreCase);

        static string DevicePath(IntPtr device)
        {
            uint size = 0;
            GetRawInputDeviceInfoW(device, RIDI_DEVICENAME, null, ref size);
            if (size == 0) return "";
            var path = new StringBuilder((int)size + 1);
            GetRawInputDeviceInfoW(device, RIDI_DEVICENAME, path, ref size);
            return path.ToString();
        }

        static readonly Dictionary<IntPtr, string> Names = new Dictionary<IntPtr, string>();

        public static string DeviceName(IntPtr device)
        {
            lock (Names)
            {
                string name;
                if (!Names.TryGetValue(device, out name)) Names[device] = name = LookUpName(device);
                return name;
            }
        }

        static string LookUpName(IntPtr device)
        {
            if (device == IntPtr.Zero) return "Touchpad or software-made movement";

            string path = DevicePath(device);
            return path == "" ? "Unknown mouse" : NameOf(path);
        }

        /// <summary>What a device calls itself, from the path that Windows knows it by.</summary>
        public static string NameOf(string path)
        {
            string name = "";
            // Access 0 is enough to ask for its name; Windows keeps the mouse itself to itself.
            IntPtr h = CreateFileW(path, 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (h != new IntPtr(-1))
            {
                var product = new StringBuilder(128);
                var maker = new StringBuilder(128);
                HidD_GetProductString(h, product, 254);
                HidD_GetManufacturerString(h, maker, 254);
                CloseHandle(h);
                name = product.ToString().Trim();
                string by = maker.ToString().Trim();
                if (by != "" && name.IndexOf(by, StringComparison.OrdinalIgnoreCase) < 0) name = (by + " " + name).Trim();
            }

            if (name == "")
            {
                string id = IdOf(path);
                name = id != "" ? "Mouse " + id : "Unknown mouse";
            }
            if (path.IndexOf("{00001812-", StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("{00001124-", StringComparison.OrdinalIgnoreCase) >= 0)
                name += " (Bluetooth)";
            return name;
        }

        static string Tail4(string s)
        {
            return (s.Length > 4 ? s.Substring(s.Length - 4) : s).ToUpperInvariant();
        }
    }
}
