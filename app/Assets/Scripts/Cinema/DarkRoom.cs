using DiyVr.Passthrough;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>
    /// Dark room mode, as pure logic: while a video session is open the test grid and the camera view are hidden, and
    /// when it ends they come back the way they were.
    /// </summary>
    public sealed class DarkRoomState
    {
        public bool Active { get; private set; }
        /// <summary>Whether the camera view was on when the room went dark (restored on exit).</summary>
        public bool PassthroughWasOn { get; private set; }

        public void Enter(bool passthroughIsOn)
        {
            if (Active) return;
            Active = true;
            PassthroughWasOn = passthroughIsOn;
        }

        /// <summary>Leaves dark mode; returns whether the camera view should be turned back on.</summary>
        public bool Exit()
        {
            if (!Active) return false;
            Active = false;
            return PassthroughWasOn;
        }

        /// <summary>The grid's visibility under this mode (the normal rule when not dark).</summary>
        public bool GridVisible(bool passthroughIsOn)
        {
            return !Active && SceneVisibility.TestGridVisible(passthroughIsOn);
        }

        /// <summary>True for the states in which a video session holds the room dark.</summary>
        public static bool WantsDark(CinemaState state)
        {
            return state == CinemaState.Buffering || state == CinemaState.Paused || state == CinemaState.Playing;
        }
    }

    /// <summary>Applies <see cref="DarkRoomState"/> to the real grid and camera view. Missing parts are simply skipped.</summary>
    public sealed class DarkRoomApplier
    {
        private readonly DarkRoomState _state = new DarkRoomState();
        private PassthroughController _passthrough;
        private StereoTestContent _content;

        public bool Active { get { return _state.Active; } }

        private void Find()
        {
            if (_passthrough == null) _passthrough = Object.FindFirstObjectByType<PassthroughController>();
            if (_content == null) _content = Object.FindFirstObjectByType<StereoTestContent>();
        }

        public void Enter()
        {
            if (_state.Active) return;
            Find();
            _state.Enter(_passthrough != null && _passthrough.IsVisible);
            if (_passthrough != null) _passthrough.SetManual(false);
            Refresh();
        }

        /// <summary>Keeps the grid hidden (other code re-shows it when the camera view changes). Call every frame while active.</summary>
        public void Refresh()
        {
            if (!_state.Active) return;
            if (_content != null) _content.SetGridVisible(false);
        }

        public void Exit()
        {
            if (!_state.Active) return;
            bool restore = _state.Exit();
            Find();
            if (_passthrough != null && restore) _passthrough.SetManual(true);
            if (_content != null) _content.SetGridVisible(_state.GridVisible(_passthrough != null && _passthrough.IsVisible));
        }
    }
}
