using System;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Glue between the phone's parts and <see cref="ReskinRun"/>: finds the loaded scan, the head and the camera view,
    /// plans the collectibles, shows the counter, and stops the run when the app shuts down.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ReskinController : MonoBehaviour
    {
        private const float LookupInterval = 0.5f;
        public static readonly Vector3 CounterOffset = new Vector3(0f, 0.3f, 1.2f);

        private sealed class PassthroughCamera : IReskinCamera
        {
            public PassthroughController Controller;
            public bool ManualOn { get { return Controller != null && Controller.Mode == PassthroughMode.ManualOn; } }
            public bool Visible { get { return Controller != null && Controller.Mode != PassthroughMode.Off; } }
            public void SetManual(bool on) { if (Controller != null) Controller.SetManual(on); }
        }

        private readonly PassthroughCamera _camera = new PassthroughCamera();
        private ReskinRun _run;
        private ScanLoadController _loader;
        private StereoRig _rig;
        private TextMesh _counter;
        private float _nextLookup;
        private int _shownVersion = -1;
        private int _appliedTheme = -1;
        private string _idleStatus = RoomReskin.NotReadyText;
        private readonly Vector3[] _actors = new Vector3[1 + ReskinHands.MaxPoints];

        public bool IsOn { get { return Run.IsActive; } }

        public string Status
        {
            get
            {
                if (!Run.IsActive) return Run.EndReason != null && Run.EndReason.Length > 0 ? Run.EndReason : _idleStatus;
                return Run.IsPaused ? Run.Game.Describe() + " (paused, camera view)" : Run.Game.Describe();
            }
        }

        private ReskinRun Run
        {
            get
            {
                if (_run == null) _run = new ReskinRun(_camera);
                return _run;
            }
        }

        private void OnEnable() { RoomReskin.Controller = this; }

        private void OnDisable()
        {
            if (RoomReskin.Controller == this) RoomReskin.Controller = null;
            if (_run != null) _run.Stop();
            if (_counter != null) _counter.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_run != null) _run.Stop();
            if (_counter != null) Destroy(_counter.gameObject);
        }

        public void Toggle()
        {
            if (Run.IsActive) { Run.Stop(); return; }
            Run.ClearEndReason();
            Lookup(true);
            string problem = Problem();
            if (problem != null) { _idleStatus = problem; return; }

            Shader themeShader = Resources.Load<Shader>("ReskinTheme");
            Shader gemShader = Shader.Find("DiyVr/StereoUnlit");
            if (gemShader == null) gemShader = Shader.Find("Sprites/Default");
            var positions = CollectiblePlanner.Plan(
                (out Vector3 p) => RoomBoundary.RandomFreePoint(out p, 0.4f),
                Environment.TickCount);
            _appliedTheme = RoomReskin.ThemeIndex;
            string error = Run.Start(_loader.Scan.Root, positions, themeShader, gemShader, ReskinTheme.Get(_appliedTheme), RoomBoundary.FloorY);
            if (error != null) _idleStatus = error;
        }

        private string Problem()
        {
            if (_loader == null || _loader.Scan == null || _loader.Scan.Root == null || !RoomBoundary.IsReady) return RoomReskin.NotReadyText;
            return null;
        }

        private void Lookup(bool force)
        {
            float now = Time.unscaledTime;
            if (!force && now < _nextLookup) return;
            _nextLookup = now + LookupInterval;
            if (_loader == null) _loader = FindFirstObjectByType<ScanLoadController>();
            if (_rig == null) _rig = FindFirstObjectByType<StereoRig>();
            if (_camera.Controller == null) _camera.Controller = FindFirstObjectByType<PassthroughController>();
        }

        private void Update()
        {
            Lookup(false);
            ReskinRun run = Run;
            if (!run.IsActive)
            {
                if (run.EndReason == null) _idleStatus = Problem() ?? "Off";
                UpdateCounter();
                return;
            }
            if (RoomReskin.ThemeIndex != _appliedTheme)
            {
                _appliedTheme = RoomReskin.ThemeIndex;
                run.SetTheme(ReskinTheme.Get(_appliedTheme), RoomBoundary.FloorY);
            }
            else
            {
                run.SetFloor(RoomBoundary.FloorY);
            }

            float now = Time.unscaledTime;
            int n = 0;
            Transform head = _rig != null ? _rig.transform : (Camera.main != null ? Camera.main.transform : null);
            if (head != null) _actors[n++] = head.position;
            n += ReskinHands.CopyFresh(_actors, n, now);
            GameObject root = _loader != null && _loader.Scan != null ? _loader.Scan.Root : null;
            run.Tick(Time.unscaledDeltaTime, now, _actors, n, root, RoomBoundary.IsReady);
            UpdateCounter();
        }

        // The counter hangs on the head so it stays in view.
        private void UpdateCounter()
        {
            ReskinRun run = Run;
            if (run.Version == _shownVersion && _counter != null) return;
            _shownVersion = run.Version;
            bool show = run.IsActive && !run.IsPaused;
            if (_counter == null)
            {
                if (!show || _rig == null) return;
                _counter = ScanLoadController.BuildLabel(_rig.transform);
                _counter.gameObject.name = "ReskinCounter";
                _counter.transform.localPosition = CounterOffset;
            }
            if (show) _counter.text = run.Game.State == ReskinState.Finished
                ? "All " + run.Game.Total + " found in " + ReskinGame.FormatTime(run.Game.Elapsed)
                : run.Game.CollectedCount + "/" + run.Game.Total;
            if (_counter.gameObject.activeSelf != show) _counter.gameObject.SetActive(show);
        }
    }
}
