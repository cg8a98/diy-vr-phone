using System;
using DiyVr.Core;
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

        // Where the panel sits: a seated person looks down at it, so it is small, close and tilted to face the eyes.
        public const float Distance = 1.5f;
        public const float CentreDrop = 0.66f;     // metres below eye level (about 24 degrees at 1.5 m)
        public const float RootScale = 0.75f;      // the kit's rows are made for 2 m; at 1.5 m x 0.75 they look the same size
        public const float MaxHeight = 0.95f;
        public const float MaxBottomDrop = 1.1f;   // the lower edge is never lower than this below the eye

        /// <summary>Height in the world of a kit panel of <paramref name="kitHeight"/> after scaling.</summary>
        public static float WorldHeight(float kitHeight) { return kitHeight * RootScale; }

        /// <summary>How far below the eye the lower edge ends up.</summary>
        public static float BottomDrop(float kitHeight) { return CentreDrop + WorldHeight(kitHeight) * 0.5f; }

        /// <summary>Pitch (degrees) that makes the panel face the eyes from where it hangs.</summary>
        public static float TiltDegrees() { return Mathf.Atan2(CentreDrop, Distance) * Mathf.Rad2Deg; }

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
    /// The cinema controls: a small panel below the screen. Main page: position, jumps, play/pause, sound, subtitles, recentre, stop,
    /// close and "Picture..."; second page: 3D mode, swap eyes, size, distance, curve. Works for any video, also local files. Opens
    /// from the home tile and shows for a few seconds when a film starts. Sized and tilted so a seated person reaches all of it
    /// without looking far down.
    /// </summary>
    public sealed class CinemaControls : MonoBehaviour
    {
        private const float RefreshSeconds = 0.25f;

        public static CinemaControls Instance { get; private set; }

        /// <summary>The main page.</summary>
        public UiPanel Panel { get; private set; }
        /// <summary>The "Picture..." page.</summary>
        public UiPanel PicturePanel { get; private set; }
        public bool IsShown { get { return (Panel != null && Panel.IsShown) || (PicturePanel != null && PicturePanel.IsShown); } }

        private UiLabel _info;
        private UiSlider _pos, _curve;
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

        /// <summary>Builds both pages (hidden). Public so an EditMode test can run it.</summary>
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
            p.AddButton("Recentre", () => { Cinema.RecenterScreen(); Keep(); }, 4, 0);
            p.AddButton("Stop", () => { Cinema.Stop(); Hide(); }, 4, 1);
            p.AddButton("Picture...", () => SwitchTo(false), 4, 2);
            p.AddButton("Close", Hide, 4, 3);
            p.Finish();
            Prepare(p);
            Panel = p;

            var q = UiPanel.Create("Cinema picture", 1.9f);
            q.AddLabel("Picture", true);
            _mode = q.AddButton("2D", () => { Cinema.StereoMode = StereoLayout.Next(Cinema.StereoMode); Keep(); }, 2, 0);
            _swap = q.AddToggle("Swap eyes", Cinema.SwapEyes, v => { Cinema.SwapEyes = v; Keep(); }, 2, 1);
            q.AddButton("Smaller", () => { Cinema.ScreenWidth -= ControlsLogic.SizeStep; Keep(); }, 4, 0);
            q.AddButton("Bigger", () => { Cinema.ScreenWidth += ControlsLogic.SizeStep; Keep(); }, 4, 1);
            q.AddButton("Closer", () => { Cinema.ScreenDistance -= ControlsLogic.DistanceStep; Keep(); }, 4, 2);
            q.AddButton("Farther", () => { Cinema.ScreenDistance += ControlsLogic.DistanceStep; Keep(); }, 4, 3);
            _curve = q.AddSlider("Curve", 0f, 1f, 0.1f, Cinema.ScreenCurvature, v => { Cinema.ScreenCurvature = v; Keep(); });
            q.AddButton("Back", () => SwitchTo(true));
            q.Finish();
            Prepare(q);
            PicturePanel = q;
        }

        private static void Prepare(UiPanel p)
        {
            p.transform.localScale = Vector3.one * ControlsLogic.RootScale;
            p.Hide();
        }

        public void Show(bool autoHide)
        {
            Build();
            Panel.Show();
            PicturePanel.Hide();
            Place(Panel);
            Place(PicturePanel);
            _hideAt = autoHide ? Time.unscaledTime + ControlsLogic.AutoHideSeconds : 0f;
            _nextRefresh = 0f;
            Refresh(true);
        }

        public void Hide()
        {
            if (Panel != null) Panel.Hide();
            if (PicturePanel != null) PicturePanel.Hide();
        }

        public void Toggle() { if (IsShown) Hide(); else Show(false); }

        private void SwitchTo(bool main)
        {
            if (main) { PicturePanel.Hide(); Panel.Show(); } else { Panel.Hide(); PicturePanel.Show(); }
            _hideAt = 0f; // someone is using it: no auto hide
            Refresh(true);
        }

        private void Keep() { if (_hideAt > 0f) _hideAt = Time.unscaledTime + ControlsLogic.AutoHideSeconds; }

        /// <summary>Where a page hangs for a head at <paramref name="headPos"/> looking along <paramref name="headForward"/>. Pure maths, public for the test.</summary>
        public static void PlacementFor(UiPanel p, Vector3 headPos, Vector3 headForward, out Vector3 position, out Quaternion rotation)
        {
            Vector3 flat = UiPlacement.FlatForward(headForward);
            Vector3 centre = headPos + flat * ControlsLogic.Distance + Vector3.down * ControlsLogic.CentreDrop;
            rotation = UiPlacement.Rotation(headForward) * Quaternion.Euler(ControlsLogic.TiltDegrees(), 0f, 0f);
            // the panel's origin is its top centre
            position = centre + rotation * (Vector3.up * (ControlsLogic.WorldHeight(p.Height) * 0.5f));
        }

        private void Place(UiPanel p)
        {
            var head = HeadFinder.Get();
            if (head == null) return;
            Vector3 pos; Quaternion rot;
            PlacementFor(p, head.position, head.forward, out pos, out rot);
            p.transform.SetPositionAndRotation(pos, rot);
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

        private UiPanel _paused;

        private void Update() { RunUpdate(); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate()
        {
            // Hidden while a PC game is on screen; the same page comes back afterwards.
            if (PcPicture.Shown)
            {
                if (IsShown) { _paused = Panel.IsShown ? Panel : PicturePanel; Panel.Hide(); PicturePanel.Hide(); }
                return;
            }
            if (_paused != null)
            {
                _paused.Show();
                _paused = null;
                if (_hideAt > 0f) _hideAt = Time.unscaledTime + ControlsLogic.AutoHideSeconds;
            }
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
