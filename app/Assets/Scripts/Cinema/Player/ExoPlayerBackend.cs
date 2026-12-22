using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>
    /// The real player: AndroidX Media3 ExoPlayer (hardware decoder) -> SurfaceTexture -> RGBA texture, all on the GPU.
    /// Only works on the phone; in the editor and in tests it reports "needs the phone".
    /// </summary>
    public sealed class ExoPlayerBackend : ICinemaPlayer
    {
        public const double GlSetupTimeoutSeconds = 4.0;
        private const float PollInterval = 0.1f;

        private readonly PlaybackStateMachine _machine = new PlaybackStateMachine();
        private readonly List<MediaTrack> _audio = new List<MediaTrack>();
        private readonly List<MediaTrack> _subtitles = new List<MediaTrack>();
        private string _status = "Cinema: nothing playing";
        private string _cue = string.Empty;
        private double _position, _duration, _buffered;
        private int _videoWidth, _videoHeight;
        private float _videoAspect = 16f / 9f;
        private Texture2D _texture;
        private int _textureVersion;
        private int _javaTextureVersion;
        private float _nextPoll;
        private int _cueRevision, _tracksRevision, _errorRevision;
        private float _openedAt;
        private bool _glWasReady;
        private bool _disposed;
        private string _lastError = string.Empty;

#if UNITY_ANDROID && !UNITY_EDITOR
        private AndroidJavaObject _java;
#endif

        public string BackendName { get { return "ExoPlayer"; } }
        public CinemaState State { get { return _machine.State; } }
        public string Status { get { return _status; } }
        public double PositionSeconds { get { return _position; } }
        public double DurationSeconds { get { return _duration; } }
        public double BufferedSeconds { get { return _buffered; } }
        public Texture VideoTexture { get { return _texture; } }
        public int VideoWidth { get { return _videoWidth; } }
        public int VideoHeight { get { return _videoHeight; } }
        public float VideoAspect { get { return _videoAspect; } }
        public int TextureVersion { get { return _textureVersion; } }
        public IReadOnlyList<MediaTrack> AudioTracks { get { return _audio; } }
        public IReadOnlyList<MediaTrack> SubtitleTracks { get { return _subtitles; } }
        public string CurrentSubtitle { get { return _cue; } }
        /// <summary>True when the render-thread setup failed or never ran (the controller then switches to the fallback).</summary>
        public bool GlSetupFailed { get; private set; }
        public string GlProblem { get; private set; }

        public event Action<CinemaState> StateChanged;
        public event Action Ended;
        public event Action<string> Error;

        public static bool Supported
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        public void Open(PlayRequest request)
        {
            GlSetupFailed = false;
            GlProblem = null;
            _lastError = string.Empty;
            _cue = string.Empty;
            _position = _duration = _buffered = 0;
            _audio.Clear();
            _subtitles.Clear();
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                if (_java == null)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        _java = new AndroidJavaObject("com.diyvr.cinema.CinemaPlayer", activity);
                    }
                    RenderThreadBridge.Bind(_java);
                    RenderThreadBridge.Issue(RenderThreadBridge.EventInit);
                }
                _openedAt = Time.realtimeSinceStartup;
                SetState(_machine.Open());
                _status = "Cinema: opening " + (string.IsNullOrEmpty(request.Title) ? "video" : request.Title);
                _java.Call("open", request.Url, request.Headers ?? string.Empty, (long)Math.Max(0, request.StartSeconds * 1000.0));
            }
            catch (Exception e)
            {
                Fail("could not start the player: " + e.Message);
            }
#else
            SetState(_machine.Open());
            Fail("the video player only works on the phone");
#endif
        }

        public void Play() { CallVoid("play"); }
        public void Pause() { CallVoid("pause"); }
        public void Seek(double seconds) { CallVoid("seekTo", (long)(Math.Max(0, seconds) * 1000.0)); }

        public void Stop()
        {
            CallVoid("stop");
            _cue = string.Empty;
            _position = 0;
            SetState(_machine.Stop());
            _status = "Cinema: nothing playing";
        }

        public void SelectAudioTrack(int index) { CallVoid("selectAudio", index); }
        public void SelectSubtitleTrack(int index) { CallVoid("selectText", index); }

        public void Tick()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_java == null || _disposed) return;
            if (_machine.Opened)
            {
                RenderThreadBridge.Issue(RenderThreadBridge.EventUpdate);
            }
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            try
            {
                Poll();
            }
            catch (Exception e)
            {
                Fail("lost contact with the player: " + e.Message);
            }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void Poll()
        {
            if (!_machine.Opened) return;
            bool glReady = _java.Call<bool>("isGlReady");
            if (glReady) _glWasReady = true;
            if (!glReady && !GlSetupFailed && Time.realtimeSinceStartup - _openedAt > GlSetupTimeoutSeconds)
            {
                GlSetupFailed = true;
                GlProblem = _java.Call<string>("getGlError");
                if (string.IsNullOrEmpty(GlProblem)) GlProblem = "the render thread never ran the video setup";
                Fail("video setup failed: " + GlProblem);
                return;
            }
            _position = _java.Call<long>("getPositionMs") / 1000.0;
            _duration = _java.Call<long>("getDurationMs") / 1000.0;
            _buffered = _java.Call<long>("getBufferedMs") / 1000.0;
            _videoWidth = _java.Call<int>("getVideoWidth");
            _videoHeight = _java.Call<int>("getVideoHeight");
            float aspect = _java.Call<float>("getVideoAspect");
            if (aspect > 0.1f) _videoAspect = aspect;

            int texVersion = _java.Call<int>("getTextureVersion");
            if (texVersion != _javaTextureVersion)
            {
                int id = _java.Call<int>("getTextureId");
                int w = _java.Call<int>("getTextureWidth");
                int h = _java.Call<int>("getTextureHeight");
                if (id != 0 && w > 0 && h > 0)
                {
                    var old = _texture;
                    // linear = true: the picture is stored sRGB-encoded and the screen shader converts it itself.
                    _texture = Texture2D.CreateExternalTexture(w, h, TextureFormat.RGBA32, false, true, (IntPtr)id);
                    _texture.filterMode = FilterMode.Bilinear;
                    _texture.wrapMode = TextureWrapMode.Clamp;
                    if (old != null) UnityEngine.Object.Destroy(old);
                    _javaTextureVersion = texVersion;
                    _textureVersion++;
                }
            }

            int cueRev = _java.Call<int>("getCueRevision");
            if (cueRev != _cueRevision) { _cueRevision = cueRev; _cue = _java.Call<string>("getCue") ?? string.Empty; }
            int tracksRev = _java.Call<int>("getTracksRevision");
            if (tracksRev != _tracksRevision) { _tracksRevision = tracksRev; ParseTracks(_java.Call<string>("getTracks")); }

            int errRev = _java.Call<int>("getErrorRevision");
            bool hasError = errRev != _errorRevision;
            if (hasError)
            {
                _errorRevision = errRev;
                Fail(_java.Call<string>("getError"));
                return;
            }
            bool ended;
            bool changed = _machine.Update(_java.Call<int>("getExoState"), _java.Call<bool>("getPlayWhenReady"), false, out ended);
            if (changed) { UpdateStatus(); SetState(_machine.State); }
            if (ended && Ended != null) Ended();
        }
#endif

        private void UpdateStatus()
        {
            switch (_machine.State)
            {
                case CinemaState.Buffering: _status = "Cinema: loading"; break;
                case CinemaState.Paused: _status = "Cinema: paused"; break;
                case CinemaState.Playing: _status = "Cinema: playing"; break;
                case CinemaState.Ended: _status = "Cinema: finished"; break;
            }
        }

        /// <summary>Parses the tab-separated track list the Java side publishes (kind, index, selected, language, label, detail).</summary>
        public void ParseTracks(string text)
        {
            _audio.Clear();
            _subtitles.Clear();
            if (string.IsNullOrEmpty(text)) return;
            foreach (string line in text.Split('\n'))
            {
                string[] f = line.Split('\t');
                if (f.Length < 6) continue;
                int index;
                if (!int.TryParse(f[1], out index)) continue;
                var track = new MediaTrack
                {
                    Kind = f[0] == "A" ? TrackKind.Audio : TrackKind.Subtitle,
                    Index = index,
                    Selected = f[2] == "1",
                    Language = f[3],
                    Label = f[4],
                    Detail = f[5]
                };
                (track.Kind == TrackKind.Audio ? _audio : _subtitles).Add(track);
            }
        }

        private void Fail(string message)
        {
            _lastError = string.IsNullOrEmpty(message) ? "unknown error" : message;
            _status = "Cinema: " + _lastError;
            // Stay in the error state until the next Open or Stop.
            bool ended;
            if (_machine.Opened) _machine.Update(PlaybackStateMachine.ExoIdle, false, true, out ended);
            SetState(_machine.State);
            if (Error != null) Error(_lastError);
        }

        private void SetState(CinemaState state)
        {
            if (state == _lastNotified) return;
            _lastNotified = state;
            if (StateChanged != null) StateChanged(state);
        }
        private CinemaState _lastNotified;

        private void CallVoid(string method, params object[] args)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_java == null) return;
            try { _java.Call(method, args); }
            catch (Exception e) { Fail("player call failed: " + e.Message); }
#endif
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_java != null)
            {
                try
                {
                    _java.Call("dispose");
                    RenderThreadBridge.Issue(RenderThreadBridge.EventRelease);
                }
                catch (Exception) { }
                // Not disposed here: the release event above is still queued and needs it (RenderThreadBridge holds it).
                _java = null;
            }
#endif
            if (_texture != null) UnityEngine.Object.Destroy(_texture);
            _texture = null;
        }
    }
}
