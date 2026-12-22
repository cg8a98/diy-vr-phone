using System.Collections.Generic;
using System.IO;
using System.Net;
using DiyVr.Jellyfin;
using DiyVr.Movies;
using NUnit.Framework;

namespace DiyVr.Tests.Jellyfin
{
    /// <summary>Everything about talking to the server that needs no network: addresses, headers, parsing, rules. All sample data is invented.</summary>
    public class JellyfinClientTests
    {
        private static JellyfinApi Api()
        {
            return new JellyfinApi("http://192.168.1.20:8096/", new ClientIdentity { Client = "DIY VR", Device = "Test \"phone\"", DeviceId = "dev1", Version = "1.2" })
            { UserId = "u1", Token = "tok-secret" };
        }

        // ---- headers and URLs ---------------------------------------------------------------------------------

        [Test]
        public void AuthHeader_HasAllFields_AndStripsQuotes()
        {
            string h = Api().AuthHeader();
            Assert.AreEqual("MediaBrowser Client=\"DIY VR\", Device=\"Test phone\", DeviceId=\"dev1\", Version=\"1.2\", Token=\"tok-secret\"", h);
        }

        [Test]
        public void AuthHeader_WithoutToken_LeavesTokenOut()
        {
            var a = Api(); a.Token = null;
            StringAssert.DoesNotContain("Token", a.AuthHeader());
        }

        [Test]
        public void PlayerHeaders_UseTheAuthorizationHeader_NotTheAddress()
        {
            var a = Api();
            Assert.AreEqual(a.AuthHeader(), a.PlayerHeaders()["Authorization"]);
            string url = a.DirectUrl("item1", "src1", "ps1");
            StringAssert.DoesNotContain("tok-secret", url);
            StringAssert.DoesNotContain("api_key", url);
        }

        [Test]
        public void Requests_AreBuiltFromTheBaseAddress()
        {
            var a = Api();
            Assert.AreEqual("http://192.168.1.20:8096/System/Info/Public", a.PublicInfo().Url);
            Assert.IsFalse(a.PublicInfo().Auth);
            Assert.AreEqual("POST", a.QuickConnectInitiate().Method);
            Assert.AreEqual("http://192.168.1.20:8096/QuickConnect/Connect?secret=a%20b", a.QuickConnectCheck("a b").Url);
            StringAssert.Contains("\"Secret\":\"abc\"", a.AuthenticateWithQuickConnect("abc").Body);
            StringAssert.Contains("/UserViews?userId=u1", a.Views().Url);
            StringAssert.Contains("/Users/u1/Views", a.Views(true).Url);
            Assert.AreEqual("POST", a.Logout().Method);
        }

        [Test]
        public void Children_AskForOnePageOfFifty()
        {
            var spec = Api().Children("p 1", 100);
            StringAssert.Contains("parentId=p%201", spec.Url);
            StringAssert.Contains("startIndex=100", spec.Url);
            StringAssert.Contains("limit=50", spec.Url);
        }

        [Test]
        public void ContinueAndNextUp_UseTheirQueries()
        {
            StringAssert.Contains("filters=IsResumable", Api().ContinueWatching(0).Url);
            StringAssert.Contains("/Shows/NextUp?userId=u1", Api().NextUp(0).Url);
        }

        [Test]
        public void Reports_CarryTicksAndPauseFlag()
        {
            var a = Api();
            var p = a.ReportProgress("i", "m", "ps", PlayMethod.DirectPlay, 12.5, true, 1, -1);
            Assert.AreEqual("http://192.168.1.20:8096/Sessions/Playing/Progress", p.Url);
            StringAssert.Contains("\"PositionTicks\":125000000", p.Body);
            StringAssert.Contains("\"IsPaused\":true", p.Body);
            StringAssert.Contains("\"PlayMethod\":\"DirectPlay\"", p.Body);
            StringAssert.EndsWith("/Sessions/Playing", a.ReportStart("i", "m", "ps", PlayMethod.Transcode, 0, -1, -1).Url);
            StringAssert.EndsWith("/Sessions/Playing/Stopped", a.ReportStopped("i", "m", "ps", PlayMethod.Transcode, 3).Url);
        }

        [Test]
        public void Redact_RemovesKeysAndTheToken()
        {
            var a = Api();
            string t = a.Redact("http://x/master.m3u8?foo=1&api_key=abcd1234&bar=2 and tok-secret and Token=\"zzz\"");
            StringAssert.DoesNotContain("abcd1234", t);
            StringAssert.DoesNotContain("tok-secret", t);
            StringAssert.DoesNotContain("zzz", t);
            StringAssert.Contains("foo=1", t);
            StringAssert.Contains("bar=2", t);
        }

        // ---- parsing ------------------------------------------------------------------------------------------

        private const string ItemsJson = "{\"Items\":[{\"Id\":\"a1\",\"Name\":\"Film A\",\"Type\":\"Movie\",\"ProductionYear\":2019,\"RunTimeTicks\":63000000000," +
            "\"Video3DFormat\":\"HalfSideBySide\",\"ImageTags\":{\"Primary\":\"t1\"},\"UserData\":{\"PlaybackPositionTicks\":6000000000}}," +
            "{\"Id\":\"a2\",\"Name\":\"Bare\"},{\"Name\":\"no id\"}],\"TotalRecordCount\":120,\"StartIndex\":0}";

        [Test]
        public void ParseItems_ReadsFields_AndSurvivesMissingOnes()
        {
            var r = JellyfinJson.ParseItems(ItemsJson);
            Assert.IsNotNull(r);
            Assert.AreEqual(2, r.Items.Count, "the item without an id is dropped");
            Assert.AreEqual(120, r.TotalRecordCount);
            var a = r.Items[0];
            Assert.AreEqual("Film A", a.Name);
            Assert.AreEqual(2019, a.ProductionYear);
            Assert.AreEqual(6300.0, a.RuntimeSeconds, 0.001);
            Assert.AreEqual(600.0, a.ResumeSeconds, 0.001);
            Assert.IsTrue(a.HasPoster);
            Assert.IsTrue(a.IsPlayable);
            var bare = r.Items[1];
            Assert.AreEqual(0, bare.ProductionYear);
            Assert.AreEqual(0.0, bare.ResumeSeconds);
            Assert.IsFalse(bare.HasPoster);
            Assert.IsTrue(string.IsNullOrEmpty(bare.Overview));
            Assert.IsNotNull(bare.MediaSources);
        }

        [Test]
        public void Parse_BadText_ReturnsNull()
        {
            Assert.IsNull(JellyfinJson.ParseItems(null));
            Assert.IsNull(JellyfinJson.ParseItems(""));
            Assert.IsNull(JellyfinJson.ParseItems("<html>nope</html>"));
            Assert.IsNull(JellyfinJson.ParseItems("{broken"));
            Assert.IsNull(JellyfinJson.ParseAuth("{\"User\":{\"Id\":\"x\"}}"), "no token, no sign-in");
            Assert.IsNull(JellyfinJson.ParseBool("maybe"));
            Assert.AreEqual(true, JellyfinJson.ParseBool(" true\n"));
        }

        [Test]
        public void ParseAuth_AndQuickConnect_AndDiscovery()
        {
            var auth = JellyfinJson.ParseAuth("{\"User\":{\"Id\":\"u9\",\"Name\":\"Sam\"},\"AccessToken\":\"tk\",\"ServerId\":\"s\"}");
            Assert.AreEqual("tk", auth.AccessToken);
            Assert.AreEqual("u9", auth.User.Id);
            var qc = JellyfinJson.ParseQuickConnect("{\"Secret\":\"sec\",\"Code\":\"123456\",\"Authenticated\":false}");
            Assert.AreEqual("123456", qc.Code);
            Assert.IsFalse(qc.Authenticated);
            var d = JellyfinJson.ParseDiscovery("{\"Address\":\"http://192.168.1.20:8096\",\"Id\":\"abc\",\"Name\":\"Den server\"}");
            Assert.AreEqual("http://192.168.1.20:8096", ServerAddress.FromDiscovery(d));
        }

        [Test]
        public void Discovery_RefusesPublicAddresses()
        {
            var d = new DiscoveryReplyDto { Address = "http://8.8.8.8:8096" };
            Assert.IsNull(ServerAddress.FromDiscovery(d));
            Assert.IsNull(ServerAddress.FromDiscovery(new DiscoveryReplyDto()));
            Assert.IsNull(ServerAddress.FromDiscovery(null));
        }

        [Test]
        public void BroadcastAddress_FromAddressAndMask()
        {
            Assert.AreEqual("192.168.1.255", DiscoveryMath.BroadcastOf(IPAddress.Parse("192.168.1.20"), IPAddress.Parse("255.255.255.0")).ToString());
            Assert.AreEqual("10.1.255.255", DiscoveryMath.BroadcastOf(IPAddress.Parse("10.1.4.5"), IPAddress.Parse("255.255.0.0")).ToString());
            Assert.AreEqual(7359, DiscoveryMath.Port);
        }

        // ---- paging -------------------------------------------------------------------------------------------

        private static ItemsResult Page(int start, int count, int total)
        {
            var r = new ItemsResult { StartIndex = start, TotalRecordCount = total };
            for (int i = 0; i < count; i++) r.Items.Add(new ItemDto { Id = "i" + (start + i), Name = "n" });
            return r;
        }

        [Test]
        public void Paging_LoadsInPagesOfFifty_AndAsksEarly()
        {
            var p = new PagedItems();
            Assert.IsTrue(p.NeedsPage(0), "an empty list needs its first page");
            int gen = p.Generation;
            Assert.AreEqual(0, p.BeginLoad());
            Assert.IsFalse(p.NeedsPage(0), "already loading");
            Assert.IsTrue(p.AddPage(gen, Page(0, 50, 120)));
            Assert.AreEqual(50, p.Loaded);
            Assert.IsFalse(p.NeedsPage(10));
            Assert.IsTrue(p.NeedsPage(50 - PagedItems.LookAhead));
            Assert.AreEqual(50, p.BeginLoad());
            p.AddPage(gen, Page(50, 50, 120));
            p.BeginLoad();
            p.AddPage(gen, Page(100, 20, 120));
            Assert.AreEqual(120, p.Loaded);
            Assert.IsFalse(p.HasMore);
            Assert.IsFalse(p.NeedsPage(119));
        }

        [Test]
        public void Paging_IgnoresLateAnswers_AndOutOfOrderPages()
        {
            var p = new PagedItems();
            int old = p.Generation;
            p.BeginLoad();
            p.Reset();
            Assert.IsFalse(p.AddPage(old, Page(0, 50, 100)), "answer for the folder we left");
            Assert.AreEqual(0, p.Loaded);
            int gen = p.Generation;
            p.BeginLoad();
            p.AddPage(gen, Page(50, 10, 100));
            Assert.IsTrue(p.Failed, "a page that does not follow on stops instead of duplicating");
            Assert.AreEqual(0, p.Loaded);
            p.Retry();
            Assert.IsTrue(p.HasMore);
        }

        [Test]
        public void Paging_EmptyAnswerEndsTheList()
        {
            var p = new PagedItems();
            int gen = p.Generation;
            p.BeginLoad();
            p.AddPage(gen, Page(0, 0, 0));
            Assert.AreEqual(0, p.Loaded);
            Assert.IsFalse(p.NeedsPage(0), "nothing to load, but the server answered");
        }

        // ---- Quick Connect -------------------------------------------------------------------------------------

        [Test]
        public void QuickConnect_HappyPath()
        {
            var f = new QuickConnectFlow();
            f.Start(0);
            Assert.AreEqual(QcState.CheckingEnabled, f.State);
            f.OnEnabled(true);
            Assert.AreEqual(QcState.Initiating, f.State);
            f.OnInitiated("123456", "sec", 10);
            Assert.AreEqual(QcState.Waiting, f.State);
            Assert.AreEqual("123456", f.Code);
            Assert.IsFalse(f.ShouldPoll(11));
            Assert.IsTrue(f.ShouldPoll(13.1));
            Assert.IsFalse(f.ShouldPoll(13.2), "polls are three seconds apart");
            f.OnPolled(false);
            Assert.AreEqual(QcState.Waiting, f.State);
            Assert.IsTrue(f.ShouldPoll(16.5));
            f.OnPolled(true);
            Assert.AreEqual(QcState.Authorizing, f.State);
            f.OnAuthorized();
            Assert.AreEqual(QcState.Done, f.State);
            Assert.IsTrue(f.Finished);
        }

        [Test]
        public void QuickConnect_SwitchedOff_Expiry_AndFailures()
        {
            var off = new QuickConnectFlow();
            off.Start(0); off.OnEnabled(false);
            Assert.AreEqual(QcState.Disabled, off.State);
            StringAssert.Contains("switched off", off.Error);

            var f = new QuickConnectFlow();
            f.Start(0); f.OnEnabled(true); f.OnInitiated("111111", "s", 0);
            f.Tick(QuickConnectFlow.LifetimeSeconds - 1);
            Assert.AreEqual(QcState.Waiting, f.State);
            f.Tick(QuickConnectFlow.LifetimeSeconds + 1);
            Assert.AreEqual(QcState.Expired, f.State);

            var g = new QuickConnectFlow();
            g.Start(0); g.OnEnabled(true); g.OnInitiated("111111", "s", 0);
            g.OnPollFailed(404);
            Assert.AreEqual(QcState.Expired, g.State, "the server forgot the code");

            var h = new QuickConnectFlow();
            h.Start(0); h.OnEnabled(true); h.OnInitiated("111111", "s", 0);
            for (int i = 0; i < QuickConnectFlow.MaxPollFailures - 1; i++) h.OnPollFailed(500);
            Assert.AreEqual(QcState.Waiting, h.State, "a few hiccups are fine");
            h.OnPollFailed(0);
            Assert.AreEqual(QcState.Failed, h.State);

            var e = new QuickConnectFlow();
            e.Start(0); e.OnEnabled(true); e.OnInitiated("", "", 0);
            Assert.AreEqual(QcState.Failed, e.State, "no code from the server");
        }

        [Test]
        public void QuickConnect_LateAnswersAreIgnored()
        {
            var f = new QuickConnectFlow();
            f.Start(0); f.OnEnabled(true); f.OnInitiated("111111", "s", 0);
            f.Cancel();
            f.OnPolled(true);
            f.OnAuthorized();
            Assert.AreEqual(QcState.Idle, f.State);
        }

        // ---- progress reports ----------------------------------------------------------------------------------

        [Test]
        public void Progress_StartThenEveryTenSeconds()
        {
            var r = new ProgressReporter();
            r.Begin();
            Assert.AreEqual(ReportKind.None, r.Update(0, CinemaState.Buffering, 0));
            Assert.AreEqual(ReportKind.Start, r.Update(1, CinemaState.Playing, 0));
            Assert.AreEqual(ReportKind.None, r.Update(5, CinemaState.Playing, 4));
            Assert.AreEqual(ReportKind.None, r.Update(10.9, CinemaState.Playing, 9.9));
            Assert.AreEqual(ReportKind.Progress, r.Update(11.0, CinemaState.Playing, 10));
            Assert.AreEqual(ReportKind.None, r.Update(15, CinemaState.Playing, 14));
            Assert.AreEqual(ReportKind.Progress, r.Update(21, CinemaState.Playing, 20));
        }

        [Test]
        public void Progress_PauseAndResumeReportAtOnce_AndBufferingIsQuiet()
        {
            var r = new ProgressReporter();
            r.Begin();
            r.Update(0, CinemaState.Playing, 0);
            Assert.AreEqual(ReportKind.Progress, r.Update(2, CinemaState.Paused, 2));
            Assert.IsTrue(r.LastPaused);
            Assert.AreEqual(ReportKind.None, r.Update(30, CinemaState.Paused, 2), "nothing new while paused");
            Assert.AreEqual(ReportKind.Progress, r.Update(31, CinemaState.Playing, 2));
            Assert.AreEqual(ReportKind.None, r.Update(60, CinemaState.Buffering, 3));
        }

        [Test]
        public void Progress_StopOnceAtEnd_WithLastPosition()
        {
            var r = new ProgressReporter();
            r.Begin();
            r.Update(0, CinemaState.Playing, 0);
            r.Update(3, CinemaState.Playing, 3);
            Assert.AreEqual(ReportKind.Stop, r.Update(4, CinemaState.Idle, 0));
            Assert.AreEqual(3.0, r.LastPosition, 0.001, "the player forgets the position at the end, the reporter does not");
            Assert.AreEqual(ReportKind.None, r.Update(5, CinemaState.Idle, 0));

            var e = new ProgressReporter();
            e.Begin();
            e.Update(0, CinemaState.Playing, 0);
            Assert.AreEqual(ReportKind.Stop, e.Update(1, CinemaState.Ended, 99));
            Assert.IsTrue(e.EndedNaturally);
        }

        [Test]
        public void Progress_AppPauseFlushes_AndNothingBeforeStart()
        {
            var r = new ProgressReporter();
            r.Begin();
            Assert.AreEqual(ReportKind.None, r.Flush(1), "nothing started yet");
            Assert.AreEqual(ReportKind.None, r.Close());
            r.Update(0, CinemaState.Playing, 0);
            Assert.AreEqual(ReportKind.Progress, r.Flush(2));
            Assert.AreEqual(ReportKind.Stop, r.Close());
            Assert.AreEqual(ReportKind.None, r.Close());
        }

        [Test]
        public void Progress_FailedBeforeStart_SendsNothing()
        {
            var r = new ProgressReporter();
            r.Begin();
            Assert.AreEqual(ReportKind.None, r.Update(1, CinemaState.Error, 0));
            Assert.AreEqual(ReportKind.None, r.Update(2, CinemaState.Playing, 0));
        }

        // ---- another video replaces ours -----------------------------------------------------------------------------

        [Test]
        public void Replaced_ByLocalFile_StopsWithTheFilmsLastPosition_AndNothingAfter()
        {
            var r = new ProgressReporter();
            r.Begin(5);
            Assert.AreEqual(ReportKind.Start, r.Update(0, CinemaState.Playing, 0, 5));
            r.Update(3, CinemaState.Playing, 1830, 5);
            // a local file starts: the cinema's play number goes to 6 and its position is tiny
            Assert.AreEqual(ReportKind.Stop, r.Update(4, CinemaState.Buffering, 0, 6));
            Assert.AreEqual(1830.0, r.LastPosition, 0.001, "the stop carries the film's own position");
            Assert.IsFalse(r.EndedNaturally);
            Assert.AreEqual(ReportKind.None, r.Update(5, CinemaState.Playing, 2, 6));
            Assert.AreEqual(ReportKind.None, r.Update(30, CinemaState.Playing, 27, 6), "no progress of the local file is ever sent");
            Assert.AreEqual(1830.0, r.LastPosition, 0.001);
            Assert.AreEqual(ReportKind.None, r.Close());
        }

        [Test]
        public void StoppedBeforeStart_ThenLocalFile_SendsNothing()
        {
            var r = new ProgressReporter();
            r.Begin(5);
            Assert.AreEqual(ReportKind.None, r.Update(0, CinemaState.Buffering, 0, 5));
            Assert.AreEqual(ReportKind.None, r.Update(1, CinemaState.Idle, 0, 5), "stopped before it played");
            Assert.IsTrue(r.Stopped);
            Assert.AreEqual(ReportKind.None, r.Update(2, CinemaState.Playing, 0, 6));
            Assert.AreEqual(ReportKind.None, r.Update(20, CinemaState.Playing, 18, 6));

            var q = new ProgressReporter();
            q.Begin(5);
            Assert.AreEqual(ReportKind.None, q.Update(0, CinemaState.Buffering, 0, 5));
            Assert.AreEqual(ReportKind.None, q.Update(1, CinemaState.Playing, 0, 6), "replaced before ours started");
            Assert.IsTrue(q.Stopped);
        }

        [Test]
        public void Replaced_ByAnotherJellyfinFilm_OldStopsNewStartsClean()
        {
            var r = new ProgressReporter();
            r.Begin(5);
            r.Update(0, CinemaState.Playing, 0, 5);
            r.Update(2, CinemaState.Playing, 700, 5);
            Assert.AreEqual(ReportKind.Stop, r.Close(), "the new Play ends the old film first");
            Assert.AreEqual(700.0, r.LastPosition, 0.001);
            r.Begin(6);
            Assert.AreEqual(ReportKind.Start, r.Update(3, CinemaState.Playing, 0, 6));
            Assert.AreEqual(ReportKind.None, r.Update(4, CinemaState.Playing, 1, 6));
            Assert.AreEqual(0.0, r.LastPosition, 1.0, "the old position is gone");
            Assert.AreEqual(ReportKind.Stop, r.Update(5, CinemaState.Playing, 1, 7), "a third video replaces the second");
        }

        // ---- device profile and playback plan -----------------------------------------------------------------------

        [Test]
        public void DeviceProfile_ListsPhoneCodecs_AndAc3OnlyWhenDecodable()
        {
            var p = new DeviceProfile();
            string json = p.ToJson();
            foreach (string c in new[] { "h264", "hevc", "vp9", "av1" }) StringAssert.Contains(c, json);
            StringAssert.Contains("\"Protocol\":\"hls\"", json);
            StringAssert.DoesNotContain("ac3", json);
            Assert.AreEqual("aac,mp3,opus,vorbis,flac", p.AudioCodecs());
            p.PhoneDecodesAc3 = true; p.PhoneDecodesEac3 = true;
            StringAssert.EndsWith("ac3,eac3", p.AudioCodecs());
            StringAssert.Contains("4096", json);
        }

        [Test]
        public void DeviceProfile_IsBalancedJson()
        {
            string json = new DeviceProfile { PhoneDecodesAc3 = true }.ToJson();
            int brace = 0, bracket = 0; bool inStr = false;
            foreach (char c in json) { if (c == '"') inStr = !inStr; if (inStr) continue; if (c == '{') brace++; if (c == '}') brace--; if (c == '[') bracket++; if (c == ']') bracket--; }
            Assert.AreEqual(0, brace); Assert.AreEqual(0, bracket);
            string body = Api().PlaybackInfo("it", "ms", 2, -1, new DeviceProfile()).Body;
            StringAssert.Contains("\"AudioStreamIndex\":2", body);
            StringAssert.Contains("\"EnableDirectPlay\":true", body);
            StringAssert.Contains("\"DeviceProfile\":{", body);
        }

        private static PlaybackInfoResult Info(bool direct, string transcodeUrl, bool directStream = false)
        {
            var i = new PlaybackInfoResult { PlaySessionId = "ps" };
            i.MediaSources.Add(new MediaSourceDto { Id = "ms", SupportsDirectPlay = direct, SupportsDirectStream = directStream, TranscodingUrl = transcodeUrl });
            return i;
        }

        [Test]
        public void Decide_PrefersDirectPlay_ThenHls_ThenError()
        {
            var a = Api();
            var d = a.Decide("it", Info(true, "/videos/it/master.m3u8?api_key=SECRET"));
            Assert.AreEqual(PlayMethod.DirectPlay, d.Method);
            StringAssert.Contains("/Videos/it/stream?static=true", d.Url);
            Assert.AreEqual("ps", d.PlaySessionId);

            var t = a.Decide("it", Info(false, "/videos/it/master.m3u8?api_key=SECRET"));
            Assert.AreEqual(PlayMethod.Transcode, t.Method);
            Assert.AreEqual("http://192.168.1.20:8096/videos/it/master.m3u8?api_key=SECRET", t.Url);
            StringAssert.DoesNotContain("SECRET", a.Redact(t.Url));

            Assert.IsNotNull(a.Decide("it", Info(false, null)).Error);
            Assert.IsNotNull(a.Decide("it", null).Error);
            Assert.IsNotNull(a.Decide("it", new PlaybackInfoResult()).Error);
            Assert.IsNotNull(a.Decide("it", new PlaybackInfoResult { ErrorCode = "NoCompatibleStream" }).Error);
        }

        [Test]
        public void StereoFor_MapsServerFormats()
        {
            Assert.AreEqual(StereoMode.SideBySideHalf, JellyfinApi.StereoFor("HalfSideBySide"));
            Assert.AreEqual(StereoMode.SideBySide, JellyfinApi.StereoFor("FullSideBySide"));
            Assert.AreEqual(StereoMode.TopBottomHalf, JellyfinApi.StereoFor("HalfTopAndBottom"));
            Assert.AreEqual(StereoMode.TopBottom, JellyfinApi.StereoFor("FullTopAndBottom"));
            Assert.IsNull(JellyfinApi.StereoFor(null), "the cinema guesses");
            Assert.IsNull(JellyfinApi.StereoFor("MVC"));
        }

        [Test]
        public void TrackChoices_TextSubtitlesOnly_AndCycling()
        {
            var src = new MediaSourceDto { DefaultAudioStreamIndex = 2 };
            src.MediaStreams.Add(new MediaStreamDto { Index = 0, Type = "Video" });
            src.MediaStreams.Add(new MediaStreamDto { Index = 1, Type = "Audio", Language = "eng" });
            src.MediaStreams.Add(new MediaStreamDto { Index = 2, Type = "Audio", DisplayTitle = "German 5.1" });
            src.MediaStreams.Add(new MediaStreamDto { Index = 3, Type = "Subtitle", IsTextSubtitleStream = true, Language = "eng" });
            src.MediaStreams.Add(new MediaStreamDto { Index = 4, Type = "Subtitle", IsTextSubtitleStream = false, Language = "fra" });
            var t = TrackChoices.From(src);
            Assert.AreEqual(2, t.Audio.Count);
            Assert.AreEqual(1, t.Subtitles.Count, "picture subtitles are left out");
            Assert.AreEqual(2, t.AudioStreamIndex, "starts on the server's default");
            t.NextAudio();
            Assert.AreEqual(1, t.AudioStreamIndex);
            Assert.AreEqual(-1, t.SubtitleStreamIndex);
            t.NextSubtitle();
            Assert.AreEqual(3, t.SubtitleStreamIndex);
            t.NextSubtitle();
            Assert.AreEqual(-1, t.SubtitleStreamIndex);
            Assert.AreEqual("Subtitles: off", t.SubtitleLabel());
            Assert.AreEqual(-1, TrackChoices.From(null).AudioStreamIndex);
        }

        // ---- addresses and the LAN rule -----------------------------------------------------------------------------

        [TestCase("192.168.1.20", "http://192.168.1.20:8096")]
        [TestCase("  192.168.1.20:8920 \n", "http://192.168.1.20:8920")]
        [TestCase("http://jellyfin.local", "http://jellyfin.local")]
        [TestCase("http://nas:8096/", "http://nas:8096")]
        [TestCase("https://media.example.com/jf/", "https://media.example.com/jf")]
        [TestCase("10.0.0.5", "http://10.0.0.5:8096")]
        public void Address_Normalize_Accepts(string input, string expected)
        {
            string err;
            Assert.AreEqual(expected, ServerAddress.Normalize(input, out err), err);
        }

        [TestCase("")]
        [TestCase(null)]
        [TestCase("ftp://192.168.1.2")]
        [TestCase("http://8.8.8.8:8096")]
        [TestCase("http://user:pw@192.168.1.2")]
        [TestCase("http://192.168.1.2/?x=1")]
        [TestCase("http://")]
        public void Address_Normalize_Refuses(string input)
        {
            string err;
            Assert.IsNull(ServerAddress.Normalize(input, out err));
            Assert.IsNotNull(err);
        }

        [Test]
        public void LanRule_ResolvedAddressesMustAllBePrivate()
        {
            Assert.IsTrue(ServerAddress.AllPrivate(new[] { IPAddress.Parse("192.168.0.4"), IPAddress.Parse("10.2.3.4") }));
            Assert.IsFalse(ServerAddress.AllPrivate(new[] { IPAddress.Parse("192.168.0.4"), IPAddress.Parse("93.184.216.34") }), "one public address is enough to refuse");
            Assert.IsFalse(ServerAddress.AllPrivate(new IPAddress[0]));
            Assert.IsFalse(ServerAddress.AllPrivate(null));
            Assert.IsTrue(ServerAddress.AllPrivate(new[] { IPAddress.Parse("fd00::1") }));
            Assert.IsNotNull(LanUrlPolicy.Check("http://93.184.216.34:8096/"), "the shared rule refuses a public address typed as a number");
            Assert.IsNull(LanUrlPolicy.Check("http://media.example.com"), "a DNS name passes the early rule: the transport must look it up");
        }

        // ---- cache, text, store ----------------------------------------------------------------------------------------

        [Test]
        public void Lru_DropsLeastRecentlyUsed()
        {
            var l = new LruKeys(3);
            Assert.IsNull(l.Touch("a")); l.Touch("b"); l.Touch("c");
            l.Touch("a");
            var dropped = l.Touch("d");
            Assert.AreEqual(1, dropped.Count);
            Assert.AreEqual("b", dropped[0]);
            Assert.AreEqual(3, l.Count);
            Assert.IsFalse(l.Contains("b"));
        }

        [Test]
        public void Text_ClockLengthAndWrap()
        {
            Assert.AreEqual("0:05", JfText.Clock(5));
            Assert.AreEqual("1:05:09", JfText.Clock(3909));
            Assert.AreEqual("0:00", JfText.Clock(-4));
            Assert.AreEqual("1 h 45 min", JfText.Length(6300));
            Assert.AreEqual("50 min", JfText.Length(3000));
            Assert.AreEqual("", JfText.Length(0));
            var lines = JfText.Wrap("one two three four five six seven eight nine ten", 14, 2);
            Assert.AreEqual(2, lines.Count);
            Assert.IsTrue(lines[1].EndsWith("..."));
            foreach (var l in lines) Assert.LessOrEqual(l.Length, 14);
            Assert.AreEqual(0, JfText.Wrap(null, 20, 3).Count);
            Assert.AreEqual(1, JfText.Wrap("short", 20, 3).Count);
        }

        [Test]
        public void Store_RoundTrips_AndKeepsTheDeviceId()
        {
            string dir = Path.Combine(Path.GetTempPath(), "jf-test-" + System.Guid.NewGuid().ToString("N"));
            try
            {
                var store = new JellyfinStore(dir);
                var s = store.Load();
                Assert.IsNotEmpty(s.DeviceId);
                s.ServerUrl = "http://192.168.1.20:8096"; s.Token = "t"; s.UserId = "u";
                s.Remember("http://192.168.1.20:8096", "Den");
                s.Remember("http://192.168.1.20:8096", "Den");
                Assert.AreEqual(1, s.Recent.Count);
                Assert.IsTrue(store.Save(s));
                var again = new JellyfinStore(dir).Load();
                Assert.AreEqual(s.DeviceId, again.DeviceId);
                Assert.IsTrue(again.SignedIn);
                again.ClearSession();
                Assert.IsFalse(again.SignedIn);
                File.WriteAllText(store.FilePath, "garbage{");
                Assert.IsNotNull(new JellyfinStore(dir).Load(), "an unreadable file starts fresh");
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Test]
        public void Rows_ShowResumeAndWatched()
        {
            var it = new ItemDto { Type = "Movie", ProductionYear = 2001, UserData = new UserDataDto { PlaybackPositionTicks = 6000000000 } };
            Assert.AreEqual("resume 10:00", JellyfinUi.RowSecond(it));
            it.UserData.PlaybackPositionTicks = 0; it.UserData.Played = true;
            Assert.AreEqual("watched", JellyfinUi.RowSecond(it));
            var ep = new ItemDto { Type = "Episode", Name = "Pilot", IndexNumber = 1, SeriesName = "Show" };
            Assert.AreEqual("Show - 1. Pilot", JellyfinUi.RowTitle(ep, true));
            Assert.AreEqual("1. Pilot", JellyfinUi.RowTitle(ep, false));
        }

        [Test]
        public void ControlsLogic_JumpsSlidersAndTracks()
        {
            Assert.AreEqual(0.0, ControlsLogic.Jump(5, -30, 100));
            Assert.AreEqual(100.0, ControlsLogic.Jump(90, 30, 100));
            Assert.AreEqual(130.0, ControlsLogic.Jump(100, 30, 0), "unknown length: no upper limit");
            Assert.AreEqual(500, ControlsLogic.SliderFromPosition(50, 100));
            Assert.AreEqual(0, ControlsLogic.SliderFromPosition(5, 0));
            Assert.AreEqual(25.0, ControlsLogic.PositionFromSlider(250, 100), 0.001);
            Assert.AreEqual(-1, ControlsLogic.NextTrack(1, 2, true));
            Assert.AreEqual(0, ControlsLogic.NextTrack(-1, 2, true));
            Assert.AreEqual(0, ControlsLogic.NextTrack(1, 2, false));
            Assert.IsTrue(ControlsLogic.ShouldAutoShow(CinemaState.Buffering, CinemaState.Playing, false));
            Assert.IsFalse(ControlsLogic.ShouldAutoShow(CinemaState.Paused, CinemaState.Playing, true));
            Assert.IsFalse(ControlsLogic.ShouldAutoShow(CinemaState.Paused, CinemaState.Paused, false));
        }
    }
}
