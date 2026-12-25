using System;
using System.Collections.Generic;

namespace MouseMan
{
    /// <summary>
    /// What can be said about a button of any mouse, from nothing but when it goes down and comes up.
    /// Times are in ms. Those that were not measured yet are NaN.
    /// </summary>
    public class ClickTiming
    {
        readonly List<double> _recent = new List<double>();     // presses of the last second
        double _from, _up = double.NaN;
        bool _whole;                    // this press was seen from its start, since the last reset

        public bool Down { get; private set; }
        public int Clicks { get; private set; }
        /// <summary>The most presses within one second.</summary>
        public int Best { get; private set; }
        public double Last { get; private set; }
        public double ShortestPress { get; private set; }
        /// <summary>From letting go to pressing again.</summary>
        public double ShortestGap { get; private set; }

        public ClickTiming() { Reset(); }

        /// <summary>Forgets everything but whether the button is down.</summary>
        public void Reset()
        {
            _recent.Clear();
            _up = Last = ShortestPress = ShortestGap = double.NaN;
            Clicks = Best = 0;
            _whole = false;
        }

        public void Press(double ms)
        {
            // Down twice means that letting go was missed, so there is no gap to measure.
            if (!Down && !double.IsNaN(_up)) ShortestGap = Least(ShortestGap, ms - _up);
            Down = _whole = true;
            _from = ms;
            Clicks++;
            PerSecond(ms);
            _recent.Add(ms);
            Best = Math.Max(Best, _recent.Count);
        }

        public void Release(double ms)
        {
            if (!Down) return;          // it was pressed before anyone was watching
            Down = false;
            if (!_whole) return;
            _up = ms;
            if (ms <= _from) return;    // both came in one report, which says nothing about how long
            Last = ms - _from;
            ShortestPress = Least(ShortestPress, Last);
        }

        /// <summary>How long the button is held so far, or was held the last time.</summary>
        public double Held(double nowMs) { return Down && _whole ? Math.Max(0, nowMs - _from) : Last; }

        public int PerSecond(double nowMs)
        {
            _recent.RemoveAll(t => t <= nowMs - 1000);
            return _recent.Count;
        }

        static double Least(double a, double b) { return double.IsNaN(a) ? b : Math.Min(a, b); }
    }
}
