using System.Collections.Generic;
using DiyVr.Movies;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class PlayerLogicTests
    {
        private static bool Feed(PlaybackStateMachine m, int exo, bool play, bool err = false)
        {
            bool ended;
            return m.Update(exo, play, err, out ended);
        }

        [Test]
        public void Starts_idle_and_ignores_readings_until_opened()
        {
            var m = new PlaybackStateMachine();
            Assert.AreEqual(CinemaState.Idle, m.State);
            Assert.IsFalse(Feed(m, PlaybackStateMachine.ExoReady, true));
            Assert.AreEqual(CinemaState.Idle, m.State);
        }

        [Test]
        public void Open_buffer_ready_play_pause()
        {
            var m = new PlaybackStateMachine();
            Assert.AreEqual(CinemaState.Buffering, m.Open());
            Assert.IsFalse(Feed(m, PlaybackStateMachine.ExoIdle, true), "idle right after open stays buffering");
            Assert.IsTrue(Feed(m, PlaybackStateMachine.ExoReady, true));
            Assert.AreEqual(CinemaState.Playing, m.State);
            Assert.IsTrue(Feed(m, PlaybackStateMachine.ExoReady, false));
            Assert.AreEqual(CinemaState.Paused, m.State);
            Assert.IsTrue(Feed(m, PlaybackStateMachine.ExoBuffering, false));
            Assert.AreEqual(CinemaState.Buffering, m.State);
        }

        [Test]
        public void Ended_is_signalled_exactly_once()
        {
            var m = new PlaybackStateMachine();
            m.Open();
            Feed(m, PlaybackStateMachine.ExoReady, true);
            bool ended;
            Assert.IsTrue(m.Update(PlaybackStateMachine.ExoEnded, true, false, out ended));
            Assert.IsTrue(ended);
            Assert.AreEqual(CinemaState.Ended, m.State);
            Assert.IsFalse(m.Update(PlaybackStateMachine.ExoEnded, true, false, out ended));
            Assert.IsFalse(ended);
            // Seeking back and finishing again signals again.
            m.Update(PlaybackStateMachine.ExoReady, true, false, out ended);
            m.Update(PlaybackStateMachine.ExoEnded, true, false, out ended);
            Assert.IsTrue(ended);
        }

        [Test]
        public void Error_is_sticky_until_open_or_stop()
        {
            var m = new PlaybackStateMachine();
            m.Open();
            Assert.IsTrue(Feed(m, PlaybackStateMachine.ExoBuffering, false, true));
            Assert.AreEqual(CinemaState.Error, m.State);
            Assert.IsFalse(Feed(m, PlaybackStateMachine.ExoReady, true));
            Assert.AreEqual(CinemaState.Error, m.State);
            m.Open();
            Assert.AreEqual(CinemaState.Buffering, m.State);
            m.Stop();
            Assert.AreEqual(CinemaState.Idle, m.State);
            Assert.IsFalse(m.Opened);
        }

        [Test]
        public void Active_means_playing_or_loading()
        {
            Assert.IsTrue(PlaybackStateMachine.IsActive(CinemaState.Playing));
            Assert.IsTrue(PlaybackStateMachine.IsActive(CinemaState.Buffering));
            Assert.IsFalse(PlaybackStateMachine.IsActive(CinemaState.Paused));
            Assert.IsFalse(PlaybackStateMachine.IsActive(CinemaState.Idle));
            Assert.IsFalse(PlaybackStateMachine.IsActive(CinemaState.Error));
        }

        [TestCase("http://192.168.1.20:8096/Videos/1/stream", true)]
        [TestCase("http://10.0.0.5/v.mp4", true)]
        [TestCase("http://172.16.0.1/v.mp4", true)]
        [TestCase("http://172.31.255.1/v.mp4", true)]
        [TestCase("http://172.32.0.1/v.mp4", false)]
        [TestCase("http://169.254.3.4/v.mp4", true)]
        [TestCase("http://100.64.1.1/v.mp4", true)]
        [TestCase("http://100.128.1.1/v.mp4", false)]
        [TestCase("http://127.0.0.1:8096/", true)]
        [TestCase("http://[::1]:8096/", true)]
        [TestCase("http://[fd12:3456::1]/", true)]
        [TestCase("http://[2001:db8::1]/", false)]
        [TestCase("http://8.8.8.8/v.mp4", false)]
        [TestCase("http://203.0.113.9/v.mp4", false)]
        [TestCase("http://jellyfin/v.mp4", true)]
        [TestCase("http://nas.local:8096/v.mp4", true)]
        [TestCase("https://example.com/v.mp4", true)]
        [TestCase("https://8.8.8.8/v.mp4", true)]
        [TestCase("content://media/external/video/1", true)]
        [TestCase("file:///sdcard/Movies/a.mp4", true)]
        [TestCase("ftp://192.168.1.2/a.mp4", false)]
        [TestCase("not a url", false)]
        [TestCase("", false)]
        public void Plain_http_only_on_private_addresses(string url, bool allowed)
        {
            Assert.AreEqual(allowed, LanUrlPolicy.Check(url) == null, url);
        }

        [Test]
        public void Headers_are_encoded_and_cannot_inject_lines()
        {
            var h = new Dictionary<string, string>
            {
                { "Authorization", "MediaBrowser Token=\"abc\"" },
                { "X-Good", " value " },
                { "Bad\nName", "x" },
                { "Evil", "a\r\nInjected: yes" },
                { "Has:Colon", "x" }
            };
            Assert.AreEqual("Authorization: MediaBrowser Token=\"abc\"\nX-Good: value\n", HeaderCodec.Encode(h));
            Assert.AreEqual(string.Empty, HeaderCodec.Encode(null));
        }

        [Test]
        public void Track_list_from_the_player_is_parsed()
        {
            var p = new ExoPlayerBackend();
            p.ParseTracks("A\t0\t1\ten\tEnglish\teac3 6ch\nA\t1\t0\tfr\t\tac3 2ch\nT\t0\t0\ten\tEnglish SDH\t\nbroken line\n");
            Assert.AreEqual(2, p.AudioTracks.Count);
            Assert.AreEqual(1, p.SubtitleTracks.Count);
            Assert.IsTrue(p.AudioTracks[0].Selected);
            Assert.AreEqual("English (eac3 6ch)", p.AudioTracks[0].DisplayName);
            Assert.AreEqual("fr (ac3 2ch)", p.AudioTracks[1].DisplayName);
            Assert.AreEqual(TrackKind.Subtitle, p.SubtitleTracks[0].Kind);
            p.ParseTracks(string.Empty);
            Assert.AreEqual(0, p.AudioTracks.Count);
            p.Dispose();
        }

        [Test]
        public void Phone_player_reports_it_needs_the_phone_when_run_in_the_editor()
        {
            var p = new ExoPlayerBackend();
            CinemaState last = CinemaState.Idle;
            string error = null;
            p.StateChanged += s => last = s;
            p.Error += e => error = e;
            p.Open(new PlayRequest { Url = "https://example.com/a.mp4" });
            Assert.AreEqual(CinemaState.Error, p.State);
            Assert.AreEqual(CinemaState.Error, last);
            StringAssert.Contains("phone", error);
            p.Dispose();
        }
    }
}
