using System;
using System.Collections.Generic;
using System.Windows.Input;

namespace MouseMan
{
    /// <summary>Counts clicks and spots the ones a worn switch makes up. Times are in milliseconds.</summary>
    public class ButtonStats
    {
        // A finger needs longer than this to let go and press again.
        public const double BounceMs = 25;

        public int Presses;
        public int Bounces;
        public double FastestRepressMs = double.NaN;
        public bool Down;
        double _pressed, _released = double.NaN;
        readonly List<double> _holds = new List<double>();

        /// <summary>How long a click is usually held down, or NaN.</summary>
        public double TypicalHoldMs { get { return _holds.Count == 0 ? double.NaN : Analyzer.Percentile(_holds, 50); } }

        /// <returns>True when this press looks like switch bounce rather than a real click.</returns>
        public bool Press(double ms)
        {
            Presses++;
            Down = true;
            _pressed = ms;
            if (double.IsNaN(_released)) return false;
            double gap = ms - _released;
            if (double.IsNaN(FastestRepressMs) || gap < FastestRepressMs) FastestRepressMs = gap;
            if (gap >= BounceMs) return false;
            Bounces++;
            return true;
        }

        public void Release(double ms)
        {
            if (Down) _holds.Add(ms - _pressed);
            Down = false;
            _released = ms;
        }
    }

    /// <summary>Counts wheel steps and spots single steps that go against the scroll direction.</summary>
    public class WheelStats
    {
        public const double WindowMs = 150;

        public int Up;
        public int Down;
        public int Jumps;
        int _prev, _last;               // directions of the two latest steps
        double _prevAt, _lastAt;

        /// <returns>True when the step before this one turned out to be a jump the wrong way.</returns>
        public bool Step(int delta, double ms)
        {
            if (delta == 0) return false;
            int dir = Math.Sign(delta);
            if (dir > 0) Up++; else Down++;

            bool jump = _prev == dir && _last == -dir
                && _lastAt - _prevAt < WindowMs && ms - _lastAt < WindowMs;
            if (jump)
            {
                Jumps++;
                _last = dir;            // forget the bad step, so one jump is counted once
            }
            _prev = _last; _prevAt = _lastAt;
            _last = dir; _lastAt = ms;
            return jump;
        }
    }

    /// <summary>Keys that a mouse sends when one of its buttons is set to a key instead of a click.</summary>
    public class MouseKeys
    {
        static readonly Dictionary<int, string> Modifiers = new Dictionary<int, string> {
            { 0x11, "Ctrl" }, { 0x12, "Alt" }, { 0x10, "Shift" }, { 0x5B, "Win" }, { 0x5C, "Win" } };
        static readonly Dictionary<int, string> MediaNames = new Dictionary<int, string> {
            { 0x224, "the Back key" }, { 0x225, "the Forward key" }, { 0xE9, "Volume up" }, { 0xEA, "Volume down" },
            { 0xE2, "Mute" }, { 0xCD, "Play/Pause" }, { 0xB5, "Next track" }, { 0xB6, "Previous track" } };

        readonly List<int> _down = new List<int>();

        public int Presses;
        /// <summary>What the latest press sent, such as "Alt + Right".</summary>
        public string Last = "";

        public void Key(int code, bool media, bool down)
        {
            if (media)
            {
                if (!down) return;
                string name;
                Presses++;
                Last = MediaNames.TryGetValue(code, out name) ? name : "media key " + code;
                return;
            }
            if (!down) { _down.Remove(code); return; }
            if (_down.Contains(code)) return;           // held down, so it repeats

            // Alt + Right arrives as two keys but is one press of the button.
            if (!_down.Exists(k => Modifiers.ContainsKey(k))) Presses++;
            _down.Add(code);
            var parts = new List<string>();
            foreach (int k in _down) if (Modifiers.ContainsKey(k)) parts.Add(Modifiers[k]);
            if (!Modifiers.ContainsKey(code)) parts.Add(KeyInterop.KeyFromVirtualKey(code).ToString());
            Last = string.Join(" + ", parts.ToArray());
        }
    }
}
