using System;
using DiyVr.Diagnostics;
using DiyVr.Hands;
using DiyVr.Power;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>What other features may ask the governor (read only, no garbage).</summary>
    public sealed class ThermalCapabilities
    {
        /// <summary>True from step 2 on: heavy optional work (new scans, big effects) should wait.</summary>
        public bool ShouldReduceLoad { get { return ThermalGovernor.IsOn && ThermalGovernor.Level >= 2; } }
        /// <summary>True from step 1 on: nice-to-have extras may be skipped.</summary>
        public bool ShouldAvoidExtras { get { return ThermalGovernor.IsOn && ThermalGovernor.Level >= 1; } }
        /// <summary>True at the last step: the phone is struggling; do the bare minimum.</summary>
        public bool ShouldRunMinimal { get { return ThermalGovernor.IsOn && ThermalGovernor.Level >= ThermalGovernorLogic.MaxLevel; } }
        public int Level { get { return ThermalGovernor.Level; } }
        /// <summary>Hand results per second the app currently allows.</summary>
        public int HandRate { get { return ThermalLevels.HandRate(ThermalGovernor.IsOn ? ThermalGovernor.Level : 0); } }
        /// <summary>Eye picture scale the app currently uses.</summary>
        public float ResolutionScale { get { return ThermalLevels.ResolutionScale(ThermalGovernor.IsOn ? ThermalGovernor.Level : 0); } }
    }

    /// <summary>
    /// Heat governor (ticket 7.1). Lowers the app's own workload in small steps before Android throttles the
    /// phone, and raises it again once the phone has cooled. Installs itself (see ThermalGovernorBootstrap).
    /// Without any heat sensor it stays at step 0 and says so in <see cref="Status"/>.
    /// </summary>
    public static class ThermalGovernor
    {
        private const string PrefKey = "thermal.governor.on";

        private static readonly ThermalGovernorLogic Logic = new ThermalGovernorLogic();
        private static readonly HalfRateLogic Half = new HalfRateLogic();
        private static bool _lastHalf;
        private static readonly ThermalCapabilities CapabilitiesInstance = new ThermalCapabilities();
        private static bool _on = true;
        private static bool _prefLoaded;
        private static string _status = "Heat: starting";
        private static string _headroomText = "headroom n/a";
        private static string _overlayLine = "Heat: starting";
        private static float _lastHeadroom = float.NaN;
        private static int _lastStatus = -1;
        private static float _lastBattery = float.NaN;
        private static int _lastLevel;
        private static double _simUntil = double.NegativeInfinity;
        private static ThermalInput _simInput = ThermalInput.None;

        /// <summary>Raised on the main thread whenever <see cref="Level"/> changes or the governor is switched.</summary>
        public static event Action Changed;

        /// <summary>0 = full quality ... 4 = lowest load. Always 0 while the governor is off.</summary>
        public static int Level { get { return IsOn ? Logic.Level : 0; } }

        /// <summary>True while the last-resort 30 fps cap is on.</summary>
        public static bool HalfRate { get { return IsOn && Half.Engaged && !BusyRegistry.Any; } }

        /// <summary>Short text such as "Heat: step 2, hands 15/s, picture 85%".</summary>
        public static string Status { get { return _status; } }

        private static readonly string[] StepTexts = { "On", "On, step 1 of 4", "On, step 2 of 4", "On, step 3 of 4", "On, step 4 of 4" };

        /// <summary>A few words for the home menu tile.</summary>
        public static string ShortStatus
        {
            get { return HalfRate ? HalfRateShortStatus : BuildShortStatus(IsOn, _status == NoSensorStatus, Level); }
        }

        public const string HalfRateShortStatus = "On, 30 fps (hot)";

        /// <summary>Pure so it can be tested.</summary>
        public static string BuildShortStatus(bool on, bool noSensor, int level)
        {
            if (!on) return "Off";
            if (noSensor) return "On, no sensor";
            return StepTexts[Mathf.Clamp(level, 0, StepTexts.Length - 1)];
        }

        private const string NoSensorStatus = "Heat: no sensor, staying at step 0";

        /// <summary>"headroom 0.88" or "headroom n/a" (the forecast; 1.0 is Android's Severe threshold).</summary>
        public static string HeadroomText { get { return _headroomText; } }

        /// <summary>Status plus headroom on one line, for the debug overlay.</summary>
        public static string OverlayLine { get { return _overlayLine; } }

        public static bool IsOn
        {
            get
            {
                if (!_prefLoaded) LoadPref();
                return _on;
            }
        }

        public static ThermalCapabilities Capabilities { get { return CapabilitiesInstance; } }

        /// <summary>True while a "simulate heat" test is running.</summary>
        public static bool IsSimulating { get { return Time.unscaledTimeAsDouble < _simUntil; } }

        public static float LastHeadroom { get { return _lastHeadroom; } }
        public static int LastStatus { get { return _lastStatus; } }
        public static float LastBatteryC { get { return _lastBattery; } }

        /// <summary>Switches the governor on or off. Off puts every lever back to full quality.</summary>
        public static void Toggle()
        {
            SetOn(!IsOn);
        }

        public static void SetOn(bool on)
        {
            if (IsOn == on) return;
            _on = on;
            try
            {
                PlayerPrefs.SetInt(PrefKey, on ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
            if (!on) { Logic.Reset(); Half.Reset(); _lastHalf = false; }
            RebuildText();
            Raise();
        }

        /// <summary>
        /// Test aid: pretends the phone is hot for <paramref name="seconds"/> of real time (default 90 s covers
        /// all four steps). Status is the Android status code to fake (3 = Severe), headroom the forecast.
        /// Call <see cref="StopSimulation"/> to cool down again. Not reachable from any menu.
        /// </summary>
        public static void SimulateHeat(int status = 2, float headroom = 0.95f, float seconds = 90f)
        {
            _simInput = new ThermalInput(status, headroom, float.NaN);
            _simUntil = Time.unscaledTimeAsDouble + seconds;
        }

        public static void StopSimulation()
        {
            _simUntil = double.NegativeInfinity;
        }

        /// <summary>
        /// Feeds one reading. The runner calls this every couple of seconds; tests call it directly.
        /// Returns the new level.
        /// </summary>
        public static int Step(double now, ThermalInput input)
        {
            _lastStatus = input.Status;
            if (!float.IsNaN(input.Headroom)) _lastHeadroom = input.Headroom;
            if (!float.IsNaN(input.BatteryC)) _lastBattery = input.BatteryC;

            if (!IsOn)
            {
                RebuildText();
                return 0;
            }
            Logic.Update(now, input);
            Half.Update(now, Logic.Level, Logic.ForecastSevere, Logic.Hot, BusyRegistry.Any);
            RebuildText();
            if (Logic.Level != _lastLevel || HalfRate != _lastHalf)
            {
                _lastLevel = Logic.Level;
                _lastHalf = HalfRate;
                Raise();
            }
            return Logic.Level;
        }

        /// <summary>Sensor values the runner should feed, replaced by the simulated ones during a test.</summary>
        public static bool TryGetSimulatedInput(double now, out ThermalInput input)
        {
            input = _simInput;
            return now < _simUntil;
        }

        /// <summary>Back to the starting state (tests).</summary>
        public static void ResetForTests()
        {
            Logic.Reset();
            Half.Reset();
            _lastHalf = false;
            BusyRegistry.Clear();
            PowerLimits.Clear();
            _on = true;
            _prefLoaded = true;
            _lastLevel = 0;
            _lastHeadroom = float.NaN;
            _lastBattery = float.NaN;
            _lastStatus = -1;
            _simUntil = double.NegativeInfinity;
            Changed = null;
            RebuildText();
        }

        private static void LoadPref()
        {
            _prefLoaded = true;
            try { _on = PlayerPrefs.GetInt(PrefKey, 1) != 0; } catch (Exception) { _on = true; }
        }

        private static void Raise()
        {
            var handler = Changed;
            if (handler != null) handler();
        }

        // Rebuilt only when readings arrive (every ~2 s), never per frame.
        private static void RebuildText()
        {
            if (!IsOn)
            {
                _status = "Heat: off";
            }
            else if (!Logic.HasAnySensor && _lastStatus < 0)
            {
                _status = NoSensorStatus;
            }
            else
            {
                _status = ThermalLevels.Describe(Logic.Level);
                if (HalfRate) _status += ", very hot: " + HalfRateLogic.FrameCap + " fps";
            }
            _headroomText = float.IsNaN(_lastHeadroom)
                ? "headroom n/a"
                : "headroom " + _lastHeadroom.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
            _overlayLine = float.IsNaN(_lastHeadroom)
                ? _status
                : _status + ", hr " + _lastHeadroom.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
