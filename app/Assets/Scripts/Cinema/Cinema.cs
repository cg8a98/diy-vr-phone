using System;
using System.Collections.Generic;

namespace DiyVr.Movies
{
    /// <summary>
    /// The way into the cinema for the rest of the app (the Jellyfin browser, the home menu). Everything is safe to call
    /// before the cinema exists: it does nothing and Status says why.
    /// </summary>
    public static class Cinema
    {
        private static CinemaController C { get { return CinemaController.Instance; } }

        /// <summary>Raised when a video is about to start, before the room is darkened.</summary>
        public static event Action Starting;
        internal static void RaiseStarting() { var h = Starting; if (h != null) h(); }

        /// <summary>
        /// Starts a video. <paramref name="url"/> is an http(s) address (HLS too) or a content:// / file:// address.
        /// <paramref name="headers"/> go with every request (for example Jellyfin's auth header). Plain http is allowed only
        /// to private network addresses. <paramref name="stereoMode"/> null = guess from the title or file name.
        /// Returns false (and sets Status) when the address is refused or the cinema is missing.
        /// </summary>
        public static bool Play(string url, IDictionary<string, string> headers = null, string title = null,
            StereoMode? stereoMode = null, double startSeconds = 0)
        {
            return C != null && C.Play(url, headers, title, stereoMode, startSeconds);
        }

        public static void Pause() { if (C != null) C.Pause(); }
        public static void Resume() { if (C != null) C.Resume(); }
        public static void TogglePause() { if (C != null) C.TogglePause(); }
        public static void Seek(double seconds) { if (C != null) C.Seek(seconds); }
        public static void Stop() { if (C != null) C.Stop(); }

        /// <summary>Temporary test route: Android's file picker, then plays the chosen video.</summary>
        public static bool PickLocalFile() { return C != null && C.PickLocalFile(); }

        public static CinemaState State { get { return C != null && C.Player != null ? C.Player.State : CinemaState.Idle; } }
        /// <summary>Changes on every accepted Play or picked local file; 0 before the cinema exists.</summary>
        public static int PlayId { get { return C != null ? C.PlayId : 0; } }
        public static string Status { get { return C != null ? C.Status : "Cinema: not started"; } }
        public static string Title { get { return C != null ? C.Title : null; } }
        public static double Position { get { return C != null && C.Player != null ? C.Player.PositionSeconds : 0; } }
        public static double Duration { get { return C != null && C.Player != null ? C.Player.DurationSeconds : 0; } }

        /// <summary>True while a video plays or loads: hand tracking and plane detection may slow down.</summary>
        public static bool PlaybackActive { get { return C != null && C.PlaybackActive; } }
        /// <summary>True while the cinema holds the room dark (a video is open).</summary>
        public static bool SessionActive { get { return C != null && C.DarkRoomActive; } }

        private static readonly IReadOnlyList<MediaTrack> NoTracks = new List<MediaTrack>();
        public static IReadOnlyList<MediaTrack> AudioTracks { get { return C != null && C.Player != null ? C.Player.AudioTracks : NoTracks; } }
        public static IReadOnlyList<MediaTrack> SubtitleTracks { get { return C != null && C.Player != null ? C.Player.SubtitleTracks : NoTracks; } }
        public static void SelectAudioTrack(int index) { if (C != null && C.Player != null) C.Player.SelectAudioTrack(index); }
        /// <summary>-1 = subtitles off.</summary>
        public static void SelectSubtitleTrack(int index) { if (C != null && C.Player != null) C.Player.SelectSubtitleTrack(index); }
        /// <summary>Use the text of an .srt or .vtt file as the subtitles (instead of the video's own).</summary>
        public static void SetExternalSubtitles(string srtOrVtt) { if (C != null) C.SetExternalSubtitles(srtOrVtt); }

        // Screen
        public static StereoMode StereoMode { get { return C != null ? C.Settings.Stereo : StereoMode.Mono2D; } set { if (C != null) C.SetStereo(value); } }
        public static bool SwapEyes { get { return C != null && C.Settings.SwapEyes; } set { if (C != null) C.Settings.SwapEyes = value; } }
        public static float ScreenDistance { get { return C != null ? C.Settings.Distance : ScreenSettings.DefaultDistance; } set { if (C != null) C.Settings.Distance = value; } }
        public static float ScreenWidth { get { return C != null ? C.Settings.Width : ScreenSettings.DefaultWidth; } set { if (C != null) C.Settings.Width = value; } }
        public static float ScreenCurvature { get { return C != null ? C.Settings.Curvature : ScreenSettings.DefaultCurvature; } set { if (C != null) C.Settings.Curvature = value; } }
        public static bool DarkRoom { get { return C == null || C.Settings.DarkRoom; } set { if (C != null) C.Settings.DarkRoom = value; } }
        public static float SubtitleScale { get { return C != null ? C.Settings.SubtitleScale : 1f; } set { if (C != null) C.Settings.SubtitleScale = Math.Max(0.5f, Math.Min(3f, value)); } }
        public static void RecenterScreen() { if (C != null) C.RecenterScreen(); }

        public static event Action<CinemaState> StateChanged
        {
            add { Pending.StateChanged += value; Hook(); }
            remove { Pending.StateChanged -= value; }
        }
        public static event Action Ended
        {
            add { Pending.Ended += value; Hook(); }
            remove { Pending.Ended -= value; }
        }
        public static event Action<string> Error
        {
            add { Pending.Error += value; Hook(); }
            remove { Pending.Error -= value; }
        }

        // Subscribers may register before the controller exists, so the events pass through a relay the controller feeds.
        private sealed class Relay
        {
            public Action<CinemaState> StateChanged;
            public Action Ended;
            public Action<string> Error;
        }
        private static readonly Relay Pending = new Relay();
        private static CinemaController _hooked;

        private static void Hook()
        {
            if (C == null || _hooked == C) return;
            _hooked = C;
            C.StateChanged += s => { if (Pending.StateChanged != null) Pending.StateChanged(s); };
            C.Ended += () => { if (Pending.Ended != null) Pending.Ended(); };
            C.Error += m => { if (Pending.Error != null) Pending.Error(m); };
        }

        /// <summary>Called by the bootstrap once the controller exists, so earlier subscribers start receiving events.</summary>
        internal static void OnControllerReady() { Hook(); }
    }
}
