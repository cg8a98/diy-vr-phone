using System;
using System.Globalization;

namespace DiyVr.Power
{
    /// <summary>Numbers for the session report: heat step history, battery, temperature. Pure, fixed memory.</summary>
    public sealed class SessionStats
    {
        public const int Capacity = 180;
        /// <summary>The estimate needs at least this much time and battery drop.</summary>
        public const double MinEstimateSeconds = 600.0;
        public const float MinEstimateDrop = 0.02f;

        private readonly int[] _steps = new int[Capacity];
        private int _perBar = 1, _inBar;
        private double _start = double.NaN, _now, _baseTime = double.NaN;
        private float _baseLevel;

        /// <summary>Bars filled so far.</summary>
        public int Count { get; private set; }
        /// <summary>Battery 0..1 at the first reading; negative = unknown.</summary>
        public float StartBattery { get; private set; }
        public float Battery { get; private set; }
        public bool Charging { get; private set; }
        /// <summary>Highest battery temperature seen, NaN = none.</summary>
        public float MaxTemperature { get; private set; }

        public SessionStats()
        {
            StartBattery = Battery = -1f;
            MaxTemperature = float.NaN;
        }

        public int Step(int bar) { return bar >= 0 && bar < Count ? _steps[bar] : 0; }
        public int Minutes { get { return double.IsNaN(_start) ? 0 : (int)((_now - _start) / 60.0); } }

        /// <summary>Call at a steady interval (the bars are one call each until the history is full, then merge in pairs).</summary>
        public void Add(double now, int heatStep, float battery, bool charging, float temperature)
        {
            Refresh(now, battery, charging, temperature);
            AddBar(heatStep);
        }

        /// <summary>Updates time, battery and temperature without adding to the history.</summary>
        public void Refresh(double now, float battery, bool charging, float temperature)
        {
            if (double.IsNaN(_start)) _start = now;
            _now = now;
            if (battery >= 0f)
            {
                if (StartBattery < 0f) StartBattery = battery;
                Battery = battery;
                if (charging || double.IsNaN(_baseTime)) { _baseTime = now; _baseLevel = battery; }
            }
            Charging = charging;
            if (!float.IsNaN(temperature) && (float.IsNaN(MaxTemperature) || temperature > MaxTemperature))
                MaxTemperature = temperature;
        }

        private void AddBar(int heatStep)
        {
            if (_inBar > 0 && _inBar < _perBar)
            {
                _steps[Count - 1] = Math.Max(_steps[Count - 1], heatStep);
                _inBar++;
                return;
            }
            if (Count == Capacity)
            {
                for (int i = 0; i < Capacity / 2; i++) _steps[i] = Math.Max(_steps[i * 2], _steps[i * 2 + 1]);
                Count = Capacity / 2;
                _perBar *= 2;
            }
            _steps[Count++] = heatStep;
            _inBar = 1;
        }

        /// <summary>Estimated minutes of battery left, or -1 while it cannot be told.</summary>
        public int MinutesLeft
        {
            get
            {
                if (Charging || double.IsNaN(_baseTime)) return -1;
                double seconds = _now - _baseTime;
                float drop = _baseLevel - Battery;
                if (seconds < MinEstimateSeconds || drop < MinEstimateDrop - 1e-4f) return -1;
                return (int)(Battery / (drop / seconds) / 60.0);
            }
        }

        public string TimeText() { return "Time in session: " + Duration(Minutes); }

        public string BatteryText()
        {
            return Battery < 0f ? "Battery: unknown" : "Battery: " + Percent(StartBattery) + " at start, " + Percent(Battery) + " now";
        }

        public string LeftText()
        {
            if (Charging) return "Time left: charging";
            int left = MinutesLeft;
            return left < 0 ? "Time left: measuring..." : "Time left: about " + Duration(left);
        }

        public string TemperatureText()
        {
            return float.IsNaN(MaxTemperature) ? "Highest temperature: unknown"
                : "Highest temperature: " + MaxTemperature.ToString("0.0", CultureInfo.InvariantCulture) + " C";
        }

        private static string Percent(float v) { return (int)(v * 100f + 0.5f) + "%"; }

        private static string Duration(int minutes)
        {
            return minutes < 60 ? minutes + " min" : minutes / 60 + " h " + minutes % 60 + " min";
        }
    }
}
