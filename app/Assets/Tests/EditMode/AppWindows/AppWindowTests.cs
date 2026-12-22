using System.Collections.Generic;
using System.IO;
using DiyVr.AppWindows;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace DiyVr.Tests.AppWindows
{
    public class TouchMathTests
    {
        [Test]
        public void CentreIsMiddleOfScreen()
        {
            float x, y;
            Assert.IsTrue(TouchMath.PanelToDisplay(0f, 0f, 1.6f, 1f, 1280, 800, out x, out y));
            Assert.AreEqual(640f, x, 0.01f);
            Assert.AreEqual(400f, y, 0.01f);
        }

        [Test]
        public void TopLeftOfPanelIsPixelZero()
        {
            float x, y;
            Assert.IsTrue(TouchMath.PanelToDisplay(-0.8f, 0.5f, 1.6f, 1f, 1280, 800, out x, out y));
            Assert.AreEqual(0f, x, 0.01f);
            Assert.AreEqual(0f, y, 0.01f);
        }

        [Test]
        public void BottomRightStaysInsideTheLastPixel()
        {
            float x, y;
            Assert.IsTrue(TouchMath.PanelToDisplay(0.8f, -0.5f, 1.6f, 1f, 1280, 800, out x, out y));
            Assert.AreEqual(1279f, x, 0.01f);
            Assert.AreEqual(799f, y, 0.01f);
        }

        [Test]
        public void OffPanelAndBadSizesAreRejected()
        {
            float x, y;
            Assert.IsFalse(TouchMath.PanelToDisplay(0.9f, 0f, 1.6f, 1f, 1280, 800, out x, out y));
            Assert.IsFalse(TouchMath.PanelToDisplay(0f, -0.51f, 1.6f, 1f, 1280, 800, out x, out y));
            Assert.IsFalse(TouchMath.PanelToDisplay(0f, 0f, 0f, 1f, 1280, 800, out x, out y));
            Assert.IsFalse(TouchMath.PanelToDisplay(0f, 0f, 1.6f, 1f, 0, 800, out x, out y));
        }

        [Test]
        public void PanelShapeMatchesTheDisplay()
        {
            Assert.AreEqual((float)WindowSpec.Width / WindowSpec.Height, WindowSpec.PanelWidthMetres / WindowSpec.PanelHeightMetres, 0.001f);
        }
    }

    public class GestureTests
    {
        [Test]
        public void TapIsDownThenUpAfterTheHold()
        {
            var tap = new TapGesture();
            TouchOp down = tap.Begin(100f, 200f, 10f);
            Assert.AreEqual(0, down.Action);
            Assert.AreEqual(100f, down.X);
            Assert.IsTrue(tap.Active);
            TouchOp up;
            Assert.IsFalse(tap.Poll(10.01f, out up));
            Assert.IsTrue(tap.Poll(10f + TapGesture.HoldSeconds, out up));
            Assert.AreEqual(1, up.Action);
            Assert.AreEqual(200f, up.Y);
            Assert.IsFalse(tap.Active);
            Assert.IsFalse(tap.Poll(11f, out up));
        }

        [Test]
        public void StickInDeadzoneDoesNothing()
        {
            var s = new ScrollGesture();
            s.Feed(0.1f, 0.016f, 1280, 800);
            Assert.AreEqual(0, s.Count);
            Assert.IsFalse(s.Dragging);
        }

        [Test]
        public void StickUpPutsFingerDownThenDragsItDownAndLiftsOnRelease()
        {
            var s = new ScrollGesture();
            s.Feed(1f, 0.016f, 1280, 800);
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual(0, s[0].Action);
            Assert.AreEqual(640f, s[0].X);
            Assert.AreEqual(400f, s[0].Y);
            s.Feed(1f, 0.1f, 1280, 800);
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual(2, s[0].Action);
            Assert.AreEqual(400f + ScrollGesture.PixelsPerSecond * 0.1f, s[0].Y, 0.01f);
            s.Feed(0f, 0.016f, 1280, 800);
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual(1, s[0].Action);
            Assert.IsFalse(s.Dragging);
        }

        [Test]
        public void StickDownMovesTheFingerUp()
        {
            var s = new ScrollGesture();
            s.Feed(-1f, 0.016f, 1280, 800);
            s.Feed(-1f, 0.1f, 1280, 800);
            Assert.Less(s[0].Y, 400f);
        }

        [Test]
        public void FingerNeverLeavesTheScreenAndStartsAgain()
        {
            var s = new ScrollGesture();
            s.Feed(1f, 0.016f, 1280, 800);
            bool lifted = false;
            for (int i = 0; i < 100; i++)
            {
                s.Feed(1f, 0.05f, 1280, 800);
                for (int k = 0; k < s.Count; k++)
                {
                    Assert.GreaterOrEqual(s[k].Y, 0f);
                    Assert.LessOrEqual(s[k].Y, 799f);
                    if (s[k].Action == 1) lifted = true;
                }
            }
            Assert.IsTrue(lifted);
        }

        [Test]
        public void CancelLiftsAFinger()
        {
            var s = new ScrollGesture();
            s.Feed(1f, 0.016f, 1280, 800);
            s.Cancel(1280, 800);
            Assert.AreEqual(1, s.Count);
            Assert.AreEqual(1, s[0].Action);
            s.Cancel(1280, 800);
            Assert.AreEqual(0, s.Count);
        }
    }

    public class WireParsingTests
    {
        [Test]
        public void ParsesStepsAndKeepsColonsInTheText()
        {
            StepReport r;
            Assert.IsTrue(StepWire.TryParse("4:fail:basic flags: SecurityException: no permission", out r));
            Assert.AreEqual(4, r.Step);
            Assert.AreEqual(StepState.Fail, r.State);
            Assert.AreEqual("basic flags: SecurityException: no permission", r.Text);
            Assert.IsTrue(StepWire.TryParse("5:ok:com.android.settings", out r));
            Assert.AreEqual(StepState.Ok, r.State);
            Assert.IsTrue(StepWire.TryParse("6:wait:", out r));
            Assert.AreEqual(StepState.Wait, r.State);
            Assert.AreEqual(string.Empty, r.Text);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("nonsense")]
        [TestCase("0:ok:x")]
        [TestCase("8:ok:x")]
        [TestCase("x:ok:x")]
        [TestCase("3:maybe:x")]
        [TestCase("3:ok")]
        public void RejectsBadStrings(string wire)
        {
            StepReport r;
            Assert.IsFalse(StepWire.TryParse(wire, out r));
        }

        [Test]
        public void ParsesShizukuState()
        {
            ShizukuInfo i;
            Assert.IsTrue(ShizukuInfo.TryParse("installed=1;running=1;permission=0;forever=1;version=13;uid=2000;prev11=0;asked=-2", out i));
            Assert.IsTrue(i.Installed);
            Assert.IsTrue(i.Running);
            Assert.AreEqual(0, i.Permission);
            Assert.IsTrue(i.DeniedForever);
            Assert.AreEqual(13, i.Version);
            Assert.AreEqual(2000, i.Uid);
            Assert.IsFalse(i.PreV11);
        }

        [Test]
        public void ShizukuStateGarbageIsRejectedAndUnknownIsMinusOne()
        {
            ShizukuInfo i;
            Assert.IsFalse(ShizukuInfo.TryParse("", out i));
            Assert.IsFalse(ShizukuInfo.TryParse("hello", out i));
            Assert.IsTrue(ShizukuInfo.TryParse("installed=1", out i));
            Assert.AreEqual(-1, i.Permission);
            Assert.IsFalse(i.Running);
        }
    }

    public class StepMachineTests
    {
        private static ShizukuInfo Info(bool installed, bool running, int permission, bool forever = false)
        {
            return new ShizukuInfo { Installed = installed, Running = running, Permission = permission, DeniedForever = forever, Version = 13, Uid = 2000 };
        }

        [Test]
        public void StartsAllPending()
        {
            var m = new StepMachine();
            for (int s = 1; s <= 7; s++) Assert.AreEqual(StepState.Pending, m.StateOf(s));
            Assert.AreEqual(1, m.NextOpen);
            Assert.AreEqual(0, m.FirstFailed);
        }

        [Test]
        public void NotInstalledFailsStepOneAndLeavesTheRest()
        {
            var m = new StepMachine();
            m.ApplyShizuku(Info(false, false, -1));
            Assert.AreEqual(StepState.Fail, m.StateOf(1));
            Assert.AreEqual(StepState.Pending, m.StateOf(2));
            Assert.AreEqual(1, m.FirstFailed);
        }

        [Test]
        public void InstalledButStoppedFailsStepTwo()
        {
            var m = new StepMachine();
            m.ApplyShizuku(Info(true, false, -1));
            Assert.AreEqual(StepState.Ok, m.StateOf(1));
            Assert.AreEqual(StepState.Fail, m.StateOf(2));
            StringAssert.Contains("reboot", m.TextOf(2));
            Assert.AreEqual(StepState.Pending, m.StateOf(3));
        }

        [Test]
        public void RunningWithoutPermissionFailsStepThreeAndExplainsForever()
        {
            var m = new StepMachine();
            m.ApplyShizuku(Info(true, true, 0, true));
            Assert.AreEqual(StepState.Ok, m.StateOf(2));
            Assert.AreEqual(StepState.Fail, m.StateOf(3));
            StringAssert.Contains("Authorized apps", m.TextOf(3));
            m.ApplyShizuku(Info(true, true, 1));
            Assert.AreEqual(StepState.Ok, m.StateOf(3));
            Assert.AreEqual(4, m.NextOpen);
        }

        [Test]
        public void AFailedStepResetsLaterWaits()
        {
            var m = new StepMachine();
            m.Apply(new StepReport(4, StepState.Ok, "d"));
            m.Apply(new StepReport(5, StepState.Wait, "w"));
            m.Apply(new StepReport(6, StepState.Wait, "w"));
            m.Apply(new StepReport(4, StepState.Fail, "gone"));
            Assert.AreEqual(StepState.Pending, m.StateOf(5));
            Assert.AreEqual(StepState.Pending, m.StateOf(6));
            Assert.AreEqual(4, m.FirstFailed);
        }

        [Test]
        public void AllOkWhenSevenAreOk()
        {
            var m = new StepMachine();
            for (int s = 1; s <= 7; s++) m.Apply(new StepReport(s, StepState.Ok, "x"));
            Assert.IsTrue(m.AllOk);
            Assert.AreEqual(0, m.NextOpen);
            m.Reset();
            Assert.IsFalse(m.AllOk);
        }

        [Test]
        public void OutOfRangeStepsAreIgnored()
        {
            var m = new StepMachine();
            m.Apply(new StepReport(0, StepState.Ok, "x"));
            m.Apply(new StepReport(8, StepState.Ok, "x"));
            Assert.AreEqual(1, m.NextOpen);
        }
    }

    internal sealed class FakeHost : IAppWindowHost
    {
        public string Shizuku = "installed=1;running=1;permission=1;forever=0;version=13;uid=2000;prev11=0";
        public string Service = "none";
        public bool Gl;
        public int Frames;
        public readonly Queue<string> Results = new Queue<string>();
        public readonly List<string> Calls = new List<string>();
        public string ShizukuState() { return Shizuku; }
        public void RequestPermission() { Calls.Add("permission"); }
        public void BindService() { Calls.Add("bind"); }
        public void UnbindService() { Calls.Add("unbind"); }
        public string ServiceState() { return Service; }
        public void StartRender() { Calls.Add("render"); }
        public void UpdateRender() { }
        public void StopRender() { Calls.Add("stoprender"); }
        public bool GlReady { get { return Gl; } }
        public string GlError { get { return "fake gl"; } }
        public int FramesDrawn { get { return Frames; } }
        public Texture Picture { get { return null; } }
        public void BeginCreateDisplay(int w, int h, int dpi) { Calls.Add("display " + w + "x" + h + "/" + dpi); }
        public void BeginStartApp(string csv) { Calls.Add("app"); }
        public void BeginTouch(int action, float x, float y) { Calls.Add("touch " + action); }
        public void BeginKey(int keyCode) { Calls.Add("key " + keyCode); }
        public void ReleaseDisplay() { Calls.Add("release"); }
        public string PollResult() { return Results.Count > 0 ? Results.Dequeue() : string.Empty; }
        public string ServiceInfo() { return string.Empty; }
    }

    public class TrialFlowTests
    {
        [Test]
        public void HappyPathWalksAllSteps()
        {
            var host = new FakeHost();
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            Assert.AreEqual(StepState.Ok, flow.Steps.StateOf(3));
            Assert.Contains("render", host.Calls);
            Assert.Contains("bind", host.Calls);
            Assert.AreEqual(StepState.Wait, flow.Steps.StateOf(4));

            host.Service = "connected";
            flow.Tick(0.1f);
            CollectionAssert.DoesNotContain(host.Calls, "display 1280x800/213"); // the picture surface is not ready yet
            host.Gl = true;
            flow.Tick(0.2f);
            Assert.Contains("display 1280x800/213", host.Calls);

            host.Results.Enqueue("4:ok:display 7");
            flow.Tick(0.3f);
            Assert.AreEqual(StepState.Ok, flow.Steps.StateOf(4));
            flow.Tick(0.4f);
            Assert.Contains("app", host.Calls);
            host.Results.Enqueue("5:ok:com.android.settings");
            flow.Tick(0.5f);
            Assert.AreEqual(StepState.Ok, flow.Steps.StateOf(5));
            Assert.AreEqual(StepState.Wait, flow.Steps.StateOf(6));
            host.Frames = 3;
            flow.Tick(0.6f);
            Assert.AreEqual(StepState.Ok, flow.Steps.StateOf(6));
            host.Results.Enqueue("7:ok:touch 1");
            flow.Tick(0.7f);
            Assert.IsTrue(flow.Steps.AllOk);
        }

        [Test]
        public void ShizukuMissingStopsAtStepOneAndTouchesNothing()
        {
            var host = new FakeHost { Shizuku = "installed=0;running=0;permission=-1" };
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(1));
            CollectionAssert.DoesNotContain(host.Calls, "bind");
            CollectionAssert.DoesNotContain(host.Calls, "render");
            CollectionAssert.DoesNotContain(host.Calls, "permission");
        }

        [Test]
        public void PermissionIsAskedOnceAndOnlyAfterStart()
        {
            var host = new FakeHost { Shizuku = "installed=1;running=1;permission=0;forever=0;version=13;uid=2000" };
            var flow = new TrialFlow(host, null);
            flow.Tick(0f);
            Assert.IsEmpty(host.Calls); // not started: nothing happens
            flow.Start(0f);
            flow.Tick(0f);
            flow.Tick(2f);
            Assert.AreEqual(1, host.Calls.FindAll(c => c == "permission").Count);
            Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(3));
            flow.AskAgain();
            Assert.AreEqual(2, host.Calls.FindAll(c => c == "permission").Count);
        }

        [Test]
        public void ForeverDeniedIsNotAskedAgain()
        {
            var host = new FakeHost { Shizuku = "installed=1;running=1;permission=0;forever=1;version=13;uid=2000" };
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            CollectionAssert.DoesNotContain(host.Calls, "permission");
        }

        [Test]
        public void ServiceLostBeforeConnectingFailsStepFourWithAReason()
        {
            var host = new FakeHost();
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            host.Service = "lost";
            flow.Tick(0.1f);
            Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(4));
            StringAssert.Contains("did not start", flow.Steps.TextOf(4));
        }

        [Test]
        public void ServiceThatNeverAnswersTimesOut()
        {
            var host = new FakeHost();
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            host.Service = "binding";
            flow.Tick(TrialFlow.ServiceTimeoutSeconds + 1f);
            Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(4));
        }

        [Test]
        public void NoPictureAfterTheAppStartedFailsStepSixNotFive()
        {
            var host = new FakeHost { Service = "connected", Gl = true };
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Tick(0f);
            flow.Tick(0.1f);
            host.Results.Enqueue("4:ok:d");
            flow.Tick(0.2f);
            flow.Tick(0.3f);
            host.Results.Enqueue("5:ok:com.android.settings");
            flow.Tick(0.4f);
            flow.Tick(0.3f + TrialFlow.AppTimeoutSeconds + TrialFlow.PictureTimeoutSeconds + 1f);
            Assert.AreEqual(StepState.Ok, flow.Steps.StateOf(5));
            Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(6));
        }

        [Test]
        public void ShellSideFailureTextReachesThePanelAndTheLog()
        {
            string path = Path.Combine(Path.GetTempPath(), "diyvr-trial-test-" + System.Guid.NewGuid().ToString("N") + ".log");
            try
            {
                var host = new FakeHost { Service = "connected", Gl = true };
                var flow = new TrialFlow(host, new TrialLog(path));
                flow.Start(0f);
                flow.Tick(0f);
                flow.Tick(0.1f);
                host.Results.Enqueue("4:fail:full flags: SecurityException: nope; basic flags: SecurityException: nope");
                flow.Tick(0.2f);
                Assert.AreEqual(StepState.Fail, flow.Steps.StateOf(4));
                string log = File.ReadAllText(path);
                StringAssert.Contains("step 4 fail: full flags: SecurityException", log);
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void StopReleasesEverythingOnce()
        {
            var host = new FakeHost();
            var flow = new TrialFlow(host, null);
            flow.Start(0f);
            flow.Stop();
            flow.Stop();
            Assert.AreEqual(1, host.Calls.FindAll(c => c == "release").Count);
            Assert.Contains("unbind", host.Calls);
            Assert.Contains("stoprender", host.Calls);
        }
    }

    public class SmallPartsTests
    {
        [Test]
        public void AppListStartsWithSettingsAndIsCommaSeparated()
        {
            string csv = AppChoice.Csv();
            StringAssert.StartsWith("com.android.settings,", csv);
            Assert.AreEqual(AppChoice.Packages.Length, csv.Split(',').Length);
            StringAssert.DoesNotContain(" ", csv);
        }

        [Test]
        public void LogRestartsWhenItGetsTooBigAndNeverThrows()
        {
            string path = Path.Combine(Path.GetTempPath(), "diyvr-trial-size-" + System.Guid.NewGuid().ToString("N") + ".log");
            try
            {
                var log = new TrialLog(path);
                string big = new string('x', 1000);
                for (int i = 0; i < 100; i++) log.Write(big);
                Assert.Less(new FileInfo(path).Length, TrialLog.MaxBytes + 2000);
                new TrialLog(Path.Combine(path, "no", "such", "folder", "x.log")).Write("still fine");
                new TrialLog(null).Write("still fine");
            }
            finally { if (File.Exists(path)) File.Delete(path); }
        }

        [Test]
        public void TrialSceneBuildsWithAFakeHost()
        {
            var host = new FakeHost { Shizuku = "installed=0;running=0;permission=-1" };
            AppWindowTrial trial = AppWindowTrial.Create(host, null);
            try
            {
                Assert.IsNotNull(trial);
                Assert.IsNotNull(trial.transform.Find("Window"));
                Assert.IsNotNull(trial.transform.Find("Back"));
                Assert.IsNotNull(trial.transform.Find("Close"));
                Assert.IsTrue(trial.Flow.Running);
                var window = trial.transform.Find("Window");
                Assert.AreEqual(WindowSpec.PanelWidthMetres, window.localScale.x, 0.001f);
            }
            finally { Object.DestroyImmediate(trial.gameObject); }
            // OnDestroy does not run in EditMode, so stop the flow the way OnDestroy does.
            trial.Flow.Stop();
            Assert.IsTrue(host.Calls.Contains("release"));
        }

        [Test]
        public void TileIsRegisteredAndSaysNeedsShizukuWithoutIt()
        {
            AppWindowsApi.UseHost(new FakeHost { Shizuku = "installed=0;running=0;permission=-1" });
            try
            {
                AppWindowsBootstrap.Register();
                var tile = DiyVr.Home.HomeMenu.Find(AppWindowsBootstrap.TileId);
                Assert.IsNotNull(tile);
                Assert.AreEqual("Phone app window (trial)", tile.Title);
                Assert.AreEqual(DiyVr.Home.HomeMenu.GroupApps, tile.Group);
                Assert.AreEqual("needs Shizuku", tile.StatusText());
            }
            finally { DiyVr.Home.HomeMenu.Unregister(AppWindowsBootstrap.TileId); DiyVr.Home.HomeMenu.Unregister(AppWindowsBootstrap.AppsTileId); AppWindowsApi.UseHost(null); }
        }

        [Test]
        public void StatusWithoutShizukuSaysNeedsShizuku()
        {
            AppWindowsApi.UseHost(new FakeHost { Shizuku = "installed=0;running=0;permission=-1" });
            try
            {
                Assert.AreEqual("needs Shizuku", AppWindowsApi.Status);
                Assert.IsFalse(AppWindowsApi.IsOn);
            }
            finally { AppWindowsApi.UseHost(null); }
        }
    }
}
