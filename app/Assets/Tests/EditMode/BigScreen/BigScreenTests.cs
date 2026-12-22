using System.Collections.Generic;
using DiyVr.AppWindows;
using DiyVr.BigScreen;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.PcVr;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.BigScreenTests
{
    public class PadStateTests
    {
        [Test]
        public void SticksAndTriggers_ScaleAndClamp_AndUpBecomesNegative()
        {
            var s = new PadState();
            s.SetSticks(new Vector2(1f, 1f), new Vector2(-2f, -1f));
            s.SetTriggers(0.5f, 2f);
            Assert.AreEqual(32767, s.Lx);
            Assert.AreEqual(-32767, s.Ly);
            Assert.AreEqual(-32767, s.Rx);
            Assert.AreEqual(32767, s.Ry);
            Assert.AreEqual(16384, s.Lt);
            Assert.AreEqual(32767, s.Rt);
            Assert.AreEqual(0, PadState.Axis(float.NaN));
        }

        [Test]
        public void Hat_GoesClockwiseFromUp()
        {
            Assert.AreEqual(0, PadState.HatValue(false, false, false, false));
            Assert.AreEqual(1, PadState.HatValue(true, false, false, false));
            Assert.AreEqual(2, PadState.HatValue(true, false, false, true));
            Assert.AreEqual(5, PadState.HatValue(false, true, false, false));
            Assert.AreEqual(8, PadState.HatValue(true, false, true, false));
        }

        [Test]
        public void Start_ShortPressIsSentOnce_LongHoldNever()
        {
            var start = new StartHold();
            start.Update(true, 0.05f);
            Assert.IsFalse(start.SendStart, "not while held");
            start.Update(false, 0.05f);
            Assert.IsTrue(start.SendStart, "a short press reaches the game on release");
            for (int i = 0; i < 4; i++) start.Update(false, 0.05f);
            Assert.IsFalse(start.SendStart);

            int fired = 0;
            for (int i = 0; i < 60; i++)
            {
                start.Update(true, 0.05f);
                Assert.IsFalse(start.SendStart);
                if (start.Fired) fired++;
            }
            start.Update(false, 0.05f);
            Assert.AreEqual(1, fired);
            Assert.IsFalse(start.SendStart, "the long hold never reaches the game");
        }
    }

    public class MachineTests
    {
        private static BigScreenMachine Live()
        {
            var m = new BigScreenMachine();
            m.Open();
            m.Gate("start Shizuku");
            StringAssert.Contains("Start Shizuku", m.Message);
            m.Opening();
            Assert.IsTrue(m.Opened("4:ok:open"));
            m.Started("5:ok:started", 0f);
            return m;
        }

        [Test]
        public void OnlyALiveScreenHandsOverTheController()
        {
            var m = new BigScreenMachine();
            m.Open();
            Assert.IsFalse(m.GiveToGame());
            m = Live();
            Assert.IsTrue(m.GiveToGame());
            m.TakeBack();
            Assert.IsFalse(m.GameHasController);
        }

        [Test]
        public void FailuresHaveAReadableLine_AndTakeTheControllerBack()
        {
            var m = Live();
            m.GiveToGame();
            m.PadAnswer("7:fail:the controller needs Android 15 or newer");
            Assert.IsFalse(m.GameHasController);
            StringAssert.Contains("Android 15", m.Message);

            m.GiveToGame();
            m.Probed("tasks=0;secure=0;pad=1", 10f);
            Assert.AreEqual(BigScreenState.Live, m.State, "one empty answer is not enough");
            m.Probed("tasks=0;secure=0;pad=1", 13f);
            Assert.AreEqual(BigScreenState.Problem, m.State);
            Assert.IsFalse(m.GameHasController);
            Assert.IsNotEmpty(m.Message);
        }

        [Test]
        public void NoPicture_SaysSoInsteadOfStayingBlack()
        {
            var m = Live();
            m.Frames(0, 20f);
            Assert.AreEqual(BigScreenMachine.NoPictureText, m.Message);
            m.Frames(3, 21f);
            Assert.IsEmpty(m.Message);
        }
    }

    public class GeometryTests
    {
        [Test]
        public void SixtyDegrees_AndPixelsFlatAndCurved()
        {
            float width = BigScreenGeometry.Width(60f, 3f);
            Assert.AreEqual(3.464f, width, 0.001f);
            float px, py;
            Assert.IsTrue(BigScreenGeometry.ToPixel(new Vector3(0f, 0f, 3f), width, 3f, 0f, out px, out py));
            Assert.AreEqual(960f, px, 0.5f);
            Assert.AreEqual(540f, py, 0.5f);
            float r = 3f / 0.5f, angle = width * 0.25f / r;
            var onCurve = new Vector3(r * Mathf.Sin(angle), 0f, 3f - r + r * Mathf.Cos(angle));
            Assert.IsTrue(BigScreenGeometry.ToPixel(onCurve, width, 3f, 0.5f, out px, out py));
            Assert.AreEqual(1440f, px, 1f);
            Assert.IsFalse(BigScreenGeometry.ToPixel(new Vector3(width, 0f, 3f), width, 3f, 0f, out px, out py));
        }

        [Test]
        public void SettingsHideByThemselves()
        {
            var hide = new AutoHide();
            hide.Show(0f);
            Assert.IsTrue(hide.Visible(false, 5f));
            Assert.IsFalse(hide.Visible(false, 7f));
            Assert.IsTrue(hide.Visible(true, 8f));
        }

        [Test]
        public void StreamingAppsComeFirst()
        {
            var apps = StreamApps.Order(new List<AppEntry>
            {
                new AppEntry("com.a.calc", "Calculator"),
                new AppEntry("com.x.y", "Nightjar"),
                new AppEntry("com.limelight", "Moonlight"),
            });
            Assert.AreEqual("Moonlight", apps[0].Label);
            Assert.AreEqual("Nightjar", apps[1].Label);
        }
    }

    public class ControllerTests
    {
        private sealed class FakeBackend : IBigScreenBackend
        {
            public int Closed;
            public void RequestPermission() { }
            public int Session, Opens;
            public string State = "none";
            public readonly Queue<string> Results = new Queue<string>();
            public void BindService() { State = "connected"; }
            public void SetSession(int session) { Session = session; }
            public string ServiceState() { return State; }
            public string PollResult() { return Results.Count > 0 ? Results.Dequeue() : string.Empty; }
            public IWindowPicture CreatePicture() { return Pictures ? new FakePicture() : null; }
            public bool Pictures;
            public void Open(IWindowPicture picture) { Opens++; }
            public void StartApp(string package) { }
            public void Touch(int action, float x, float y) { }
            public void Back() { }
            public void PadOpen() { }
            public void Pad(PadState state) { }
            public void PadClose() { }
            public void Probe() { }
            public void Close() { Closed++; }
            public string ListApps() { return "com.limelight\tMoonlight\ncom.a.calc\tCalculator\n"; }
        }

        private sealed class FakePicture : IWindowPicture
        {
            public Texture Picture { get { return null; } }
            public bool Ready { get { return true; } }
            public string Error { get { return string.Empty; } }
            public int Frames { get { return 0; } }
            public void Update() { }
            public void Release() { }
        }

        private sealed class Switch : IGameModeSwitch
        {
            public string Name { get { return "switch"; } }
            public bool IsOn { get; private set; }
            public void SetOn(bool on) { IsOn = on; }
            public Switch() { IsOn = true; }
        }

        private sealed class ShizukuUp : IWindowBackend
        {
            public string ShizukuState() { return "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0;asked=-2"; }
            public void RequestPermission() { }
            public void BindService() { }
            public void UnbindService() { }
            public string ServiceState() { return "none"; }
            public string PollResult() { return string.Empty; }
            public IWindowPicture CreatePicture() { return null; }
            public void Open(int id, IWindowPicture picture) { }
            public void StartApp(int id, string package) { }
            public void Touch(int id, int action, float x, float y) { }
            public void Key(int id, int keyCode) { }
            public void Text(int id, string text) { }
            public void Close(int id) { }
            public void Probe(int id) { }
            public string ListApps() { return string.Empty; }
            public Texture2D Icon(string package, int size, Color32 background) { return null; }
        }

        private BigScreenController _controller;

        private BigScreenController Start(FakeBackend backend)
        {
            PlayerPrefs.SetString("bigscreen.app", "com.limelight");
            _controller = BigScreenController.Create(backend);
            _controller.Open();
            return _controller;
        }

        [Test]
        public void Restart_IgnoresLateAnswers_AndGivesUpAfterATimeLimit()
        {
            DiyVr.AppWindows.AppWindows.UseBackend(new ShizukuUp());
            var backend = new FakeBackend { Pictures = true };
            Start(backend);
            _controller.RunUpdate(1f, 0.016f);
            int first = backend.Session;
            Assert.AreEqual(1, backend.Opens);

            _controller.Open(); // restart: the old close is still on its way
            _controller.RunUpdate(2f, 0.016f);
            Assert.AreEqual(2, backend.Opens, "the new session opens its own screen");
            backend.Results.Enqueue(first + "|open|4:fail:old");
            backend.Results.Enqueue(first + "|probe|tasks=0;secure=0;pad=0");
            _controller.RunUpdate(3f, 0.016f);
            Assert.AreEqual(BigScreenState.Opening, _controller.Machine.State);

            _controller.RunUpdate(30f, 0.016f);
            Assert.AreEqual(BigScreenState.Problem, _controller.Machine.State);
            Assert.AreEqual(BigScreenMachine.TimeoutText, _controller.Machine.Message);
        }

        [Test]
        public void PcVrAndBigScreen_InEitherOrder_LeaveTheSwitchesAsTheyWere()
        {
            var switches = new[] { new Switch(), new Switch(), new Switch() };
            var pcvr = new DiyVr.PcVr.PcVrGameMode(switches);
            Start(new FakeBackend());
            _controller.CloseAll();
            _controller.UseSwitches(switches);
            _controller.StopFilm = () => { };

            // Big screen first, then PC VR starts.
            _controller.Open();
            Assert.IsFalse(switches[0].IsOn);
            DiyVr.PcVr.PcVrHost.AnnounceGameMode();
            pcvr.Enter();
            Assert.IsFalse(_controller.IsOn);
            Assert.IsFalse(PcPicture.Shown);
            foreach (var s in switches) Assert.IsFalse(s.IsOn, "off during the PC game");
            pcvr.Exit();
            foreach (var s in switches) Assert.IsTrue(s.IsOn);

            // PC VR first, then the big screen.
            pcvr.Enter();
            PcPicture.Shown = true;
            _controller.StopPcVr = () => { pcvr.Exit(); PcPicture.Shown = false; };
            _controller.Open();
            Assert.IsTrue(PcPicture.Shown);
            _controller.CloseAll();
            Assert.IsFalse(PcPicture.Shown);
            foreach (var s in switches) Assert.IsTrue(s.IsOn);
        }

        [TearDown]
        public void Clean()
        {
            if (_controller != null)
            {
                _controller.CloseAll();
                Object.DestroyImmediate(_controller.gameObject);
            }
            PlayerPrefs.DeleteKey("bigscreen.app");
            PcPicture.Shown = false;
            DiyVr.AppWindows.AppWindows.UseBackend(null);
        }

        [Test]
        public void FirstUseAsksForTheApp_ThenShowsAScreenWithText_AndCloseRestores()
        {
            PlayerPrefs.DeleteKey("bigscreen.app");
            var backend = new FakeBackend();
            _controller = BigScreenController.Create(backend);
            _controller.Open();
            Assert.IsNotNull(_controller.Picker);
            Assert.IsFalse(_controller.IsOn);

            _controller.ShowPicker("again");
            PlayerPrefs.SetString("bigscreen.app", "com.limelight");
            _controller.Open();
            Assert.IsTrue(_controller.IsOn);
            Assert.IsTrue(PcPicture.Shown);
            _controller.RunUpdate(1f, 0.016f);
            Assert.IsNotEmpty(_controller.Machine.Message);
            _controller.GiveToGame();
            Assert.IsFalse(ControllerModal.IsOpen, "nothing to give it to yet");

            _controller.CloseAll();
            Assert.IsFalse(_controller.IsOn);
            Assert.IsFalse(PcPicture.Shown);
            Assert.AreEqual(1, backend.Closed);
        }

        [Test]
        public void TileIsRegisteredWithAShortStatus()
        {
            DiyVr.BigScreen.BigScreen.Register();
            var tile = System.Linq.Enumerable.First(HomeMenu.Entries, e => e.Id == DiyVr.BigScreen.BigScreen.TileId);
            Assert.LessOrEqual(tile.StatusText().Length, 19);
        }
    }
}
