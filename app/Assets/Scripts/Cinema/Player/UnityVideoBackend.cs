using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace DiyVr.Movies
{
    /// <summary>
    /// Fallback player that uses Unity's own VideoPlayer. Used only when the ExoPlayer route cannot start (for example
    /// the render-thread setup fails on a phone). Limits: no request headers (a Jellyfin address with an api_key in the
    /// URL works, one needing a header does not), no audio or subtitle track choice, no HLS guarantee, and Unity decides
    /// which decoder is used.
    /// </summary>
    public sealed class UnityVideoBackend : ICinemaPlayer
    {
        private readonly PlaybackStateMachine _machine = new PlaybackStateMachine();
        private readonly List<MediaTrack> _none = new List<MediaTrack>();
        private GameObject _host;
        private VideoPlayer _player;
        private RenderTexture _texture;
        private string _status = "Cinema: nothing playing";
        private CinemaState _lastNotified;
        private bool _ended;
        private int _textureVersion;
        private double _pendingStart;
        private bool _prepared;

        public string BackendName { get { return "Unity VideoPlayer (fallback)"; } }
        public CinemaState State { get { return _machine.State; } }
        public string Status { get { return _status; } }
        public double PositionSeconds { get { return _player != null && _prepared ? _player.time : 0; } }
        public double DurationSeconds { get { return _player != null && _prepared ? _player.length : 0; } }
        public double BufferedSeconds { get { return PositionSeconds; } }
        public Texture VideoTexture { get { return _texture; } }
        public int VideoWidth { get { return _player != null ? (int)_player.width : 0; } }
        public int VideoHeight { get { return _player != null ? (int)_player.height : 0; } }
        public float VideoAspect { get { return VideoHeight > 0 ? (float)VideoWidth / VideoHeight : 16f / 9f; } }
        public int TextureVersion { get { return _textureVersion; } }
        public IReadOnlyList<MediaTrack> AudioTracks { get { return _none; } }
        public IReadOnlyList<MediaTrack> SubtitleTracks { get { return _none; } }
        public string CurrentSubtitle { get { return string.Empty; } }

        public event Action<CinemaState> StateChanged;
        public event Action Ended;
        public event Action<string> Error;

        public void Open(PlayRequest request)
        {
            Teardown();
            _prepared = false;
            _ended = false;
            _pendingStart = request.StartSeconds;
            SetState(_machine.Open());
            _status = "Cinema: opening (fallback player)";
            _host = new GameObject("CinemaVideoPlayer");
            UnityEngine.Object.DontDestroyOnLoad(_host);
            _player = _host.AddComponent<VideoPlayer>();
            _player.playOnAwake = false;
            _player.source = VideoSource.Url;
            _player.url = request.Url;
            _player.audioOutputMode = VideoAudioOutputMode.Direct;
            _player.skipOnDrop = true;
            _player.errorReceived += OnError;
            _player.prepareCompleted += OnPrepared;
            _player.loopPointReached += delegate { _ended = true; };
            _player.Prepare();
        }

        private void OnPrepared(VideoPlayer vp)
        {
            _prepared = true;
            int w = Math.Max(16, (int)vp.width), h = Math.Max(16, (int)vp.height);
            if (_texture != null) _texture.Release();
            // Raw (no sRGB decode on read): the screen shader converts the picture itself, same as for the ExoPlayer texture.
            _texture = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            _texture.Create();
            vp.targetTexture = _texture;
            vp.renderMode = VideoRenderMode.RenderTexture;
            _textureVersion++;
            if (_pendingStart > 0.5) vp.time = _pendingStart;
            vp.Play();
        }

        private void OnError(VideoPlayer vp, string message)
        {
            Fail(message);
        }

        public void Play() { if (_player != null && _prepared) { _player.Play(); } }
        public void Pause() { if (_player != null && _prepared) { _player.Pause(); } }
        public void Seek(double seconds) { if (_player != null && _prepared) _player.time = Math.Max(0, seconds); }
        public void Stop() { Teardown(); SetState(_machine.Stop()); _status = "Cinema: nothing playing"; }
        public void SelectAudioTrack(int index) { }
        public void SelectSubtitleTrack(int index) { }

        public void Tick()
        {
            if (_player == null || !_machine.Opened) return;
            bool endedNow;
            int exo = !_prepared ? PlaybackStateMachine.ExoBuffering
                : _ended ? PlaybackStateMachine.ExoEnded
                : PlaybackStateMachine.ExoReady;
            if (_machine.Update(exo, _prepared && _player.isPlaying, false, out endedNow))
            {
                _status = "Cinema: " + (_machine.State == CinemaState.Playing ? "playing (fallback player)" : _machine.State.ToString().ToLowerInvariant());
                SetState(_machine.State);
            }
            if (endedNow && Ended != null) Ended();
        }

        private void Fail(string message)
        {
            _status = "Cinema: " + message;
            bool ended;
            if (_machine.Opened) _machine.Update(PlaybackStateMachine.ExoIdle, false, true, out ended);
            SetState(_machine.State);
            if (Error != null) Error(message);
        }

        private void SetState(CinemaState state)
        {
            if (state == _lastNotified) return;
            _lastNotified = state;
            if (StateChanged != null) StateChanged(state);
        }

        private void Teardown()
        {
            if (_host != null) UnityEngine.Object.Destroy(_host);
            _host = null;
            _player = null;
            if (_texture != null) { _texture.Release(); UnityEngine.Object.Destroy(_texture); _texture = null; }
        }

        public void Dispose() { Teardown(); }
    }
}
