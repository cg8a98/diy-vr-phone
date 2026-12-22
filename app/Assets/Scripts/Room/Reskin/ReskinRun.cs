using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>The camera view as the re-skin needs it. The real one is the passthrough controller; tests use a fake.</summary>
    public interface IReskinCamera
    {
        /// <summary>True while the camera view is switched on by hand (or by a peek).</summary>
        bool ManualOn { get; }
        /// <summary>True while any camera view is showing (by hand, a peek or because tracking was lost).</summary>
        bool Visible { get; }
        void SetManual(bool on);
    }

    /// <summary>
    /// One re-skin session: themed material on the scan, collectibles, the game, and putting everything back.
    /// A plain class so EditMode tests can run it without the phone. <see cref="ReskinController"/> is the thin glue.
    /// While the camera view is showing (tracking lost, a peek, or switched on by hand) the game pauses and the
    /// collectibles are hidden; it carries on when the view goes away.
    /// </summary>
    public sealed class ReskinRun
    {
        private readonly IReskinCamera _camera;
        private readonly ReskinGame _game = new ReskinGame();
        private readonly ReskinMaterialSwap _swap = new ReskinMaterialSwap();
        private Material _material;
        private ReskinScene _scene;
        private GameObject _scanRoot;
        private ReskinTheme _theme;
        private bool _restoreCamera;
        private bool _paused;

        public ReskinRun(IReskinCamera camera) { _camera = camera; }

        public bool IsActive { get { return _game.IsActive; } }
        public bool IsPaused { get { return _paused; } }
        public ReskinGame Game { get { return _game; } }
        public ReskinScene Scene { get { return _scene; } }
        public Material Material { get { return _material; } }
        /// <summary>Why the last session ended on its own (scan gone, scan changed), or null.</summary>
        public string EndReason { get; private set; }
        /// <summary>Increases whenever the counter text should be refreshed.</summary>
        public int Version { get; private set; }

        /// <summary>
        /// Starts a session. <paramref name="positions"/> are the world positions of the collectibles (already at height).
        /// Returns null on success, otherwise the reason (nothing was changed).
        /// </summary>
        public string Start(GameObject scanRoot, System.Collections.Generic.IList<Vector3> positions, Shader themeShader, Shader gemShader, ReskinTheme theme, float floorY)
        {
            if (_game.IsActive) return "Already running";
            if (scanRoot == null) return "Load and align a scan first";
            if (themeShader == null) return "Re-skin: theme shader missing";
            if (positions == null || positions.Count == 0) return "No free floor spots found for the collectibles";

            _theme = theme;
            _material = new Material(themeShader) { name = "ReskinTheme" };
            theme.Apply(_material, floorY);
            int swapped = _swap.Apply(scanRoot, _material);
            if (swapped == 0)
            {
                ReskinUtil.Kill(_material);
                _material = null;
                return "The scan has no meshes to re-skin";
            }
            _scanRoot = scanRoot;
            _scene = ReskinScene.Build(positions, gemShader, theme.Collectible);
            _game.Collected += OnCollected;
            _game.Start(positions);

            // The re-skin is a virtual view: the camera view goes off (and comes back at the end if it was on).
            _restoreCamera = false;
            if (_camera != null && _camera.ManualOn)
            {
                _camera.SetManual(false);
                _restoreCamera = true;
            }
            EndReason = null;
            _paused = false;
            Version++;
            return null;
        }

        private void OnCollected(int index)
        {
            if (_scene != null) _scene.Pop(index, Time.unscaledTime);
            Version++;
        }

        public void ClearEndReason() { EndReason = null; }

        public void SetTheme(ReskinTheme theme, float floorY)
        {
            if (!_game.IsActive || theme == null) return;
            _theme = theme;
            theme.Apply(_material, floorY);
            if (_scene != null) _scene.SetColour(theme.Collectible);
        }

        public void SetFloor(float floorY)
        {
            if (_game.IsActive && _theme != null) _theme.ApplyFloor(_material, floorY);
        }

        /// <summary>
        /// Call every frame. <paramref name="currentScanRoot"/> is the scan root now loaded (null if none) and
        /// <paramref name="boundaryReady"/> whether the room boundary is still ready; if either no longer matches the
        /// session, it stops and puts everything back.
        /// </summary>
        public void Tick(float dt, float now, Vector3[] actors, int actorCount, GameObject currentScanRoot, bool boundaryReady)
        {
            if (!_game.IsActive) return;
            if (_scanRoot == null || currentScanRoot == null)
            {
                Stop("Re-skin stopped: the scan went away");
                return;
            }
            if (currentScanRoot != _scanRoot || !boundaryReady)
            {
                Stop("Re-skin stopped: the scan changed");
                return;
            }
            bool paused = _camera != null && _camera.Visible;
            if (paused != _paused)
            {
                _paused = paused;
                if (_scene != null) _scene.SetVisible(!paused);
                Version++;
            }
            _game.Tick(dt, actors, actorCount, paused);
            if (_game.State == ReskinState.Finished && _lastState != ReskinState.Finished) Version++;
            _lastState = _game.State;
            if (_scene != null && !paused) _scene.Animate(now);
        }

        private ReskinState _lastState;

        /// <summary>Ends the session: the scan gets its own materials back, the collectibles go, the camera view returns if it was on.</summary>
        public void Stop(string reason = null)
        {
            if (!_game.IsActive && _material == null) return;
            _swap.Restore();
            _game.Collected -= OnCollected;
            _game.Stop();
            if (_scene != null) { _scene.Dispose(); _scene = null; }
            ReskinUtil.Kill(_material);
            _material = null;
            _scanRoot = null;
            if (_restoreCamera && _camera != null && !_camera.ManualOn) _camera.SetManual(true);
            _restoreCamera = false;
            _paused = false;
            _lastState = ReskinState.Off;
            EndReason = reason;
            Version++;
        }
    }
}
