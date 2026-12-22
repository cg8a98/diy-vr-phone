using DiyVr.Core;
using DiyVr.Experiments.PlaceObjects;
using DiyVr.Hands;
using DiyVr.Movies;
using DiyVr.Room;
using DiyVr.Thermal;
using DiyVr.Tracking;
using DiyVr.Updater;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace DiyVr.Power
{
    /// <summary>Applies Eco mode and idle saving, and collects the session report. No per-frame garbage.</summary>
    public sealed class PowerController : MonoBehaviour
    {
        public const double SampleSeconds = 60.0;

        public static PowerController Instance { get; private set; }
        /// <summary>True while idle saving is on (nobody wearing the headset).</summary>
        public static bool IsIdle { get { return Instance != null && Instance._idle.Still; } }
        public static bool ReportOpen { get { return Instance != null && Instance._report != null; } }

        private readonly StillnessDetector _idle = new StillnessDetector(EcoRules.IdleSeconds, EcoRules.IdleMetres, EcoRules.IdleDegrees);
        private readonly StillnessDetector _still = new StillnessDetector(EcoRules.StillSeconds, EcoRules.StillMetres, EcoRules.StillDegrees);
        private readonly IdleDimmer _dimmer = new IdleDimmer();
        private readonly WakeGate _wake = new WakeGate();
        private readonly SessionStats _stats = new SessionStats();
        private SessionReportPanel _report;
        private HeadPoseDriver _driver;
        private HandTrackingService _hands;
        private DepthController _depth;
        private ARPlaneManager _planes;
        private double _start, _nextLookup, _nextSample, _nextRefresh;

        private void Awake()
        {
            Instance = this;
            _start = Time.unscaledTimeAsDouble;
            EcoMode.ApplyLimits();
        }

        private void OnDestroy()
        {
            ControllerModal.Release(this);
            _dimmer.Dispose();
            CloseReport();
            if (Instance == this) Instance = null;
        }

        public static void ToggleReport()
        {
            if (Instance == null) return;
            if (Instance._report != null) Instance.CloseReport();
            else Instance.OpenReport();
        }

        private void OpenReport()
        {
            _report = new SessionReportPanel(CloseReport);
            Transform head = _driver != null ? _driver.transform : null;
            _report.Panel.PlaceInFront(head != null ? head.position : Vector3.zero, head != null ? head.forward : Vector3.forward);
            _nextRefresh = 0;
        }

        private void CloseReport()
        {
            if (_report != null) _report.Dispose();
            _report = null;
        }

        private void Update()
        {
            double now = Time.unscaledTimeAsDouble;
            if (now >= _nextLookup)
            {
                _nextLookup = now + 1.0;
                Lookup();
            }

            CinemaState film = Cinema.State;
            bool filmPlaying = PlaybackStateMachine.IsActive(film);
            BusyRegistry.Set(BusyRegistry.Film, filmPlaying || film == CinemaState.Paused);

            Transform cam = _driver != null && _driver.ArCamera != null ? _driver.ArCamera.transform : null;
            bool tracking = cam != null && _driver.IsTracking;
            Vector3 pos = cam != null ? cam.position : Vector3.zero;
            Quaternion rot = cam != null ? cam.rotation : Quaternion.identity;

            bool blocked = filmPlaying || BusyRegistry.AnyExcept(BusyRegistry.Film) || UpdatePrompt.IsOpen
                || (_depth != null && _depth.Logic != null && _depth.Logic.Active)
                || (_hands != null && _hands.HandCount > 0) || AnyInput();
            bool idle = _idle.Update(now, pos, rot, tracking, blocked);
            bool still = _still.Update(now, pos, rot, tracking, false);

            if (_hands != null) _hands.Paused = idle;
            if (_depth != null)
            {
                _depth.Paused = idle;
                _depth.StillInterval = EcoMode.IsOn && still ? EcoRules.StillDepthInterval : 0f;
            }
            _dimmer.Set(idle, _driver != null ? _driver.transform : null);
            // Taken while dimmed, so whichever script runs first on the waking frame already leaves the press alone.
            if (_wake.Update(idle, PadHeld())) ControllerModal.Take(this);
            else ControllerModal.Release(this);

            if (now >= _nextSample)
            {
                _nextSample = now + SampleSeconds;
                Sample(now);
            }
            if (_report != null && now >= _nextRefresh)
            {
                _nextRefresh = now + 2.0;
                RefreshNumbers(now);
                _report.Refresh(_stats, EcoMode.IsOn);
            }
        }

        private float _battery = -1f;
        private bool _charging;

        private void ReadBattery()
        {
            _battery = SystemInfo.batteryLevel;
            BatteryStatus s = SystemInfo.batteryStatus;
            _charging = s == BatteryStatus.Charging || s == BatteryStatus.Full;
        }

        // One history bar per sample.
        private void Sample(double now)
        {
            ReadBattery();
            _stats.Add(now, ThermalGovernor.HalfRate ? 5 : ThermalGovernor.Level, _battery, _charging, ThermalGovernor.LastBatteryC);
        }

        // Fresh numbers for the open panel without adding history bars.
        private void RefreshNumbers(double now)
        {
            ReadBattery();
            _stats.Refresh(now, _battery, _charging, ThermalGovernor.LastBatteryC);
        }

        private void Lookup()
        {
            if (_driver == null) _driver = FindFirstObjectByType<HeadPoseDriver>();
            if (_hands == null) _hands = FindFirstObjectByType<HandTrackingService>();
            if (_depth == null) _depth = FindFirstObjectByType<DepthController>();
            if (_planes == null) _planes = FindFirstObjectByType<ARPlaneManager>();
            if (_planes == null) return;

            var room = FindFirstObjectByType<RoomFrameController>();
            bool needed = EcoRules.PlanesNeeded(EcoMode.IsOn, Time.unscaledTimeAsDouble - _start, PlaneDebugView.Visible,
                PlaceObjectsController.IsOn, AccuracyController.IsOpen, room != null && room.Shown);
            // Already found planes stay; only the search for new ones stops.
            PlaneDetectionMode mode = needed ? PlaneDetectionMode.Horizontal : PlaneDetectionMode.None;
            if (_planes.requestedDetectionMode != mode) _planes.requestedDetectionMode = mode;
        }

        private static bool PadHeld()
        {
            Gamepad pad = Gamepad.current;
            if (pad != null)
            {
                var controls = pad.allControls;
                for (int i = 0; i < controls.Count; i++)
                {
                    var button = controls[i] as ButtonControl;
                    if (button != null && button.isPressed) return true;
                }
            }
            return false;
        }

        private static bool AnyInput()
        {
            if (PadHeld()) return true;
            if (Keyboard.current != null && Keyboard.current.anyKey.isPressed) return true;
            if (Mouse.current != null && Mouse.current.leftButton.isPressed) return true;
            return Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed;
        }
    }
}
