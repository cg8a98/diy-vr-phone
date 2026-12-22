using System.Collections.Generic;
using DiyVr.AppWindows;
using DiyVr.App;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Keyboard;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Api = DiyVr.AppWindows.AppWindows;

namespace DiyVr.Tests.AppWindows
{
    public class WindowTests
    {
        private sealed class FakePicture : IWindowPicture
        {
            public bool Released;
            public Texture Picture { get { return null; } }
            public bool Ready { get { return true; } }
            public string Error { get { return string.Empty; } }
            public int Frames { get { return 1; } }
            public void Update() { }
            public void Release() { Released = true; }
        }

        private sealed class FakeBackend : IWindowBackend
        {
            public string State = "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0;asked=-2";
            public string Service = "none";
            public readonly Queue<string> Results = new Queue<string>();
            public readonly List<string> Calls = new List<string>();
            public readonly List<FakePicture> Pictures = new List<FakePicture>();
            public readonly List<string> Typed = new List<string>();
            public string ShizukuState() { return State; }
            public void RequestPermission() { Calls.Add("permission"); }
            public void BindService() { Calls.Add("bind"); Service = "connected"; }
            public void UnbindService() { Calls.Add("unbind"); Service = "none"; }
            public string ServiceState() { return Service; }
            public string PollResult() { return Results.Count > 0 ? Results.Dequeue() : string.Empty; }
            public IWindowPicture CreatePicture() { var p = new FakePicture(); Pictures.Add(p); return p; }
            public void Open(int id, IWindowPicture p) { Calls.Add("open " + id); Results.Enqueue(id + "|open|4:ok:open"); }
            public void StartApp(int id, string package) { Calls.Add("start " + id); Results.Enqueue(id + "|start|5:ok:started"); }
            public void Touch(int id, int action, float x, float y) { Calls.Add("touch " + id); }
            public void Key(int id, int keyCode) { Calls.Add("key " + id + " " + keyCode); }
            public void Text(int id, string text) { Calls.Add("text " + id); Typed.Add(text); }
            public void Close(int id) { Calls.Add("close " + id); }
            public void Probe(int id) { Calls.Add("probe " + id); }
            public string ListApps() { return "com.b.two\tBeta\ncom.a.one\talpha\nbad name\tx\n"; }
            public Texture2D Icon(string package, int size, Color32 background) { return null; }
        }

        // ---- pure logic -----------------------------------------------------------------------------------------
        [Test]
        public void AppListSortsByNameWithRecentFirstAndDropsBadNames()
        {
            var apps = AppList.Parse("com.c.x\tCalc\ncom.a.x\tzoo\ncom.b.x\tAlpha\n-x\tbad\ncom.b.x\tagain\n");
            Assert.AreEqual(3, apps.Count);
            var ordered = AppList.Order(apps, new List<string> { "com.a.x" });
            Assert.AreEqual("zoo", ordered[0].Label);
            Assert.AreEqual("Alpha", ordered[1].Label);
            Assert.AreEqual("Calc", ordered[2].Label);
            Assert.AreEqual("com.b.x,com.a.x", AppList.AddRecent("com.a.x,com.b.x", "com.b.x"));
            string many = string.Empty;
            for (int i = 0; i < 20; i++) many = AppList.AddRecent(many, "com.app.n" + i);
            Assert.AreEqual(AppList.MaxRecent, AppList.ReadRecent(many).Count);
        }

        [Test]
        public void InputRulesAllowOnlyTypingKeysAsciiAndRealPackageNames()
        {
            Assert.IsTrue(InputRules.IsPackageName("com.google.android.youtube"));
            foreach (string bad in new[] { "", "noDot", "a..b", ".a.b", "a.b.", "-n.x", "a.b;rm", "a.b c", "a.1b" })
                Assert.IsFalse(InputRules.IsPackageName(bad), bad);
            Assert.IsTrue(InputRules.IsAllowedKey(4));
            Assert.IsTrue(InputRules.IsAllowedKey(66));
            foreach (int bad in new[] { 3, 24, 25, 26, 187 }) Assert.IsFalse(InputRules.IsAllowedKey(bad), bad.ToString());
            Assert.IsTrue(InputRules.IsTypeable("Hello, world!\n"));
            Assert.IsTrue(InputRules.IsTypeable("caf\u00e9 \u00df \u00f1"), "the phone decides which characters have a key");
            Assert.IsFalse(InputRules.IsTypeable("a\u0000"));
            Assert.IsFalse(InputRules.IsTypeable(new string('a', InputRules.MaxText + 1)));
        }

        [Test]
        public void WindowsStayUprightFacingTheHeadBetweenOneAndThreeMetres()
        {
            Vector3 p; Quaternion r;
            var head = new Vector3(0f, 1.6f, 0f);
            WindowMath.MovePose(head, new Vector3(1f, 5f, 0f).normalized, 9f, out p, out r);
            Assert.AreEqual(WindowMath.MaxDistance, Vector3.Distance(head, p), 1e-3f);
            Assert.AreEqual(0f, (r * Vector3.forward).y, 1e-4f, "upright");
            Assert.AreEqual(90f, r.eulerAngles.y, 0.1f);
            Assert.AreEqual(WindowMath.MaxPitch, Mathf.Asin((p - head).normalized.y) * Mathf.Rad2Deg, 0.1f, "height is limited");
            WindowMath.MovePose(head, Vector3.forward, 0.1f, out p, out r);
            Assert.AreEqual(WindowMath.MinDistance, Vector3.Distance(head, p), 1e-3f);
            for (int slot = 1; slot < 3; slot++)
            {
                WindowMath.SlotPose(slot, head, Vector3.forward, out p, out r);
                Assert.Greater(Mathf.Abs(p.x), 1f, "side windows do not cover the middle one");
            }
            int size = WindowMath.DefaultSize;
            for (int i = 0; i < WindowMath.Widths.Length; i++) size = WindowMath.NextSize(size);
            Assert.AreEqual(WindowMath.DefaultSize, size);
            Assert.AreEqual(1.6f, WindowMath.PixelWidth / (float)WindowMath.PixelHeight, 1e-4f);
            Assert.AreEqual(1f / 1.6f, WindowMath.Height(1f), 1e-4f);
        }

        [Test]
        public void RedrawsLessOutOfViewAndWhenHot()
        {
            Assert.AreEqual(1, WindowMath.UpdateInterval(true, 0f, 0));
            Assert.AreEqual(2, WindowMath.UpdateInterval(false, 30f, 1));
            Assert.AreEqual(6, WindowMath.UpdateInterval(false, 120f, 0));
            Assert.AreEqual(2, WindowMath.UpdateInterval(true, 0f, 2));
            Assert.AreEqual(3, WindowMath.UpdateInterval(true, 0f, 4));
            Assert.AreEqual(1, WindowMath.Oldest(new List<float> { 5f, 1f, 3f }));
        }

        [Test]
        public void PinchWithoutMovingIsATapAndMovingIsADrag()
        {
            var t = new PinchTouch();
            TouchOp a, b, up; bool hasUp;
            t.Begin(100f, 100f);
            Assert.AreEqual(0, t.Move(5f, 5f, out a, out b));
            Assert.IsTrue(t.End(out up, out hasUp));
            Assert.IsFalse(hasUp);
            t.Begin(100f, 100f);
            Assert.AreEqual(2, t.Move(0f, 100f, out a, out b));
            Assert.AreEqual(0, a.Action);
            Assert.AreEqual(2, b.Action);
            Assert.AreEqual(200f, b.Y, 1e-3f);
            Assert.AreEqual(1, t.Move(0f, 5000f, out a, out b));
            Assert.AreEqual(WindowMath.PixelHeight - 1, a.Y, 1e-3f, "kept on the screen");
            Assert.IsFalse(t.End(out up, out hasUp));
            Assert.IsTrue(hasUp);
            Assert.AreEqual(1, up.Action);
        }

        [Test]
        public void SessionTellsTheUserWhatWentWrong()
        {
            var s = new WindowSession(0f);
            s.Opening(0f);
            Assert.IsTrue(s.Opened("4:ok:open"));
            s.Started("5:ok:started", 1f);
            Assert.AreEqual(WindowState.Live, s.State);
            s.Probed("tasks=1;secure=1", 2f);
            Assert.AreEqual(WindowSession.SecureText, s.Message);
            s.Probed("tasks=-1;secure=0", 3f);
            Assert.AreEqual(string.Empty, s.Message);
            s.Probed("tasks=0;secure=-1", 4f);
            s.Probed("garbage", 6f);
            Assert.AreEqual(WindowState.Live, s.State, "one empty report is not enough");
            s.Probed("tasks=0;secure=-1", 9f);
            Assert.AreEqual(WindowSession.ClosedText, s.Message);

            var refused = new WindowSession(0f);
            refused.Opening(0f);
            refused.Opened("4:ok:open");
            refused.Started("5:fail:Warning: Activity not started, its current task has been brought to the front", 1f);
            StringAssert.Contains("already open", refused.Message);

            var silent = new WindowSession(0f);
            silent.Tick(WindowSession.ConnectTimeout + 1f, 0);
            Assert.AreEqual(WindowState.Failed, silent.State);
        }

        // ---- the scene ------------------------------------------------------------------------------------------
        private FakeBackend _fake;

        [SetUp]
        public void SetUp() { _fake = new FakeBackend(); Api.UseBackend(_fake); }

        [TearDown]
        public void TearDown()
        {
            if (Api.Manager != null) Object.DestroyImmediate(Api.Manager.gameObject);
            var input = Object.FindFirstObjectByType<DiyVr.Ui.UiInput>();
            if (input != null) Object.DestroyImmediate(input.gameObject);
            Api.UseBackend(null);
            PcPicture.Shown = false;
            if (VrKeyboard.Controller != null) Object.DestroyImmediate(VrKeyboard.Controller.gameObject);
        }

        private static void Run(float from, int frames)
        {
            for (int i = 0; i < frames; i++) Api.Manager.RunUpdate(from + i * 0.2f);
        }

        [Test]
        public void LauncherWindowsLimitTypingAndCloseAll()
        {
            Api.OpenLauncher();
            Assert.AreEqual(2, Api.Manager.Launcher.Count);
            Assert.IsTrue(Api.Open("com.a.one"));
            Run(Time.unscaledTime, 6);
            var view = Api.Manager.Views[0];
            Assert.AreEqual(WindowState.Live, view.Session.State);
            Assert.IsTrue(Api.SendText("hi"));
            Assert.IsTrue(Api.SendKey(66));
            Assert.IsFalse(Api.SendKey(26));
            view.CycleSize();
            Assert.AreEqual(Api.Windows[0].Width / 1.6f, Api.Windows[0].Height, 1e-4f);

            Assert.IsTrue(Api.Open("com.a.one"), "the same app is brought forward");
            Assert.AreEqual(1, Api.Windows.Count);
            Api.Open("com.b.two");
            Api.Open("com.c.three");
            view.LastUsed = -1f;
            Api.Open("com.d.four");
            Assert.AreEqual(WindowMath.MaxWindows, Api.Windows.Count);
            Assert.IsFalse(Api.Windows.Exists(w => w.Package == "com.a.one"), "the oldest was replaced");
            Assert.IsTrue(_fake.Pictures[0].Released);
            StringAssert.Contains("open", Api.Status);

            Api.CloseAll();
            Assert.AreEqual(0, Api.Windows.Count);
            foreach (var p in _fake.Pictures) Assert.IsTrue(p.Released);
            Assert.IsFalse(DiyVr.Core.ControllerModal.IsOpen);
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ShizukuMissingOrDyingShowsAMessageThatCanBeClosed()
        {
            _fake.State = "installed=0;running=0;permission=-1;forever=0;version=-1;uid=-1;prev11=0;asked=-2";
            Api.OpenLauncher();
            Api.Open("com.a.one");
            StringAssert.Contains("needs Shizuku", Api.Manager.Views[0].Session.Message);
            Api.CloseAll();

            _fake.State = "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0;asked=-2";
            Api.Open("com.a.one");
            Run(Time.unscaledTime, 6);
            _fake.Service = "lost";
            Run(Time.unscaledTime + 10f, 2);
            Assert.AreEqual(WindowSession.LostText, Api.Manager.Views[0].Session.Message);
            Api.CloseAll();
            Assert.AreEqual(0, Api.Windows.Count);
        }

        [Test]
        public void APcGamePicture_HidesWindowsAndKeyboard_AndBringsThemBack()
        {
            Api.OpenLauncher();
            Api.Open("com.a.one");
            Run(Time.unscaledTime, 6);
            var view = Api.Manager.Views[0];
            Api.Manager.Launcher.Panel.Show();
            Assert.IsTrue(Api.OpenKeyboard(view.Id));
            var keyboard = VrKeyboard.Controller;

            PcPicture.Shown = true;
            Run(Time.unscaledTime + 2f, 2);
            keyboard.RunUpdate(Time.unscaledTime);
            Assert.IsFalse(view.gameObject.activeSelf);
            Assert.IsFalse(Api.Manager.Launcher.Panel.IsShown);
            Assert.IsFalse(keyboard.View.gameObject.activeSelf);
            Assert.IsFalse(ControllerModal.IsOpen, "the game keeps the controller");
            Assert.AreEqual("paused in PC game", Api.Status);
            Api.Open("com.b.two");
            Run(Time.unscaledTime + 3f, 1);
            Assert.IsFalse(Api.Manager.Views[1].gameObject.activeSelf, "opened meanwhile: hidden too");

            PcPicture.Shown = false;
            Run(Time.unscaledTime + 4f, 1);
            keyboard.RunUpdate(Time.unscaledTime);
            Assert.AreEqual(2, Api.Windows.Count);
            Assert.IsTrue(view.gameObject.activeSelf);
            Assert.AreEqual(WindowState.Live, view.Session.State);
            Assert.IsTrue(keyboard.View.gameObject.activeSelf);
            Assert.IsTrue(VrKeyboard.IsOpen);
        }

        [Test]
        public void ReadyCheck_ClosedEvent_AndAppNames_WorkWithoutTheLauncher()
        {
            _fake.State = "installed=1;running=0;permission=0";
            Assert.IsFalse(Api.IsReady);
            Assert.AreEqual("start Shizuku", Api.Readiness);
            Api.LoadAppNames();
            Assert.IsNull(Api.Manager, "not ready: nothing is made");

            _fake.State = "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0;asked=-2";
            Api.UseBackend(_fake);
            Assert.IsTrue(Api.IsReady);
            Api.LoadAppNames();
            Assert.IsNull(Api.Manager.Launcher);
            var closed = new System.Collections.Generic.List<string>();
            System.Action<string, bool> handler = (package, all) => closed.Add(package + (all ? " all" : ""));
            Api.WindowClosed += handler;
            try
            {
                Api.Open("com.a.one");
                Api.Open("com.b.two");
                Api.Manager.Close(Api.Manager.Views[0]);
                Api.CloseAll();
                CollectionAssert.AreEqual(new[] { "com.a.one", "com.b.two all" }, closed);
            }
            finally { Api.WindowClosed -= handler; }
        }

        private static void Press(KeyType type, string value = null)
        {
            var keys = VrKeyboard.Controller.View.Keys;
            VrKeyboard.Controller.PressKey(keys.FindIndex(k => k.Def.Type == type && (value == null || k.Def.Value == value)));
        }

        [Test]
        public void KeyboardTypesIntoItsOwnWindowAndGivesTheControllerBack()
        {
            Api.Open("com.a.one");
            Api.Open("com.b.two");
            Run(Time.unscaledTime, 6);
            int first = Api.Manager.Views[0].Id;
            ControllerModal.Take(Api.Manager); // opened while the window still has the controller
            Assert.IsTrue(Api.OpenKeyboard(first));
            Assert.IsFalse(ControllerModal.IsOwnedBy(Api.Manager));
            Assert.IsTrue(ControllerModal.BlocksHomeMenu, "START means Done while typing");
            _fake.Calls.Clear();

            Press(KeyType.Backspace); // nothing typed yet: the app may already hold text
            Press(KeyType.Left);
            Press(KeyType.Right);
            Press(KeyType.Char, "h");
            Run(Time.unscaledTime + 1f, 2);
            Assert.IsFalse(ControllerModal.IsOwnedBy(Api.Manager), "windows stay out while typing");
            Press(KeyType.Done);

            var sent = _fake.Calls.FindAll(c => c.StartsWith("key ") || c.StartsWith("text "));
            CollectionAssert.AreEqual(new[] { "key " + first + " 67", "key " + first + " 21", "key " + first + " 22", "text " + first, "key " + first + " 66" }, sent);
            CollectionAssert.AreEqual(new[] { "h" }, _fake.Typed);
            VrKeyboard.Controller.RunUpdate(2f);
            Assert.IsFalse(ControllerModal.IsOpen, "nobody is left holding the controller");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void ClosingTheWindowClosesItsKeyboardOnly()
        {
            Api.Open("com.a.one");
            Api.Open("com.b.two");
            Run(Time.unscaledTime, 6);
            var first = Api.Manager.Views[0];
            Assert.IsTrue(Api.OpenKeyboard(first.Id));
            Api.Manager.Close(Api.Manager.Views[1]);
            Assert.IsTrue(VrKeyboard.IsOpen);
            Api.Manager.Close(first);
            Assert.IsFalse(VrKeyboard.IsOpen);

            VrKeyboard.Open("other", "", null, t => { });
            Api.Open("com.a.one");
            Api.CloseAll();
            Assert.IsTrue(VrKeyboard.IsOpen, "another feature's keyboard is left alone");
        }

        [Test]
        public void StartStaysForTheHomeMenuWhileAWindowHasTheController()
        {
            var pressed = new GamepadButtons { Start = true, B = true, A = true };
            Api.Open("com.a.one");
            ControllerModal.Take(Api.Manager);
            var masked = GamepadControls.MaskOwned(pressed);
            Assert.IsTrue(masked.Start);
            Assert.IsFalse(masked.A || masked.B);
            var other = new object();
            ControllerModal.Take(other);
            Assert.IsFalse(GamepadControls.MaskOwned(pressed).Start);
            ControllerModal.Release(other);
            ControllerModal.Release(Api.Manager);
        }

        [Test]
        public void TypingProblemsShowBrieflyInTheWindow()
        {
            Api.Open("com.a.one");
            float now = Time.unscaledTime;
            Run(now, 6);
            var view = Api.Manager.Views[0];
            _fake.Results.Enqueue(view.Id + "|input|7:fail:These characters have no key");
            Api.Manager.RunUpdate(now + 2f);
            var message = view.transform.Find("Message").GetComponent<TextMesh>();
            Assert.AreEqual("These characters have no key", message.text);
            Api.Manager.RunUpdate(now + 2f + AppWindowView.NoticeSeconds + 0.5f);
            Assert.AreEqual(string.Empty, message.text);
        }

        [Test]
        public void TilesPhoneAppsFirstTrialLast()
        {
            try
            {
                AppWindowsBootstrap.Register();
                var apps = HomeMenu.Find(AppWindowsBootstrap.AppsTileId);
                var trial = HomeMenu.Find(AppWindowsBootstrap.TileId);
                Assert.AreEqual("Phone apps", apps.Title);
                Assert.AreEqual(HomeMenu.GroupApps, apps.Group);
                Assert.Greater(trial.Order, apps.Order);
                Assert.AreEqual("ready", apps.StatusText());
            }
            finally
            {
                HomeMenu.Unregister(AppWindowsBootstrap.AppsTileId);
                HomeMenu.Unregister(AppWindowsBootstrap.TileId);
            }
        }
    }
}
