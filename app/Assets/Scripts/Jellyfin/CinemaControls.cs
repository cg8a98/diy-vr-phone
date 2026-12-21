using System;
using DiyVr.Movies;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Jellyfin
{
    /// <summary>The controls panel's pure rules (tested without a scene).</summary>
    public static class ControlsLogic
    {
        public const double SmallStep = 10, BigStep = 30;
        public const float AutoHideSeconds = 6f;
        public const float DistanceStep = 0.5f, SizeStep = 0.5f;
        public const int SliderMax = 1000;

        /// <summary>Where a jump lands: never before the start, never past the end (when the length is known).</summary>
        public static double Jump(double position, double delta, double duration)
        {
            double t = position + delta;
            if (t < 0) t = 0;
            if (duration > 0 && t > duration) t = duration;
            return t;
        }

        public static int SliderFromPosition(double position, double duration)
        {
            if (duration <= 0) return 0;
            return (int)Math.Max(0, Math.Min(SliderMax, Math.Round(position / duration * SliderMax)));
        }

        public static double PositionFromSlider(float value, double duration)
        {
            return duration <= 0 ? 0 : Math.Max(0, Math.Min(1, value / SliderMax)) * duration;
        }

        /// <summary>The next track in a list that ends with "off": returns the new selected index, -1 = off. <paramref name="current"/> = -1 for off.</summary>
        public static int NextTrack(int current, int count, bool canBeOff)
        {
            if (count <= 0) return -1;
            int next = current + 1;
            if (next >= count) return canBeOff ? -1 : 0;
            return next;
        }

        public static bool ShouldAutoShow(CinemaState previous, CinemaState now, bool alreadyShownForThisFilm)
        {
            return now == CinemaState.Playing && previous != CinemaState.Playing && !alreadyShownForThisFilm;
        }
    }

    /// <summary>
    /// The cinema controls: a panel below the screen with play/pause, jumps, a position slider, sound and subtitle choice, 3D mode,
    /// screen size, distance and curve, recentre and stop. Works for any video, also local files. Opens from the home tile and
    /// shows for a few seconds when a film starts. It sits below the screen's lower edge so it does not cover the picture.
    /// </summary>
    public sealed class CinemaControls : MonoBehaviour
    {
        public const float PanelDistance = 1.7f;
        public const float TopBelowEye = 0.62f;
        private const float RefreshSeconds = 0.25f;

        public static CinemaControls Instance { get; private set; }

        public UiPanel Panel { get; private set; }
        public bool IsShown { get { return Panel != null && Panel.IsShown; } }

        private UiLabel _info;
        private UiSlider _pos;
        private UiButton _playPause, _audio, _subs, _mode;
        private UiToggle _swap;
        private float _nextRefresh, _hideAt, _lastUserSeek = -10f;
        private bool _autoShown;
        private CinemaState _prev = CinemaState.Idle;
        private int _shownSecond = -1;
        private string _lastInfo;

        private void Awake() { Instance = this; }
        private void OnDestroy() { if (Instance == this) Instance = null; }

        public void Init() { Instance = this; }

        /// <summary>Builds the panel (hidden). Public so an EditMode test can run it.</summary>
        public void Build()
        {
            if (Panel != null) return;
            var p = UiPanel.Create("Cinema controls", 1.9f);
            _info = p.AddLabel("Cinema", true);
            _pos = p.AddSlider("0:00", 0, ControlsLogic.SliderMax, 1, 0, OnSeekSlider);
            p.AddButton("-30 s", () => Jump(-ControlsLogic.BigStep), 5, 0);
            p.AddButton("-10 s", () => Jump(-ControlsLogic.SmallStep), 5, 1);
            _playPause = p.AddButton("Pause", () => { Cinema.TogglePause(); Keep(); }, 5, 2);
            p.AddButton("+10 s", () => Jump(ControlsLogic.SmallStep), 5, 3);
            p.AddButton("+30 s", () => Jump(ControlsLogic.BigStep), 5, 4);
            _audio = p.AddButton("Sound", CycleAudio, 2, 0);
            _subs = p.AddButton("Subtitles", CycleSubtitles, 2, 1);
            _mode = p.AddButton("2D", () => { Cinema.StereoMode = StereoLayout.Next(Cinema.StereoMode); Keep(); }, 2, 0);
            _swap = p.AddToggle("Swap eyes", Cinema.SwapEyes, v => { Cinema.SwapEyes = v; Keep(); }, 2, 1);
            p.AddButton("Smaller", () => { Cinema.ScreenWidth -= ControlsLogic.SizeStep; Keep(); }, 4, 0);
            p.AddButton("Bigger", () => { Cinema.ScreenWidth += ControlsLogic.SizeStep; Keep(); }, 4, 1);
            p.AddButton("Closer", () => { Cinema.ScreenDistance -= ControlsLogic.DistanceStep; Keep(); }, 4, 2);
            p.AddButton("Farther", () => { Cinema.ScreenDistance += ControlsLogic.DistanceStep; Keep(); }, 4, 3);
            p.AddSlider("Curve", 0f, 1f, 0.1f, Cinema.ScreenCurvature, v => { Cinema.ScreenCurvature = v; Keep(); });
            p.AddButton("Recentre", () => { Cinema.RecenterScreen(); Keep(); }, 3, 0);
            p.AddButton("Stop", () => { Cinema.Stop(); Hide(); }, 3, 1);
            p.AddButton("Close", Hide, 3, 2);
            p.Finish();
            p.Hide();
            Panel = p;
        }

        public void Show(bool autoHide)
        {
            Build();
            Place();
            Panel.Show();
            _hideAt = autoHide ? Time.unscaledTime + ControlsLogic.AutoHideSeconds : 0f;
            _nextRefresh = 0f;
            Refresh(true);
        }

        public void Hide() { if (Panel != null) Panel.Hide(); }

        public void Toggle() { if (IsShown) Hide(); else Show(false); }

        private void Keep() { if (_hideAt > 0f) _hideAt = Time.unscaledTime + ControlsLogic.AutoHideSeconds; }

        /// <summary>Below the screen's lower edge (about 20 degrees under eye level) and closer than the screen.</summary>
        private void Place()
        {
            var head = HeadFinder.Get();
            if (head == null) return;
            Vector3 fwd = UiPlacement.FlatForward(head.forward);
            Panel.transform.SetPositionAndRotation(head.position + fwd * PanelDistance + Vector3.down * TopBelowEye, UiPlacement.Rotation(head.forward));
        }

        private void Jump(double delta)
        {
            Cinema.Seek(ControlsLogic.Jump(Cinema.Position, delta, Cinema.Duration));
            Keep();
        }

        private void OnSeekSlider(float value)
        {
            _lastUserSeek = Time.unscaledTime;
            Cinema.Seek(ControlsLogic.PositionFromSlider(value, Cinema.Duration));
            Keep();
        }

        private void CycleAudio()
        {
            var tracks = Cinema.AudioTracks;
            if (tracks.Count < 2) return;
            int cur = SelectedIndex(tracks);
            int next = ControlsLogic.NextTrack(cur, tracks.Count, false);
            Cinema.SelectAudioTrack(tracks[next].Index);
            Keep();
        }

        private void CycleSubtitles()
        {
            var jf = JellyfinPlayback.Instance;
            var tracks = Cinema.SubtitleTracks;
            if (tracks.Count == 0 && jf != null && jf.ExternalSubtitlesAvailable) { jf.ToggleExternalSubtitles(); Keep(); return; }
            if (tracks.Count == 0) return;
            int cur = SelectedIndex(tracks);
            int next = ControlsLogic.NextTrack(cur, tracks.Count, true);
            Cinema.SelectSubtitleTrack(next < 0 ? -1 : tracks[next].Index);
            Keep();
        }

        private static int SelectedIndex(System.Collections.Generic.IReadOnlyList<MediaTrack> tracks)
        {
            for (int i = 0; i < tracks.Count; i++) if (tracks[i].Selected) return i;
            return -1;
        }

        private void Update()
        {
            var state = Cinema.State;
            if (ControlsLogic.ShouldAutoShow(_prev, state, _autoShown)) { _autoShown = true; Show(true); }
            if (state == CinemaState.Idle || state == CinemaState.Ended || state == CinemaState.Error) _autoShown = false;
            _prev = state;

            if (!IsShown) return;
            if (_hideAt > 0f)
            {
                if (AnyGazed()) _hideAt = Time.unscaledTime + ControlsLogic.AutoHideSeconds;
                else if (Time.unscaledTime >= _hideAt) { Hide(); return; }
            }
            if (Time.unscaledTime >= _nextRefresh) { _nextRefresh = Time.unscaledTime + RefreshSeconds; Refresh(false); }
        }

        private bool AnyGazed()
        {
            var els = Panel.Elements;
            for (int i = 0; i < els.Count; i++) if (els[i] != null && els[i].IsGazed) return true;
            return false;
        }

        /// <summary>Redraws the changing texts (a few times a second, only what changed).</summary>
        public void Refresh(bool force)
        {
            if (Panel == null) return;
            double pos = Cinema.Position, dur = Cinema.Duration;
            int sec = (int)pos;
            if (force || sec != _shownSecond)
            {
                _shownSecond = sec;
                _pos.Label.Text = JfText.Clock(pos);
            }
            if (Time.unscaledTime - _lastUserSeek > 1.5f) _pos.SetValue(ControlsLogic.SliderFromPosition(pos, dur), false);

            string title = Cinema.Title;
            string info = string.IsNullOrEmpty(title) ? Cinema.Status : title;
            if (dur > 0) info += "  -  " + JfText.Clock(dur);
            if (info != _lastInfo) { _lastInfo = info; _info.Text = info; }

            var state = Cinema.State;
            _playPause.Text = state == CinemaState.Playing ? "Pause" : "Play";
            _playPause.Interactable = state == CinemaState.Playing || state == CinemaState.Paused;

            var audio = Cinema.AudioTracks;
            int ai = SelectedIndex(audio);
            _audio.Text = audio.Count == 0 ? "Sound: -" : ai >= 0 ? "Sound: " + audio[ai].DisplayName : "Sound";
            _audio.Interactable = audio.Count > 1;

            var subs = Cinema.SubtitleTracks;
            var jf = JellyfinPlayback.Instance;
            bool ext = subs.Count == 0 && jf != null && jf.ExternalSubtitlesAvailable;
            int si = SelectedIndex(subs);
            _subs.Text = ext ? (jf.ExternalSubtitlesOn ? "Subtitles: on" : "Subtitles: off") : subs.Count == 0 ? "Subtitles: -" : si >= 0 ? "Subtitles: " + subs[si].DisplayName : "Subtitles: off";
            _subs.Interactable = ext || subs.Count > 0;

            _mode.Text = StereoLayout.Label(Cinema.StereoMode);
            _swap.SetValue(Cinema.SwapEyes, false);
        }
    }
}
