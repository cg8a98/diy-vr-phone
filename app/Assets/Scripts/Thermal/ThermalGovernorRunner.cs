using DiyVr.Diagnostics;
using DiyVr.Hands;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>
    /// Drives the governor: polls the sensors on a slow timer, applies the level to the hand tracker and the
    /// stereo rig, and writes the session log. Per frame it only adds one number to the fps counter.
    /// </summary>
    public sealed class ThermalGovernorRunner : MonoBehaviour
    {
        private readonly ThermalSensors _sensors = new ThermalSensors();
        private readonly FpsCounter _fps = new FpsCounter(1f);
        private ThermalSessionLog _log;
        private HandTrackingService _hands;
        private StereoRig _rig;
        private int _appliedLevel = -1;
        private bool _appliedHalf;

        /// <summary>Set to false to skip the CSV session log (tests).</summary>
        public bool LogEnabled = true;

        private void Awake()
        {
            ThermalGovernor.Changed += OnChanged;
        }

        private void OnDestroy()
        {
            ThermalGovernor.Changed -= OnChanged;
            ThermalLevelApplier.Apply(0, _hands, _rig);
        }

        private void Update()
        {
            double now = Time.unscaledTimeAsDouble;
            _fps.AddFrame(Time.unscaledDeltaTime);
            if (ThermalGovernor.HalfRate != _appliedHalf) ApplyLevel(false); // a film or game started: lift at once
            Tick(now);
        }

        /// <summary>One scheduler pass at the given time. Cheap when nothing is due.</summary>
        public void Tick(double now)
        {
            bool slow;
            if (!_sensors.Poll(now, out slow)) return;

            ThermalInput input;
            bool simulated = ThermalGovernor.TryGetSimulatedInput(now, out input);
            if (!simulated)
            {
                input = new ThermalInput(_sensors.Status, slow ? _sensors.Headroom : float.NaN,
                    slow ? _sensors.BatteryC : float.NaN);
            }
            ThermalGovernor.Step(now, input);
            ApplyLevel(false);

            if (slow || ThermalGovernor.Level != _appliedLevel)
                WriteLog(now, simulated);
            _appliedLevel = ThermalGovernor.Level;
        }

        private void OnChanged()
        {
            ApplyLevel(true);
        }

        private void ApplyLevel(bool force)
        {
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
            if (_rig == null) _rig = FindFirstObjectByType<StereoRig>();
            _appliedHalf = ThermalGovernor.HalfRate;
            ThermalLevelApplier.Apply(ThermalGovernor.Level, _hands, _rig, _appliedHalf);
        }

        private void WriteLog(double now, bool simulated)
        {
            if (!LogEnabled) return;
            if (_log == null)
            {
                _log = new ThermalSessionLog(ThermalSessionLog.DefaultFolder());
                _log.Start(now);
            }
            _log.AddRow(now, ThermalGovernor.Level, ThermalGovernor.LastStatus, ThermalGovernor.LastHeadroom,
                ThermalGovernor.LastBatteryC, _fps.Fps, simulated);
        }
    }
}
