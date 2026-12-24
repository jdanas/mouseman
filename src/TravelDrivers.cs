using System;
using System.Collections.Generic;
using System.IO;

namespace MouseMan
{
    /// <summary>
    /// How to ask one make of mouse for the depth of its buttons. There is no standard for this, so each
    /// maker needs its own. To add one, write a driver and put it in All. A driver never sends anything
    /// that changes a setting.
    /// </summary>
    public abstract class TravelDriver
    {
        public static readonly TravelDriver[] All = { new KeychronDriver(), new FinalmouseDriver(), new LogitechDriver() };

        public abstract string Vendor { get; }
        public abstract bool Knows(MouseLink link);

        /// <summary>Hands over the depths as they come, until the mouse falls silent or it is time to stop.</summary>
        public abstract TravelStatus Follow(MouseTalk talk, MouseLink link, Action<List<ButtonTravel>> tell);

        protected static int U16(byte[] b, int at) { return b[at] | b[at + 1] << 8; }
    }

    /// <summary>
    /// Keychron mice with HE in their name. Worked out from what Keychron Launcher does, not tried on a
    /// real one yet. The mouse has to be asked for every single depth.
    /// </summary>
    public class KeychronDriver : TravelDriver
    {
        const byte LongReport = 0xB3, ShortReport = 0xB5, AskAbout = 0x02, AskStatus = 0x06, AskTravel = 0x65;
        const int RecordSize = 22;
        /// <summary>Keychron Launcher's own pace, so mice are known to cope with it.</summary>
        const int EveryMs = 50;
        const int Tries = 3;

        // The mouse counts to 65, and Keychron gives 0.65 mm as the full travel.
        const int Full = 65, FirstLevel = 10, LevelStep = 5, Levels = 12;
        static readonly TravelScale Scale = TravelScale.Micrometres(Full * 10);
        static readonly string[] Receivers = { "3434:D05A", "3434:D05B", "3434:D05C", "3434:D078" };

        /// <summary>How long to wait for an answer, in ms.</summary>
        public int PatienceMs = 1000;

        public override string Vendor { get { return "3434"; } }
        public override bool Knows(MouseLink l) { return l.Id.StartsWith("3434:") && l.Page == 0xFFC1 && l.Usage == 1 && l.OutLength >= 21; }

        public override TravelStatus Follow(MouseTalk talk, MouseLink link, Action<List<ButtonTravel>> tell)
        {
            byte[] about = null, status = null;
            byte wireless = (byte)(Array.IndexOf(Receivers, link.Id) >= 0 ? 1 : 0);
            try { about = talk.Ask(new byte[] { ShortReport, AskAbout, wireless }, b => Is(b, AskAbout), PatienceMs); }
            catch (IOException) { }         // it may not know this kind of report; the next one settles it
            if (!IsNewer(about)) status = talk.Ask(new[] { LongReport, AskStatus }, b => Is(b, AskStatus), PatienceMs);
            TravelStatus can = Able(about, status);
            if (can != TravelStatus.Live) return can;

            for (int misses = 0; misses < Tries; )
            {
                double asked = MouseTalk.NowMs();
                List<ButtonTravel> buttons = Read(talk.Ask(new[] { LongReport, AskTravel }, b => Is(b, AskTravel), PatienceMs));
                if (buttons.Count == 0) misses++;
                else { misses = 0; tell(buttons); }
                if (!talk.Pause(EveryMs - (MouseTalk.NowMs() - asked))) break;
            }
            return TravelStatus.Silent;
        }

        static bool Is(byte[] b, byte command) { return b.Length > 1 && b[1] == command; }

        /// <summary>Whether the answer to AskAbout says what the buttons can do. Older mice say it in AskStatus.</summary>
        static bool IsNewer(byte[] about) { return about != null && about.Length > 13 && U16(about, 2) >= 6; }

        /// <summary>Live when it has magnetic buttons, or when it does not say, since asking for the depth settles it.</summary>
        static TravelStatus Able(byte[] about, byte[] status)
        {
            int flags;
            if (IsNewer(about)) flags = about[13];
            else if (status != null && status.Length > 54) flags = status[54];
            else return TravelStatus.Live;
            // Bit 3: light and magnet, bit 5: light only, bit 6: magnet only. The first that is set counts.
            if ((flags & 0x08) != 0) return TravelStatus.Live;
            if ((flags & 0x20) != 0) return TravelStatus.OpticalOnly;
            return (flags & 0x40) != 0 ? TravelStatus.Live : TravelStatus.NotMagnetic;
        }

        /// <summary>Keychron Launcher counts depth in 12 levels. 0 means not pressed at all.</summary>
        public static int Level(int travel)
        {
            if (travel < FirstLevel / 2) return 0;
            int level = (int)Math.Round((travel - FirstLevel) / (double)LevelStep, MidpointRounding.AwayFromZero) + 1;
            return Math.Max(1, Math.Min(Levels, level));
        }

        /// <summary>Reads the answer to AskTravel. Parts that make no sense are left out.</summary>
        public static List<ButtonTravel> Read(byte[] b)
        {
            var found = new List<ButtonTravel>();
            if (b == null || b.Length < 3 || b[1] != AskTravel) return found;
            for (int i = 0, at = 3; i < b[2] && at + RecordSize <= b.Length; i++, at += RecordSize)
            {
                int button = b[at], mode = b[at + 12] & 15;
                if ((button != 0 && button != 2) || (mode != 1 && mode != 2)) continue;
                int travel = Math.Min(Full, U16(b, at + 10)), clicks = U16(b, at + 5), level = Level(travel), at12 = Level(clicks);
                bool rapid = b[at + 12] >> 4 == 1;
                found.Add(new ButtonTravel
                {
                    Right = button == 2,
                    Scale = Scale,
                    Travel = travel * 10,
                    TravelNote = level == 0 ? "" : "level " + level + " of " + Levels,
                    Actuation = clicks * 10,
                    ActuationNote = "level " + at12 + ", " + (at12 <= 3 ? "easy to trigger" : at12 <= 7 ? "in Keychron's advised range" : "hard to trigger"),
                    Rapid = rapid ? "On" : "Off",
                    RapidNote = !rapid ? "lets go at a fixed depth"
                        : "lets go " + Scale.Text(U16(b, at + 15) * 10) + " up, clicks again " + Scale.Text(U16(b, at + 13) * 10) + " down",
                    NoDepth = mode == 2 ? null : "This button is set to optical, which only knows on and off. Set it to magnetic in Keychron Launcher to see how deep it goes."
                });
            }
            return found;
        }
    }

    /// <summary>
    /// Finalmouse Starlight X. Worked out from what XPANEL does and tried on a real one. The mouse sends
    /// its depth by itself, about 10 times a second, for as long as it was asked to.
    /// </summary>
    public class FinalmouseDriver : TravelDriver
    {
        const byte Out = 0x01, In = 0x02, LiveRequest = 29, LiveReport = 30, ClickMode = 31, Actuation = 53;
        const int ForMs = 2000, RenewMs = 1500, PatienceMs = 3000;
        static readonly TravelScale Scale = TravelScale.Micrometres(1000);

        // What the mouse said about its settings, right button first as it sends them.
        int[] _mode, _clicks, _rapid;

        public override string Vendor { get { return "361D"; } }

        public override bool Knows(MouseLink l)
        {
            return Array.IndexOf(new[] { "361D:0300", "361D:0301", "361D:0310", "361D:0311" }, l.Id) >= 0 && l.Page == 0xFF00 && l.OutLength >= 8;
        }

        static byte[] Question(byte command, params byte[] data)
        {
            var q = new byte[4 + data.Length];
            q[0] = Out;
            q[1] = (byte)(2 + data.Length);
            q[2] = (byte)(0x80 | command);
            q[3] = (byte)data.Length;
            data.CopyTo(q, 4);
            return q;
        }

        public override TravelStatus Follow(MouseTalk talk, MouseLink link, Action<List<ButtonTravel>> tell)
        {
            _mode = _clicks = _rapid = null;
            talk.Send(Question(ClickMode));         // without data this asks, and changes nothing
            talk.Send(Question(Actuation));
            double heard = MouseTalk.NowMs(), asked = double.MinValue;
            while (MouseTalk.NowMs() - heard < PatienceMs)
            {
                if (MouseTalk.NowMs() - asked >= RenewMs)
                {
                    asked = MouseTalk.NowMs();
                    talk.Send(Question(LiveRequest, ForMs & 0xFF, ForMs >> 8));
                }
                byte[] b = talk.Next(100);
                if (b == null)
                {
                    if (talk.Pause(0)) continue;
                    talk.Send(Question(LiveRequest, 0, 0));     // it would also stop by itself, a moment later
                    break;
                }
                List<ButtonTravel> buttons = Read(b);
                if (buttons.Count == 0) continue;
                heard = MouseTalk.NowMs();
                tell(buttons);
            }
            return TravelStatus.Silent;
        }

        /// <summary>Remembers what a report says about the settings, and returns the depths if it has any.</summary>
        public List<ButtonTravel> Read(byte[] b)
        {
            var found = new List<ButtonTravel>();
            if (b.Length < 4 || b[0] != In || b.Length < 4 + b[3]) return found;
            int size = b[3];
            if (b[2] == ClickMode && size >= 2) _mode = new int[] { b[4], b[5] };
            if (b[2] == Actuation && size >= 8)
            {
                _clicks = new[] { U16(b, 4) * 10, U16(b, 6) * 10 };
                _rapid = new[] { U16(b, 8), U16(b, 10) };
            }
            if (b[2] != LiveReport || size < 6) return found;
            for (int i = 0; i < 2; i++)
                found.Add(new ButtonTravel
                {
                    Right = i == 0,
                    Scale = Scale,
                    Travel = U16(b, 4 + 2 * i),
                    Actuation = _clicks == null ? 0 : _clicks[i],
                    Rapid = _mode == null ? null : _mode[i] == 1 ? "On" : "Off",
                    RapidNote = _mode == null || _mode[i] != 1 ? "in mechanical mode" : _rapid == null ? "" : "sensitivity " + Scale.Text(_rapid[i]),
                    NoDepth = b[8 + i] != 0 ? null : "The mouse has no valid depth for this button. Calibrate it in XPANEL first."
                });
            return found;
        }
    }

    /// <summary>
    /// Logitech PRO X2 Superstrike. Worked out by others from what G HUB does (HID++ feature 1B0C), not
    /// tried on a real one yet. The mouse sends its depth by itself, but only while a button is held.
    /// </summary>
    public class LogitechDriver : TravelDriver
    {
        const byte Report = 0x11, Me = 0x0A;        // Me marks the answers to our own questions
        const int PatienceMs = 500, RenewMs = 30000;

        public override string Vendor { get { return "046D"; } }
        public override bool Knows(MouseLink l) { return l.Id.StartsWith("046D:") && l.Page == 0xFF00 && l.Usage == 2 && l.OutLength == 20; }

        static byte[] Call(MouseTalk talk, byte device, byte feature, byte function, params byte[] data)
        {
            var q = new byte[4 + data.Length];
            q[0] = Report;
            q[1] = device;
            q[2] = feature;
            q[3] = (byte)(function << 4 | Me);
            data.CopyTo(q, 4);
            byte[] a = talk.Ask(q, b => b.Length >= 20 && b[1] == device && (b[2] == feature && b[3] == q[3] || b[2] == 0xFF && b[3] == feature && b[4] == q[3]), PatienceMs);
            return a == null || a[2] == 0xFF && feature != 0xFF ? null : a;
        }

        public override TravelStatus Follow(MouseTalk talk, MouseLink link, Action<List<ButtonTravel>> tell)
        {
            // The first mouse on a receiver is 1, one on a cable is 255.
            foreach (byte device in new byte[] { 1, 0xFF })
            {
                byte[] a = Call(talk, device, 0, 0, 0x1B, 0x0C);
                byte feature = a == null ? (byte)0 : a[4];
                if (feature == 0) continue;
                byte[] limits = Call(talk, device, feature, 0);
                int full = limits == null ? 0 : limits[6] >> 2;
                if (full == 0) continue;
                Listen(talk, device, feature, full, tell);
                return TravelStatus.Silent;
            }
            // Most Logitech devices are something else, so this one is not worth a word on the page.
            return TravelStatus.NoMouse;
        }

        static void Listen(MouseTalk talk, byte device, byte feature, int full, Action<List<ButtonTravel>> tell)
        {
            TravelScale scale = TravelScale.Steps(full);
            var set = new byte[2][];
            for (byte i = 0; i < 2; i++) set[i] = Call(talk, device, feature, 2, i);
            tell(Depths(scale, set, 0, 0));
            double asked = double.MinValue;
            while (true)
            {
                if (MouseTalk.NowMs() - asked >= RenewMs)
                {
                    asked = MouseTalk.NowMs();
                    if (Call(talk, device, feature, 3, 1, 0x3C, 0) == null) return;
                }
                byte[] b = talk.Next(100);
                if (b == null)
                {
                    if (talk.Pause(0)) continue;
                    talk.Send(Report, device, feature, 3 << 4 | Me, 0, 0, 0);
                    return;
                }
                if (b.Length >= 6 && b[1] == device && b[2] == feature && b[3] == 0) tell(Depths(scale, set, b[4], b[5]));
            }
        }

        static List<ButtonTravel> Depths(TravelScale scale, byte[][] set, int left, int right)
        {
            var found = new List<ButtonTravel>();
            for (int i = 0; i < 2; i++)
                found.Add(new ButtonTravel
                {
                    Right = i == 1,
                    Scale = scale,
                    Travel = i == 0 ? left : right,
                    Actuation = set[i] == null ? 0 : set[i][5] >> 2,
                    Rapid = set[i] == null ? null : (set[i][6] & 1) == 1 ? "On" : "Off",
                    RapidNote = set[i] == null ? "" : "sensitivity " + (set[i][6] >> 2)
                });
            return found;
        }
    }
}
