using System.Collections.Generic;
using DiyVr.Eyes;
using DiyVr.Eyes.Cameras;
using NUnit.Framework;

namespace DiyVr.Tests.EyeCameras
{
    public class EyeCameraTests
    {
        const string S = "\u001f";
        const string A = "/dev/bus/usb/001/004", B = "/dev/bus/usb/001/005", C = "/dev/bus/usb/001/006";
        const string Formats = "7:640:480:30;7:320:240:60,30;5:320:240:30";

        sealed class Fake : IUsbCameraDriver
        {
            public readonly List<string> Calls = new List<string>();
            public void Open(string name) => Calls.Add("open " + name);
            public void Stream(string name, int slot, StreamMode mode) => Calls.Add($"stream {name} {slot} {mode}");
            public void Close(int slot) => Calls.Add("close " + slot);
        }

        Fake driver;
        EyeCameraController controller;

        [SetUp]
        public void SetUp()
        {
            driver = new Fake();
            controller = new EyeCameraController(driver, new SideMemory());
        }

        void Send(string kind, string name, string detail, double time = 0) => controller.Handle(kind + S + name + S + detail, time);

        void Devices(params string[] names)
        {
            var list = "";
            foreach (var n in names) list += n + "|abc:1|;";
            Send("devices", "", list);
        }

        void BringUp(string name, int slot)
        {
            Send("opened", name, S + Formats);
            Send("started", name, slot.ToString());
            controller.Frame(slot);
        }

        [Test]
        public void ParsesAndRanksFormats()
        {
            var ranked = FormatChooser.Rank(FormatChooser.Parse("7:1920:1080:30;5:640:480:30;7:640:480:120,60;7:320:240:60;5:160:120:60;junk;9:1:1:1"));
            Assert.AreEqual("MJPEG 320x240 60 fps", ranked[0].ToString());
            Assert.AreEqual("MJPEG 640x480 60 fps", ranked[1].ToString());
            Assert.AreEqual("YUYV 640x480 30 fps", ranked[2].ToString());
            Assert.AreEqual("YUYV 160x120 60 fps", ranked[3].ToString());
            Assert.AreEqual(1920, ranked[4].Width);
            Assert.AreEqual(5, ranked.Count);
            Assert.AreEqual(0, FormatChooser.Parse(null).Count);
        }

        [Test]
        public void FasterModesAreTheFallback()
        {
            var ranked = FormatChooser.Rank(FormatChooser.Parse("7:640:480:120,100;7:320:240:120;5:1280:800:10"));
            Assert.AreEqual("YUYV 1280x800 10 fps", ranked[0].ToString());
            Assert.AreEqual("MJPEG 640x480 100 fps", ranked[1].ToString());
            Assert.AreEqual("MJPEG 320x240 120 fps", ranked[2].ToString());
            Assert.AreEqual(3, ranked.Count);
        }

        [Test]
        public void NoCameraMeansNothingIsAsked()
        {
            Devices();
            controller.Tick(100);
            Assert.AreEqual(0, driver.Calls.Count);
            Assert.AreEqual("No eye cameras found", controller.Status);
            Assert.AreEqual(-1, controller.SlotOf(EyeSide.Left));
        }

        [Test]
        public void TwoCamerasAreAskedOneAtATime()
        {
            Devices(B, A);
            CollectionAssert.AreEqual(new[] { "open " + A }, driver.Calls);
            Assert.IsTrue(controller.Asking);
            BringUp(A, 0);
            Assert.AreEqual("open " + B, driver.Calls[2]);
            BringUp(B, 1);
            Assert.AreEqual("Two eye cameras on", controller.Status);
            Assert.AreEqual(0, controller.SlotOf(EyeSide.Left));
            Assert.AreEqual(1, controller.SlotOf(EyeSide.Right));
            controller.Swap();
            Assert.AreEqual(1, controller.SlotOf(EyeSide.Left));
            Assert.AreEqual(0, controller.SlotOf(EyeSide.Right));
        }

        [Test]
        public void UnplugAndReplugKeepsWorking()
        {
            Devices(A, B);
            BringUp(A, 0);
            BringUp(B, 1);
            Devices(B);
            Assert.AreEqual(1, controller.RunningCount);
            StringAssert.Contains("Only the", controller.Status);
            Devices(B, C);
            Assert.AreEqual("open " + C, driver.Calls[driver.Calls.Count - 1]);
            BringUp(C, 0);
            Assert.AreEqual("Two eye cameras on", controller.Status);
        }

        [Test]
        public void RefusalIsReadableAndNotAskedAgain()
        {
            Devices(A);
            Send("denied", A, "");
            Devices(A);
            Assert.AreEqual(1, driver.Calls.Count);
            StringAssert.Contains("not allowed", controller.Status);
            Assert.AreEqual("Not allowed", controller.ShortStatus);
        }

        [Test]
        public void SilentCameraTriesTheNextFormatThenGivesUp()
        {
            Devices(A);
            Send("opened", A, S + "7:320:240:60;5:320:240:30");
            Send("started", A, "0");
            controller.Tick(1);
            Assert.AreEqual(2, driver.Calls.Count);
            controller.Tick(10);
            Assert.AreEqual($"stream {A} 0 YUYV 320x240 30 fps", driver.Calls[2]);
            Send("error", A, "RuntimeException", 11);
            Assert.AreEqual("close 0", driver.Calls[3]);
            StringAssert.Contains("no picture", controller.Status);
        }

        [Test]
        public void ThirdCameraIsIgnoredAndErrorsAreShown()
        {
            Devices(A, B, C);
            BringUp(A, 0);
            BringUp(B, 1);
            StringAssert.Contains("1 more", controller.Status);
            Send("error", "", "this phone has no USB host support");
            StringAssert.Contains("USB host", controller.Status);
        }

        [Test]
        public void ShortStatusFitsAMenuTile()
        {
            Assert.LessOrEqual(controller.ShortStatus.Length, 19);
            Devices(A, B);
            Assert.LessOrEqual(controller.ShortStatus.Length, 19);
            BringUp(A, 0);
            BringUp(B, 1);
            Assert.LessOrEqual(controller.ShortStatus.Length, 19);
        }

        static CameraIdentity Cam(string name, string port = "", string serial = "") =>
            new CameraIdentity { Name = name, Model = "abc:1", Port = port, Serial = serial };

        [Test]
        public void PortIsRememberedEvenWhenTheNumbersChange()
        {
            var memory = new SideMemory();
            var first = new[] { Cam(A, "1-1.1"), Cam(B, "1-1.2") };
            memory.Swap(first);
            Assert.AreEqual(EyeSide.Right, memory.Assign(first)[0]);
            var replugged = new[] { Cam(A, "1-1.2"), Cam(B, "1-1.1") };
            Assert.AreEqual(EyeSide.Left, memory.Assign(replugged)[0]);
            Assert.AreEqual(EyeSide.Right, memory.Assign(new[] { Cam(C, "1-1.1") })[0]);
        }

        [Test]
        public void IdenticalCamerasFallBackToNumberOrderWithSwap()
        {
            var memory = new SideMemory();
            var pair = new[] { Cam(B), Cam(A) };
            Assert.AreEqual(EyeSide.Right, memory.Assign(pair)[0]);
            memory.Swap(pair);
            Assert.AreEqual(EyeSide.Left, memory.Assign(pair)[0]);
            Assert.AreEqual("", memory.leftKey);
        }

        [Test]
        public void DesktopSourceStaysOffQuietly()
        {
            var source = new UsbEyeCameraSource();
            source.Start();
            var frame = default(EyeFrame);
            Assert.IsFalse(source.Running);
            Assert.IsFalse(source.TryGetLatest(EyeSide.Left, 0, ref frame));
            StringAssert.Contains("phone", source.Status);
        }
    }
}
