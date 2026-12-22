using System;

namespace DiyVr.Thermal
{
    /// <summary>One reading of the phone's heat sensors. Use the "missing" values for anything that cannot be read.</summary>
    public struct ThermalInput
    {
        /// <summary>Android thermal status 0 (None) to 6 (Shutdown); -1 = cannot be read.</summary>
        public int Status;
        /// <summary>Android thermal headroom forecast; 1.0 = Severe threshold; NaN = not available right now.</summary>
        public float Headroom;
        /// <summary>Battery temperature in degrees C; NaN = not available.</summary>
        public float BatteryC;

        public static ThermalInput None
        {
            get { return new ThermalInput { Status = -1, Headroom = float.NaN, BatteryC = float.NaN }; }
        }

        public ThermalInput(int status, float headroom, float batteryC)
        {
            Status = status;
            Headroom = headroom;
            BatteryC = batteryC;
        }
    }

    /// <summary>
    /// The thermal governor's decision maker. Pure maths, no Unity calls. Feed it the newest readings with
    /// <see cref="Update"/>; it returns a load level from 0 (full quality) to <see cref="MaxLevel"/>.
    /// Steps down one level at a time (faster when the phone is already Severe), steps up one level at a time
    /// only after the phone has stayed clearly cool for a long while, and waits longer after a step up that
    /// had to be undone, so it never flaps.
    /// </summary>
    public sealed class ThermalGovernorLogic
    {
        public const int MaxLevel = 4;

        /// <summary>Headroom at or above this counts as hot (1.0 is Android's Severe threshold).</summary>
        public const float HotHeadroom = 0.85f;
        /// <summary>Headroom must be below this to count as cool.</summary>
        public const float CoolHeadroom = 0.70f;
        /// <summary>Headroom at or above this counts as Severe.</summary>
        public const float SevereHeadroom = 1.0f;
        public const int HotStatus = 2;     // Moderate
        public const int CoolStatusMax = 1; // Light or None
        public const int SevereStatus = 3;
        public const float HotBatteryC = 42f;
        public const float CoolBatteryC = 39f;
        public const float SevereBatteryC = 46f;

        public const double StepDownSeconds = 15.0;
        public const double SevereStepDownSeconds = 5.0;
        public const double StepUpSeconds = 75.0;
        public const double MaxStepUpSeconds = 300.0;
        /// <summary>A headroom value older than this is forgotten (it is polled about every 10 s).</summary>
        public const double HeadroomMaxAgeSeconds = 40.0;
        /// <summary>A step down this soon after a step up counts as a failed step up.</summary>
        public const double FailedStepUpWindowSeconds = 120.0;
        /// <summary>After this long without a failed step up, the wait for stepping up goes back to normal.</summary>
        public const double CalmResetSeconds = 600.0;

        private double _lastStepTime = double.NegativeInfinity;
        private double _lastStepUpTime = double.NegativeInfinity;
        private double _coolSince = double.NaN;
        private double _upHold = StepUpSeconds;
        private double _lastTroubleTime = double.NegativeInfinity;

        private float _headroom = float.NaN;
        private double _headroomTime = double.NegativeInfinity;
        private float _battery = float.NaN;
        private double _batteryTime = double.NegativeInfinity;
        private bool _seenStatus, _seenHeadroom, _seenBattery;

        /// <summary>Current level, 0 = full quality ... <see cref="MaxLevel"/> = lowest load.</summary>
        public int Level { get; private set; }

        /// <summary>True when the last update saw a Severe-or-worse signal.</summary>
        public bool Severe { get; private set; }

        /// <summary>True when Android itself (status or headroom forecast) says Severe; battery temperature does not count.</summary>
        public bool ForecastSevere { get; private set; }

        /// <summary>True when the last update saw a hot signal.</summary>
        public bool Hot { get; private set; }

        /// <summary>True when the last update saw every available sensor clearly cool.</summary>
        public bool Cool { get; private set; }

        /// <summary>True when at least one sensor has ever delivered a value.</summary>
        public bool HasAnySensor { get { return _seenStatus || _seenHeadroom || _seenBattery; } }

        public bool HasStatus { get { return _seenStatus; } }
        public bool HasHeadroom { get { return _seenHeadroom; } }
        public bool HasBattery { get { return _seenBattery; } }

        /// <summary>Seconds the phone has to stay cool before the next step up (grows after a failed step up).</summary>
        public double StepUpHoldSeconds { get { return _upHold; } }

        /// <summary>Back to level 0 with no memory of past readings.</summary>
        public void Reset()
        {
            Level = 0;
            Severe = Hot = Cool = ForecastSevere = false;
            _lastStepTime = double.NegativeInfinity;
            _lastStepUpTime = double.NegativeInfinity;
            _lastTroubleTime = double.NegativeInfinity;
            _coolSince = double.NaN;
            _upHold = StepUpSeconds;
            _headroom = float.NaN;
            _headroomTime = double.NegativeInfinity;
            _battery = float.NaN;
            _batteryTime = double.NegativeInfinity;
            _seenStatus = _seenHeadroom = _seenBattery = false;
        }

        /// <summary>Feeds the newest readings (time in seconds, any steady clock). Returns the level.</summary>
        public int Update(double now, ThermalInput input)
        {
            int status = input.Status >= 0 && input.Status <= 6 ? input.Status : -1;
            if (status >= 0) _seenStatus = true;

            // Headroom and battery arrive rarely; remember the last good value for a while.
            if (IsFinite(input.Headroom) && input.Headroom >= 0f)
            {
                _headroom = input.Headroom;
                _headroomTime = now;
                _seenHeadroom = true;
            }
            if (IsFinite(input.BatteryC) && input.BatteryC > -20f && input.BatteryC < 120f)
            {
                _battery = input.BatteryC;
                _batteryTime = now;
                _seenBattery = true;
            }
            bool haveHeadroom = now - _headroomTime <= HeadroomMaxAgeSeconds;
            bool haveBattery = now - _batteryTime <= HeadroomMaxAgeSeconds;

            bool any = status >= 0 || haveHeadroom || haveBattery;
            bool severe = (status >= SevereStatus)
                || (haveHeadroom && _headroom >= SevereHeadroom)
                || (haveBattery && _battery >= SevereBatteryC);
            bool hot = severe
                || (status >= HotStatus)
                || (haveHeadroom && _headroom >= HotHeadroom)
                || (haveBattery && _battery >= HotBatteryC);
            bool cool = any && !hot
                && (status < 0 || status <= CoolStatusMax)
                && (!haveHeadroom || _headroom < CoolHeadroom)
                && (!haveBattery || _battery < CoolBatteryC);
            ForecastSevere = status >= SevereStatus || (haveHeadroom && _headroom >= SevereHeadroom);
            Severe = severe;
            Hot = hot;
            Cool = cool;

            if (!any)
            {
                // No sensor at all: never change anything.
                _coolSince = double.NaN;
                return Level;
            }

            if (hot)
            {
                _coolSince = double.NaN;
                double wait = severe ? SevereStepDownSeconds : StepDownSeconds;
                if (Level < MaxLevel && now - _lastStepTime >= wait)
                {
                    if (now - _lastStepUpTime <= FailedStepUpWindowSeconds)
                        _upHold = Math.Min(MaxStepUpSeconds, _upHold * 2.0); // that step up was too early
                    _lastTroubleTime = now;
                    Level++;
                    _lastStepTime = now;
                }
                return Level;
            }

            if (!cool)
            {
                // In between: neither hot nor clearly cool. Hold the level and restart the cool timer.
                _coolSince = double.NaN;
                return Level;
            }

            if (_upHold > StepUpSeconds && now - _lastTroubleTime >= CalmResetSeconds)
                _upHold = StepUpSeconds;

            if (double.IsNaN(_coolSince)) _coolSince = now;
            if (Level > 0 && now - _coolSince >= _upHold && now - _lastStepTime >= StepDownSeconds)
            {
                Level--;
                _lastStepTime = now;
                _lastStepUpTime = now;
                _coolSince = now; // the next step up needs a full cool period again
            }
            return Level;
        }

        private static bool IsFinite(float v)
        {
            return !float.IsNaN(v) && !float.IsInfinity(v);
        }
    }
}
