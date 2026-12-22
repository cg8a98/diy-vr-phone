using System;
using System.Collections.Generic;
using DiyVr.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.Movies
{
    /// <summary>
    /// Owns the player, the screen and dark room mode. Created by <see cref="CinemaBootstrap"/>; the static
    /// <see cref="Cinema"/> class is the way in for everything else. If the phone's own player cannot start, it switches
    /// to Unity's VideoPlayer and says so in Status.
    /// </summary>
    public sealed class CinemaController : MonoBehaviour
    {
        public static CinemaController Instance { get; private set; }

        public const double SeekStepSeconds = 10.0;
        public const float DistanceStep = 0.5f;
        public const float SizeStep = 0.5f;

        public ScreenSettings Settings { get; } = new ScreenSettings();
        public ICinemaPlayer Player { get; private set; }
        public CinemaScreen Screen { get; private set; }
        public string Title { get; private set; }
        /// <summary>Goes up by one on every accepted Play (also a picked local file). Lets a caller notice that another video replaced its own.</summary>
        public int PlayId { get; private set; }
        public bool UsingFallback { get; private set; }
        public bool StereoChosenByUser { get; private set; }
        public string Message { get; private set; }

        public event Action<CinemaState> StateChanged;
        public event Action Ended;
        public event Action<string> Error;

        private readonly DarkRoomApplier _dark = new DarkRoomApplier();
        private readonly CinemaChord _chord = new CinemaChord();
        private SubtitleTrack _external;
        private PlayRequest _lastRequest;
        private bool _hasRequest;
        private bool _picking;
        private bool _refinedFor;
        private Transform _head;
        private TextMesh _label;
        private string _labelShown = string.Empty;
        private float _labelUntil;
        private const float LabelSeconds = 6f;
        private const float ErrorLabelSeconds = 12f;

        private void Awake() { Initialize(); }

        /// <summary>Registers this controller as the one the Cinema class talks to. Awake calls it; EditMode tests call it by hand (Awake does not run there).</summary>
        public void Initialize()
        {
            Instance = this;
            Message = "Cinema: ready";
        }

        private void OnDestroy()
        {
            Teardown();
            if (Instance == this) Instance = null;
        }

        /// <summary>For tests and for a different player: replaces the backend before anything is opened.</summary>
        public void UseBackend(ICinemaPlayer backend)
        {
            DetachPlayer();
            Player = backend;
            AttachPlayer();
        }

        public bool DarkRoomActive { get { return _dark.Active; } }

        /// <summary>True while video is playing or loading: hand tracking and plane detection may slow down.</summary>
        public bool PlaybackActive { get { return Player != null && PlaybackStateMachine.IsActive(Player.State); } }

        public string Status
        {
            get
            {
                if (Player != null && Player.State != CinemaState.Idle) return Player.Status;
                return Message;
            }
        }

        // ---- commands -------------------------------------------------------------------------------------------

        public bool Play(string url, IDictionary<string, string> headers, string title, StereoMode? stereo, double startSeconds)
        {
            string reason = LanUrlPolicy.Check(url);
            if (reason != null)
            {
                Message = "Cinema: " + reason;
                if (Error != null) Error(Message);
                return false;
            }
            var request = new PlayRequest
            {
                Url = url.Trim(),
                Headers = HeaderCodec.Encode(headers),
                Title = title ?? string.Empty,
                StartSeconds = Math.Max(0, startSeconds)
            };
            PlayId++;
            Title = request.Title;
            _external = null;
            _refinedFor = false;
            if (stereo.HasValue)
            {
                Settings.Stereo = stereo.Value;
                StereoChosenByUser = true;
            }
            else
            {
                Settings.Stereo = StereoModeGuess.FromName(!string.IsNullOrEmpty(title) ? title : LastSegment(url));
                StereoChosenByUser = false;
            }
            _lastRequest = request;
            _hasRequest = true;
            if (Player == null) { Player = CreateBackend(); AttachPlayer(); }
            EnsureScreen();
            Cinema.RaiseStarting();
            if (Settings.DarkRoom) _dark.Enter();
            Screen.PlaceInFront(FindHead());
            Screen.SetVisible(true);
            Player.Open(request);
            return true;
        }

        public void Pause() { if (Player != null) Player.Pause(); }
        public void Resume() { if (Player != null) Player.Play(); }

        public void TogglePause()
        {
            if (Player == null) return;
            if (Player.State == CinemaState.Playing) Player.Pause();
            else if (Player.State == CinemaState.Paused) Player.Play();
        }

        public void Seek(double seconds) { if (Player != null) Player.Seek(seconds); }
        public void SeekBy(double delta) { if (Player != null) Player.Seek(Math.Max(0, Player.PositionSeconds + delta)); }

        public void Stop()
        {
            if (Player != null) Player.Stop();
            EndSession();
            Message = "Cinema: stopped";
        }

        public void SetStereo(StereoMode mode)
        {
            Settings.Stereo = mode;
            StereoChosenByUser = true;
        }

        public void SetExternalSubtitles(string srtOrVtt)
        {
            _external = string.IsNullOrEmpty(srtOrVtt) ? null : SubtitleParser.Parse(srtOrVtt);
        }

        /// <summary>Opens Android's file picker; the chosen video starts when you return.</summary>
        public bool PickLocalFile()
        {
            if (_picking) return true;
            string error;
            if (!LocalFilePicker.Start(out error))
            {
                Message = "Cinema: " + error;
                return false;
            }
            _picking = true;
            Message = "Cinema: choose a video on the phone screen";
            return true;
        }

        public void RecenterScreen()
        {
            if (Screen != null) Screen.PlaceInFront(FindHead());
        }

        public void Execute(ChordCommand cmd)
        {
            switch (cmd)
            {
                case ChordCommand.PickFile: PickLocalFile(); break;
                case ChordCommand.PlayPause: TogglePause(); break;
                case ChordCommand.Stop: Stop(); break;
                case ChordCommand.SeekBack: SeekBy(-SeekStepSeconds); break;
                case ChordCommand.SeekForward: SeekBy(SeekStepSeconds); break;
                case ChordCommand.Closer: Settings.Distance -= DistanceStep; break;
                case ChordCommand.Farther: Settings.Distance += DistanceStep; break;
                case ChordCommand.Bigger: Settings.Width += SizeStep; break;
                case ChordCommand.Smaller: Settings.Width -= SizeStep; break;
                case ChordCommand.CycleStereo: SetStereo(StereoLayout.Next(Settings.Stereo)); break;
                case ChordCommand.SwapEyes: Settings.SwapEyes = !Settings.SwapEyes; break;
            }
        }

        /// <summary>True when the chord is ours to act on: we hold the controller and nobody else does.</summary>
        public bool AcceptsChord { get { return ControllerModal.IsOwnedBy(this) && !ControllerModal.IsOwnedByOther(this); } }

        /// <summary>Takes or gives back the controller as the two shoulder buttons are held. Public for tests.</summary>
        public void UpdateModal(bool held, bool commandHeld = false)
        {
            // While the chord is held, other features ignore the buttons so A, B, X, Y and the D-pad only mean cinema.
            if (held && !ControllerModal.IsOpen) ControllerModal.Take(this);
            // Letting go of L1/R1 first must not turn a still-held X or Y into camera view or the lens tool.
            else if (!held && !commandHeld) ControllerModal.Release(this);
        }

        // ---- per frame ------------------------------------------------------------------------------------------

        private void Update()
        {
            Tick(ChordCommand.None, true);
        }

        /// <summary>One frame of work. Update calls this; tests call it directly.</summary>
        public void Tick(ChordCommand injected, bool readPad)
        {
            if (readPad)
            {
                ChordCommand cmd = _chord.Update(CinemaChord.Read(Gamepad.current));
                UpdateModal(_chord.ModifierHeld, _chord.CommandHeld);
                // Another feature (scan align, the VR keyboard) that owns the controller keeps it.
                if (cmd != ChordCommand.None && AcceptsChord) Execute(cmd);
            }
            if (injected != ChordCommand.None) Execute(injected);
            if (_picking) PollPicker();
            if (Player == null) return;
            Player.Tick();
            CheckFallback();
            if (Settings.DarkRoom && DarkRoomState.WantsDark(Player.State)) _dark.Refresh();
            ApplyToScreen();
            UpdateLabel();
        }

        // A short head-locked status line (like the scan loader's) so the owner can see "opening", errors and "fallback player".
        private void UpdateLabel()
        {
            string status = Status;
            if (status != _labelShown)
            {
                _labelShown = status;
                bool error = Player != null && Player.State == CinemaState.Error;
                _labelUntil = Time.unscaledTime + (error ? ErrorLabelSeconds : LabelSeconds);
            }
            bool show = !string.IsNullOrEmpty(_labelShown) && Time.unscaledTime < _labelUntil && _labelShown != "Cinema: ready";
            if (!show) { if (_label != null) _label.gameObject.SetActive(false); return; }
            if (_label == null)
            {
                Transform head = FindHead();
                if (head == null) return;
                _label = BuildLabel(head);
            }
            _label.gameObject.SetActive(true);
            _label.text = _labelShown;
        }

        /// <summary>Builds the status line as a child of <paramref name="head"/> (public so a test can run it).</summary>
        public static TextMesh BuildLabel(Transform head)
        {
            var go = new GameObject("CinemaStatusLabel");
            go.transform.SetParent(head, false);
            go.transform.localPosition = new Vector3(0f, -0.3f, 1.2f);
            var text = go.AddComponent<TextMesh>();
            var renderer = go.GetComponent<MeshRenderer>(); // TextMesh adds its own renderer
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            text.fontSize = 64;
            text.characterSize = 0.004f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = Color.white;
            renderer.sharedMaterial = font.material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return text;
        }

        private void ApplyToScreen()
        {
            if (Screen == null) return;
            if (!StereoChosenByUser && !_refinedFor && Player.VideoWidth > 0)
            {
                Settings.Stereo = StereoModeGuess.Refine(Settings.Stereo, Player.VideoWidth, Player.VideoHeight);
                _refinedFor = true;
            }
            Screen.Apply(Settings, Player.VideoAspect, Player.VideoWidth, Player.VideoHeight, Player.VideoTexture);
            string line = _external != null ? _external.TextAt(Player.PositionSeconds) : Player.CurrentSubtitle;
            Screen.SetSubtitle(Player.State == CinemaState.Playing || Player.State == CinemaState.Paused ? line : string.Empty);
        }

        private void PollPicker()
        {
            int state = LocalFilePicker.State();
            if (state == LocalFilePicker.Picking) return;
            _picking = false;
            if (state == LocalFilePicker.Done)
            {
                string uri = LocalFilePicker.PickedUri();
                string name = LocalFilePicker.PickedName();
                LocalFilePicker.Reset();
                Play(uri, null, name, null, 0);
            }
            else if (state == LocalFilePicker.Failed)
            {
                Message = "Cinema: " + LocalFilePicker.Error();
                LocalFilePicker.Reset();
            }
            else
            {
                Message = "Cinema: no video chosen";
                LocalFilePicker.Reset();
            }
        }

        private void CheckFallback()
        {
            var exo = Player as ExoPlayerBackend;
            if (exo == null || !exo.GlSetupFailed || !_hasRequest) return;
            string why = exo.GlProblem;
            DetachPlayer();
            exo.Dispose();
            UsingFallback = true;
            Player = new UnityVideoBackend();
            AttachPlayer();
            Message = "Cinema: using the fallback player (" + why + ")";
            Player.Open(_lastRequest);
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused && Player != null && Player.State == CinemaState.Playing) Player.Pause();
        }

        // ---- plumbing -------------------------------------------------------------------------------------------

        private ICinemaPlayer CreateBackend()
        {
            if (ExoPlayerBackend.Supported && !UsingFallback) return new ExoPlayerBackend();
            return new UnityVideoBackend();
        }

        private void AttachPlayer()
        {
            if (Player == null) return;
            Player.StateChanged += OnState;
            Player.Ended += OnEnded;
            Player.Error += OnError;
        }

        private void DetachPlayer()
        {
            if (Player == null) return;
            Player.StateChanged -= OnState;
            Player.Ended -= OnEnded;
            Player.Error -= OnError;
        }

        private void OnState(CinemaState state)
        {
            // Shown again here too, not only in Play: switching to the fallback player and seeking after the end both come
            // back from a state that hid the screen.
            if (DarkRoomState.WantsDark(state)) BeginSession(); else EndSession();
            if (StateChanged != null) StateChanged(state);
        }

        private void OnEnded() { if (Ended != null) Ended(); }
        private void OnError(string message) { Message = message; if (Error != null) Error(message); }

        private void BeginSession()
        {
            if (Settings.DarkRoom) _dark.Enter();
            if (Screen != null) Screen.SetVisible(true);
        }

        private void EndSession()
        {
            _dark.Exit();
            if (Screen != null) Screen.SetVisible(false);
        }

        private void EnsureScreen()
        {
            if (Screen != null) return;
            Screen = CinemaScreen.Create(null);
            if (Screen != null) Screen.transform.SetParent(transform, false);
        }

        private Transform FindHead()
        {
            if (_head == null)
            {
                var rig = FindFirstObjectByType<DiyVr.Stereo.StereoRig>();
                if (rig != null) _head = rig.transform;
                else if (Camera.main != null) _head = Camera.main.transform;
            }
            return _head;
        }

        private static string LastSegment(string url)
        {
            Uri uri;
            if (Uri.TryCreate(url, UriKind.Absolute, out uri)) return Uri.UnescapeDataString(uri.AbsolutePath);
            return url;
        }

        /// <summary>Frees the player and the screen and restores the room (used on destroy and in tests).</summary>
        public void Teardown()
        {
            DetachPlayer();
            _dark.Exit();
            if (Player != null) { Player.Dispose(); Player = null; }
            ControllerModal.Release(this);
            if (_label != null)
            {
                if (Application.isPlaying) Destroy(_label.gameObject); else DestroyImmediate(_label.gameObject);
                _label = null;
            }
            if (Screen != null)
            {
                if (Application.isPlaying) Destroy(Screen.gameObject); else DestroyImmediate(Screen.gameObject);
                Screen = null;
            }
        }
    }
}
