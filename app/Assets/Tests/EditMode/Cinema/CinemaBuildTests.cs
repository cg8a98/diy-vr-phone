using System;
using System.Collections.Generic;
using DiyVr.Core;
using DiyVr.Movies;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests
{
    /// <summary>Stands in for the phone's player so the real controller, screen and dark room code can run in EditMode.</summary>
    internal sealed class FakePlayer : ICinemaPlayer
    {
        public string BackendName { get { return "fake"; } }
        public CinemaState State { get; set; }
        public string Status { get { return "fake " + State; } }
        public double PositionSeconds { get; set; }
        public double DurationSeconds { get { return 100; } }
        public double BufferedSeconds { get { return 100; } }
        public Texture VideoTexture { get; set; }
        public int VideoWidth { get; set; }
        public int VideoHeight { get; set; }
        public float VideoAspect { get { return VideoHeight > 0 ? (float)VideoWidth / VideoHeight : 16f / 9f; } }
        public int TextureVersion { get { return 0; } }
        public IReadOnlyList<MediaTrack> AudioTracks { get { return new List<MediaTrack>(); } }
        public IReadOnlyList<MediaTrack> SubtitleTracks { get { return new List<MediaTrack>(); } }
        public string CurrentSubtitle { get; set; }
        public PlayRequest Opened;
        public int Plays, Pauses, Stops;
        public double LastSeek = -1;
        public bool Disposed;

        public event Action<CinemaState> StateChanged;
        public event Action Ended;
        public event Action<string> Error;

        public void SetState(CinemaState s) { State = s; if (StateChanged != null) StateChanged(s); }
        public void RaiseEnded() { SetState(CinemaState.Ended); if (Ended != null) Ended(); }
        public void RaiseError(string m) { SetState(CinemaState.Error); if (Error != null) Error(m); }

        public void Open(PlayRequest r) { Opened = r; SetState(CinemaState.Buffering); }
        public void Play() { Plays++; if (State == CinemaState.Paused) SetState(CinemaState.Playing); }
        public void Pause() { Pauses++; if (State == CinemaState.Playing) SetState(CinemaState.Paused); }
        public void Seek(double s) { LastSeek = s; PositionSeconds = s; }
        public void Stop() { Stops++; SetState(CinemaState.Idle); }
        public void SelectAudioTrack(int i) { }
        public void SelectSubtitleTrack(int i) { }
        public void Tick() { }
        public void Dispose() { Disposed = true; }
    }

    public class CinemaBuildTests
    {
        private GameObject _go;
        private CinemaController _c;
        private FakePlayer _p;
        private Texture2D _tex;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("CinemaTest");
            _c = _go.AddComponent<CinemaController>();
            _c.Initialize();
            _p = new FakePlayer { VideoWidth = 1920, VideoHeight = 1080 };
            _tex = new Texture2D(8, 8);
            _p.VideoTexture = _tex;
            _c.UseBackend(_p);
        }

        [TearDown]
        public void TearDown()
        {
            _c.Teardown();
            UnityEngine.Object.DestroyImmediate(_go);
            UnityEngine.Object.DestroyImmediate(_tex);
        }

        private void Frame() { _c.Tick(ChordCommand.None, false); }

        [Test]
        public void Chord_is_ignored_while_the_keyboard_or_another_feature_has_the_controller()
        {
            var other = new object();
            _c.UpdateModal(true);
            Assert.IsTrue(_c.AcceptsChord);
            ControllerModal.Take(other); // opened while the shoulders were already held
            Assert.IsFalse(_c.AcceptsChord);
            _c.UpdateModal(false);
            Assert.IsTrue(ControllerModal.IsOwnedBy(other), "letting go of the chord takes nothing from others");
            _c.UpdateModal(true);
            Assert.IsFalse(_c.AcceptsChord);
            ControllerModal.Release(other);
            _c.UpdateModal(false);
            Assert.IsFalse(ControllerModal.IsOpen);
        }

        [Test]
        public void Play_builds_the_screen_and_opens_the_player()
        {
            LogAssert.NoUnexpectedReceived();
            var headers = new Dictionary<string, string> { { "Authorization", "token" } };
            Assert.IsTrue(Cinema.Play("http://192.168.1.5:8096/v.m3u8", headers, "Some Movie", null, 12.5));
            Assert.AreEqual("http://192.168.1.5:8096/v.m3u8", _p.Opened.Url);
            Assert.AreEqual("Authorization: token\n", _p.Opened.Headers);
            Assert.AreEqual(12.5, _p.Opened.StartSeconds, 1e-9);
            Assert.AreEqual("Some Movie", Cinema.Title);
            Assert.IsNotNull(_c.Screen, "the screen shader DiyVr/CinemaScreen must be found");
            Assert.IsTrue(_c.Screen.gameObject.activeSelf);
            Frame();
            Assert.AreEqual((ScreenGeometry.Columns + 1) * 2, _c.Screen.ScreenMesh.vertexCount);
            Assert.AreEqual(4f, _c.Screen.BuiltWidth, 1e-4f);
            Assert.AreEqual(2.25f, _c.Screen.BuiltHeight, 1e-3f);
            Assert.AreSame(_tex, _c.Screen.ScreenMaterial.GetTexture("_MainTex"));
        }

        [Test]
        public void Stereo_mode_is_guessed_from_the_title_then_refined_from_the_frame_then_given_to_the_shader()
        {
            _p.VideoWidth = 3840; _p.VideoHeight = 1080;
            Cinema.Play("file:///a/b.mkv", null, "Film.HSBS.mkv");
            Frame();
            Assert.AreEqual(StereoMode.SideBySide, Cinema.StereoMode, "a 3840x1080 frame holds two full pictures");
            Vector4 l = _c.Screen.ScreenMaterial.GetVector("_UvLeft");
            Vector4 r = _c.Screen.ScreenMaterial.GetVector("_UvRight");
            Assert.Less(l.x + l.z, 0.5f + 1e-4f);
            Assert.GreaterOrEqual(r.x, 0.5f);
            Assert.AreEqual(16f / 9f, _c.Screen.BuiltWidth / _c.Screen.BuiltHeight, 1e-3f, "each eye's picture is 16:9");
            Cinema.SwapEyes = true;
            Frame();
            Vector4 l2 = _c.Screen.ScreenMaterial.GetVector("_UvLeft");
            Assert.GreaterOrEqual(l2.x, 0.5f, "swap sends the right half to the left eye");
        }

        [Test]
        public void A_stereo_mode_given_by_the_caller_wins()
        {
            Cinema.Play("file:///a/b.mkv", null, "Film.HSBS.mkv", StereoMode.TopBottom);
            Frame();
            Assert.AreEqual(StereoMode.TopBottom, Cinema.StereoMode);
        }

        [Test]
        public void Refused_address_does_not_open_anything()
        {
            string error = null;
            Action<string> h = e => error = e;
            _c.Error += h;
            Assert.IsFalse(Cinema.Play("http://8.8.8.8/v.mp4"));
            _c.Error -= h;
            Assert.IsNull(_p.Opened.Url);
            StringAssert.Contains("home network", error);
            StringAssert.Contains("home network", Cinema.Status);
        }

        [Test]
        public void Dark_room_state_follows_the_session_and_restores_after()
        {
            Cinema.Play("file:///a.mp4");
            Assert.IsTrue(Cinema.SessionActive);
            _p.SetState(CinemaState.Playing);
            Frame();
            Assert.IsTrue(Cinema.PlaybackActive);
            Assert.IsTrue(_c.Screen.gameObject.activeSelf);
            _p.SetState(CinemaState.Paused);
            Assert.IsTrue(Cinema.SessionActive, "pausing keeps the room dark");
            Assert.IsFalse(Cinema.PlaybackActive);
            _p.RaiseEnded();
            Assert.IsFalse(Cinema.SessionActive);
            Assert.IsFalse(_c.Screen.gameObject.activeSelf, "screen hides at the end");
        }

        [Test]
        public void Status_line_shows_for_a_while_and_builds_without_log_errors()
        {
            LogAssert.NoUnexpectedReceived();
            var head = new GameObject("head").transform;
            try
            {
                TextMesh label = CinemaController.BuildLabel(head);
                Assert.IsNotNull(label);
                Assert.IsNotNull(label.GetComponent<MeshRenderer>().sharedMaterial);
                Assert.AreEqual(head, label.transform.parent);
            }
            finally { UnityEngine.Object.DestroyImmediate(head.gameObject); }
        }

        [Test]
        public void Dark_room_can_be_turned_off()
        {
            Cinema.DarkRoom = false;
            Cinema.Play("file:///a.mp4");
            Assert.IsFalse(Cinema.SessionActive);
        }

        [Test]
        public void Stop_and_errors_end_the_session()
        {
            Cinema.Play("file:///a.mp4");
            Cinema.Stop();
            Assert.AreEqual(1, _p.Stops);
            Assert.IsFalse(Cinema.SessionActive);
            Cinema.Play("file:///a.mp4");
            _p.RaiseError("boom");
            Assert.IsFalse(Cinema.SessionActive);
            StringAssert.Contains("boom", _c.Message);
        }

        [Test]
        public void Screen_comes_back_when_a_player_resumes_after_an_error_or_the_end()
        {
            Cinema.Play("file:///a.mp4");
            _p.RaiseError("video setup failed"); // what happens just before the switch to the fallback player
            Assert.IsFalse(_c.Screen.gameObject.activeSelf);
            _p.SetState(CinemaState.Buffering);
            Assert.IsTrue(_c.Screen.gameObject.activeSelf);
            Assert.IsTrue(Cinema.SessionActive);
            _p.RaiseEnded();
            _p.SetState(CinemaState.Playing); // seek back after the end
            Assert.IsTrue(_c.Screen.gameObject.activeSelf);
        }

        [Test]
        public void Commands_reach_the_player()
        {
            Cinema.Play("file:///a.mp4");
            _p.SetState(CinemaState.Playing);
            Cinema.Pause();
            Assert.AreEqual(CinemaState.Paused, Cinema.State);
            Cinema.Resume();
            Assert.AreEqual(CinemaState.Playing, Cinema.State);
            Cinema.TogglePause();
            Assert.AreEqual(CinemaState.Paused, Cinema.State);
            Cinema.Seek(33);
            Assert.AreEqual(33, _p.LastSeek, 1e-9);
            _c.Execute(ChordCommand.SeekForward);
            Assert.AreEqual(43, _p.LastSeek, 1e-9);
            _c.Execute(ChordCommand.SeekBack);
            Assert.AreEqual(33, _p.LastSeek, 1e-9);
        }

        [Test]
        public void Screen_controls_change_the_settings_within_limits()
        {
            Cinema.ScreenDistance = 5f;
            _c.Execute(ChordCommand.Closer);
            Assert.AreEqual(4.5f, Cinema.ScreenDistance, 1e-5f);
            _c.Execute(ChordCommand.Bigger);
            Assert.AreEqual(ScreenSettings.DefaultWidth + 0.5f, Cinema.ScreenWidth, 1e-5f);
            for (int i = 0; i < 100; i++) _c.Execute(ChordCommand.Smaller);
            Assert.AreEqual(ScreenSettings.MinWidth, Cinema.ScreenWidth);
            _c.Execute(ChordCommand.CycleStereo);
            Assert.AreEqual(StereoMode.SideBySide, Cinema.StereoMode);
            _c.Execute(ChordCommand.SwapEyes);
            Assert.IsTrue(Cinema.SwapEyes);
        }

        [Test]
        public void Subtitle_text_shows_while_playing_and_clears_after()
        {
            Cinema.Play("file:///a.mp4");
            _p.SetState(CinemaState.Playing);
            _p.CurrentSubtitle = "Hello there";
            Frame();
            Assert.AreEqual("Hello there", _c.Screen.SubtitleText.text);
            Assert.IsTrue(_c.Screen.SubtitleText.transform.parent.gameObject.activeSelf);
            _p.CurrentSubtitle = "";
            Frame();
            Assert.IsFalse(_c.Screen.SubtitleText.transform.parent.gameObject.activeSelf);
            // A sidecar file overrides the video's own, timed by the playing position.
            Cinema.SetExternalSubtitles("1\n00:00:05,000 --> 00:00:07,000\nFrom a file\n");
            _p.PositionSeconds = 6;
            Frame();
            Assert.AreEqual("From a file", _c.Screen.SubtitleText.text);
        }

        [Test]
        public void Chord_holds_the_other_buttons_while_both_shoulders_are_down()
        {
            var chord = new CinemaChord();
            Assert.AreEqual(ChordCommand.None, chord.Update(new PadSnapshot { A = true }), "A alone is not ours");
            Assert.IsFalse(chord.ModifierHeld);
            Assert.AreEqual(ChordCommand.None, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true }));
            Assert.IsTrue(chord.ModifierHeld);
            Assert.AreEqual(ChordCommand.PlayPause, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, A = true }));
            Assert.AreEqual(ChordCommand.None, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, A = true }), "held, not pressed again");
            chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true });
            Assert.AreEqual(ChordCommand.Bigger, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, LeftTrigger = true, DpadUp = true }));
            chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true });
            Assert.AreEqual(ChordCommand.Farther, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, DpadUp = true }));
            chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true });
            Assert.AreEqual(ChordCommand.PickFile, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, Y = true }));
            chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true });
            Assert.AreEqual(ChordCommand.SwapEyes, chord.Update(new PadSnapshot { LeftShoulder = true, RightShoulder = true, RightTrigger = true }));
        }

        [Test]
        public void Dark_room_state_logic()
        {
            var d = new DarkRoomState();
            Assert.IsTrue(d.GridVisible(false), "normal rule when not dark");
            Assert.IsFalse(d.GridVisible(true));
            d.Enter(true);
            Assert.IsTrue(d.Active);
            Assert.IsFalse(d.GridVisible(false), "no grid while dark");
            d.Enter(false); // second call must not overwrite what to restore
            Assert.IsTrue(d.PassthroughWasOn);
            Assert.IsTrue(d.Exit(), "camera view comes back");
            Assert.IsFalse(d.Active);
            Assert.IsFalse(d.Exit());
            d.Enter(false);
            Assert.IsFalse(d.Exit(), "camera view was off, stays off");
            Assert.IsTrue(DarkRoomState.WantsDark(CinemaState.Paused));
            Assert.IsFalse(DarkRoomState.WantsDark(CinemaState.Ended));
        }
    }
}
