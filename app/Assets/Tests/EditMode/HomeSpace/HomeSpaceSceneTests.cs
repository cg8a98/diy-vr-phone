using System;
using System.Collections.Generic;
using System.IO;
using DiyVr.AppWindows;
using DiyVr.Home;
using DiyVr.HomeSpaceFeature;
using DiyVr.Room;
using DiyVr.Stereo;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace DiyVr.Tests.HomeSpaceFeature
{
    /// <summary>Runs the real controller and the real window manager, with a fake phone side.</summary>
    public class HomeSpaceSceneTests
    {
        private sealed class FakePicture : IWindowPicture
        {
            public Texture Picture { get { return null; } }
            public bool Ready { get { return true; } }
            public string Error { get { return string.Empty; } }
            public int Frames { get { return 1; } }
            public void Update() { }
            public void Release() { }
        }

        private sealed class FakeBackend : IWindowBackend
        {
            public const string Ready = "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0;asked=-2";
            public string State = Ready;
            public readonly List<string> Calls = new List<string>();
            private readonly Queue<string> _results = new Queue<string>();
            public string ShizukuState() { return State; }
            public void RequestPermission() { Calls.Add("permission"); }
            public void BindService() { }
            public void UnbindService() { }
            public string ServiceState() { return "connected"; }
            public string PollResult() { return _results.Count > 0 ? _results.Dequeue() : string.Empty; }
            public IWindowPicture CreatePicture() { return new FakePicture(); }
            public void Open(int id, IWindowPicture p) { }
            public void StartApp(int id, string package) { }
            public void Touch(int id, int action, float x, float y) { }
            public void Key(int id, int keyCode) { }
            public void Text(int id, string text) { }
            public void Close(int id) { }
            public void Probe(int id) { }
            public string ListApps() { return "com.example.one\tOne\ncom.example.two\tTwo"; }
            public Texture2D Icon(string package, int size, Color32 background) { return null; }
        }

        private FakeBackend _backend;
        private GameObject _head;
        private string _path;
        private bool _taken;
        private RoomPose? _room;
        private float _now;
        private readonly List<HomeSpaceController> _made = new List<HomeSpaceController>();

        [SetUp]
        public void SetUp()
        {
            HomeMenu.Clear();
            _backend = new FakeBackend();
            AppWindows.AppWindows.UseBackend(_backend);
            _head = new GameObject("Head");
            _head.transform.position = new Vector3(0f, 1.5f, 0f);
            // The window manager looks for the stereo rig to know where the head is (never started in edit mode).
            _head.AddComponent<StereoRig>();
            _path = Path.Combine(Application.temporaryCachePath, "home-space-" + Guid.NewGuid().ToString("N") + ".json");
            _taken = false;
            _room = null;
            _now = 1f;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var c in _made) if (c != null) { c.Teardown(); Object.DestroyImmediate(c.gameObject); }
            _made.Clear();
            if (AppWindows.AppWindows.Manager != null) Object.DestroyImmediate(AppWindows.AppWindows.Manager.gameObject);
            AppWindows.AppWindows.UseBackend(null);
            Object.DestroyImmediate(_head);
            foreach (string name in new[] { "UiInput", "Ui Input" })
            {
                var go = GameObject.Find(name);
                if (go != null) Object.DestroyImmediate(go);
            }
            File.Delete(_path);
        }

        private HomeSpaceController Make()
        {
            var c = HomeSpaceController.Create(_path, _head.transform);
            c.Blocker = () => _taken;
            c.RoomSource = () => _room;
            _made.Add(c);
            return c;
        }

        private void Run(HomeSpaceController c, float seconds)
        {
            for (float end = _now + seconds; _now < end; _now += 0.25f) c.RunUpdate(_now);
        }

        private void SaveLayout(Vector3 position, float width, params string[] packages)
        {
            var layout = new HomeLayout();
            foreach (string p in packages)
            {
                var item = layout.GetOrAdd(p);
                item.width = width;
                item.Capture(position, 25f, new RoomPose(new Vector3(0f, 1.5f, 0f), 0f), null);
            }
            Assert.IsTrue(layout.Save(_path));
        }

        [Test]
        public void TurningOn_BuildsBackdropAndPanels_AndTurningOffRemovesThem()
        {
            LogAssert.NoUnexpectedReceived();
            var c = Make();
            c.SetOn(true);
            Run(c, 1f);
            Assert.IsTrue(c.IsActive);
            Assert.IsTrue(c.Backdrop.activeSelf);
            Assert.IsTrue(c.Info.Panel.IsShown);
            Assert.IsTrue(c.Notes.Panel.IsShown);
            Assert.IsNotEmpty(c.Info.Clock);
            Assert.LessOrEqual(c.Info.Panel.Height * HomeSpacePlacement.Scale, 1f);
            Assert.LessOrEqual(c.Notes.Panel.Height * HomeSpacePlacement.Scale, 1f);
            Assert.AreEqual("Notifications only work on the phone", c.Notes.Body(0));
            foreach (var r in c.Backdrop.GetComponentsInChildren<MeshRenderer>())
                Assert.LessOrEqual(r.sharedMaterial.renderQueue, HomeSpaceBackdrop.FloorQueue);

            c.SetOn(false);
            Assert.IsFalse(c.IsActive);
            Assert.IsFalse(c.Backdrop.activeSelf);
            Assert.IsFalse(c.Info.Panel.IsShown);
            Assert.IsNull(AppWindows.AppWindows.Manager, "nothing touched the phone apps");
            LogAssert.NoUnexpectedReceived();
        }

        [Test]
        public void AFilmOrScanAlignment_Wins_AndHomeSpaceComesBack()
        {
            var c = Make();
            c.SetOn(true);
            Run(c, 1f);
            _taken = true;
            Run(c, 0.5f);
            Assert.IsFalse(c.IsActive);
            Assert.IsFalse(c.Backdrop.activeSelf);
            Assert.IsFalse(c.Info.Panel.IsShown);
            _taken = false;
            Run(c, 0.5f);
            Assert.IsTrue(c.IsActive);
            Assert.IsTrue(c.Backdrop.activeSelf);
        }

        [Test]
        public void AScanThatLoadsLater_IsHidden_AndComesBackAsTheOwnerLeftIt()
        {
            GameObject scan = null;
            var c = Make();
            c.ScanRoot = () => scan;
            c.SetOn(true);
            Run(c, 1f);
            scan = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                var renderer = scan.GetComponent<MeshRenderer>();
                Run(c, 1.5f);
                Assert.IsFalse(renderer.enabled);
                Assert.IsTrue(scan.GetComponent<Collider>().enabled, "only the picture is hidden");
                c.SetOn(false);
                Assert.IsTrue(renderer.enabled);
                Assert.IsTrue(scan.activeSelf);

                // The owner hides the scan while home space is on: it stays hidden afterwards.
                c.SetOn(true);
                Run(c, 1.5f);
                scan.SetActive(false);
                Run(c, 1.5f);
                c.SetOn(false);
                Assert.IsFalse(scan.activeSelf);
                Assert.IsTrue(renderer.enabled);

                // Hidden before home space, shown during it: not drawn over the backdrop, shown after.
                c.SetOn(true);
                Run(c, 1.5f);
                scan.SetActive(true);
                Run(c, 1.5f);
                Assert.IsFalse(renderer.enabled);
                c.SetOn(false);
                Assert.IsTrue(renderer.enabled);
                Assert.IsTrue(scan.activeSelf);
            }
            finally { Object.DestroyImmediate(scan); }
        }

        [Test]
        public void SavedWindows_AreReopenedOneAtATime_InTheirPlaces()
        {
            var saved = new Vector3(0.8f, 1.4f, 1.6f);
            SaveLayout(saved, 1.8f, "com.example.one", "com.example.two");
            var c = Make();
            c.SetOn(true);
            Run(c, 0.5f);
            Assert.AreEqual(1, AppWindows.AppWindows.Windows.Count, "the second waits for the first");
            var first = AppWindows.AppWindows.Windows[0];
            Assert.Less((first.Position - saved).magnitude, 0.01f);
            Assert.AreEqual(1.8f, first.Width, 0.001f);

            AppWindows.AppWindows.Manager.Views[0].Session.Fail("test");
            Run(c, 0.5f);
            Assert.AreEqual(2, AppWindows.AppWindows.Windows.Count);
            CollectionAssert.DoesNotContain(_backend.Calls, "permission");
        }

        [Test]
        public void ClosingByHand_RemovesFromTheSavedLayout()
        {
            var c = Make();
            c.SetOn(true);
            Run(c, 0.5f);
            AppWindows.AppWindows.Open("com.example.one");
            AppWindows.AppWindows.Open("com.example.two");
            Run(c, 3f);
            Assert.AreEqual(2, HomeLayout.Load(_path).windows.Count);

            AppWindows.AppWindows.Manager.Close(AppWindows.AppWindows.Manager.Views[0]);
            Run(c, 3f);
            var windows = HomeLayout.Load(_path).windows;
            Assert.AreEqual(1, windows.Count);
            Assert.AreEqual("com.example.two", windows[0].package);

            c.SetOn(false);
            Assert.AreEqual(1, AppWindows.AppWindows.Windows.Count, "leaving keeps windows");
            AppWindows.AppWindows.CloseAll();
            Run(c, 3f);
            Assert.AreEqual(0, HomeLayout.Load(_path).windows.Count);
        }

        [Test]
        public void CloseAll_AlsoForgetsWindowsNotReopenedYet()
        {
            SaveLayout(new Vector3(0f, 1.5f, 2f), 1.4f, "com.example.one", "com.example.two");
            var c = Make();
            c.SetOn(true);
            Run(c, 0.5f);
            Assert.AreEqual(1, AppWindows.AppWindows.Windows.Count);
            Assert.IsNull(AppWindows.AppWindows.Manager.Launcher, "names are read without the app list panel");
            AppWindows.AppWindows.CloseAll();
            Run(c, 3f);
            Assert.AreEqual(0, AppWindows.AppWindows.Windows.Count);
            Assert.AreEqual(0, HomeLayout.Load(_path).windows.Count);
        }

        [TestCase("installed=1;running=0;permission=0", HomeSpaceText.StartShizukuLine)]
        [TestCase("installed=1;running=1;permission=0", HomeSpaceText.PermissionLine)]
        public void WithoutShizuku_OneLineAndABringBackButton_NoPrompt(string state, string line)
        {
            SaveLayout(new Vector3(0f, 1.5f, 2f), 1.4f, "com.example.one");
            _backend.State = state;
            var c = Make();
            c.SetOn(true);
            Run(c, RestoreQueue.GraceSeconds + 2f);
            Assert.AreEqual(line, c.Info.Line);
            var shown = c.Info.Panel.GetComponentsInChildren<TextMesh>();
            Assert.IsTrue(Array.Exists(shown, t => t.text == line), "the line is not cut off");
            Assert.IsTrue(c.Info.BringBack.gameObject.activeSelf);
            Assert.AreEqual(0, AppWindows.AppWindows.Windows.Count);
            CollectionAssert.DoesNotContain(_backend.Calls, "permission");
            Assert.AreEqual(1, c.Layout.windows.Count, "kept for later");
        }

        [Test]
        public void RoomFrameFoundLater_MovesTheLayoutThereOnce()
        {
            var layout = new HomeLayout();
            var room = new RoomPose(new Vector3(1f, 0f, 0f), 0f);
            layout.info.Capture(new Vector3(1f, 2f, 1.5f), 10f, new RoomPose(new Vector3(0f, 1.5f, 0f), 0f), room);
            Assert.IsTrue(layout.Save(_path));
            var c = Make();
            c.SetOn(true);
            Run(c, 1f);
            _room = new RoomPose(new Vector3(0f, 0f, 1f), 0f);
            Run(c, 1f);
            Vector3 there = _room.Value.RoomToWorld(room.WorldToRoom(new Vector3(1f, 2f, 1.5f)));
            Assert.Less((c.Info.Panel.transform.position - there).magnitude, 0.01f);
            _room = new RoomPose(new Vector3(0f, 0f, 3f), 0f);
            Run(c, 1f);
            Assert.Less((c.Info.Panel.transform.position - there).magnitude, 0.01f, "only once");
        }
    }
}
