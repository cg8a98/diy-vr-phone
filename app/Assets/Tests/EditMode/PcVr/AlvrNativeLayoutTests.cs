using System.Runtime.InteropServices;
using DiyVr.PcVr;
using NUnit.Framework;

namespace DiyVr.Tests.PcVr
{
    /// <summary>
    /// The C structs of alvr_client_core.h (ALVR v20.14.1) as plain C sizes and offsets. A change here means the P/Invoke
    /// structs no longer match the library and the app would send garbage or crash. The workflow checks the header's field names.
    /// </summary>
    public class AlvrNativeLayoutTests
    {
        private static int Off<T>(string field) { return (int)Marshal.OffsetOf(typeof(T), field); }

        [Test]
        public void SmallStructs()
        {
            Assert.AreEqual(16, Marshal.SizeOf(typeof(AlvrQuat)));
            Assert.AreEqual(28, Marshal.SizeOf(typeof(AlvrPose)));
            Assert.AreEqual(16, Marshal.SizeOf(typeof(AlvrFov)));
            Assert.AreEqual(44, Marshal.SizeOf(typeof(AlvrViewParams)));
            Assert.AreEqual(28, Off<AlvrViewParams>("fov"));
        }

        [Test]
        public void DeviceMotion()
        {
            Assert.AreEqual(64, Marshal.SizeOf(typeof(AlvrDeviceMotion)));
            Assert.AreEqual(8, Off<AlvrDeviceMotion>("pose"));
            Assert.AreEqual(36, Off<AlvrDeviceMotion>("lvx"));
            Assert.AreEqual(48, Off<AlvrDeviceMotion>("avx"));
        }

        [Test]
        public void Capabilities()
        {
            Assert.AreEqual(40, Marshal.SizeOf(typeof(AlvrClientCapabilities)));
            Assert.AreEqual(8, Off<AlvrClientCapabilities>("refreshRates"));
            Assert.AreEqual(16, Off<AlvrClientCapabilities>("refreshRatesCount"));
            Assert.AreEqual(24, Off<AlvrClientCapabilities>("foveatedEncoding"));
            Assert.AreEqual(32, Off<AlvrClientCapabilities>("preferredEncodingGamma"));
            Assert.AreEqual(36, Off<AlvrClientCapabilities>("preferHdr"));
        }

        [Test]
        public void EventUnion()
        {
            Assert.AreEqual(1, Off<AlvrEvent>("codec"));
            Assert.AreEqual(20, Off<AlvrEvent>("foveated"));
            Assert.AreEqual(32, Marshal.SizeOf(typeof(AlvrVideoFrameData)));
            Assert.AreEqual(8, Off<AlvrVideoFrameData>("timestampNs"));
            Assert.AreEqual(24, Off<AlvrVideoFrameData>("size"));
            Assert.AreEqual(64, Marshal.SizeOf(typeof(AlvrEvent)));
            Assert.AreEqual(0, Off<AlvrEvent>("tag"));
            Assert.AreEqual(4, Off<AlvrEvent>("viewWidth"));
            Assert.AreEqual(8, Off<AlvrEvent>("viewHeight"));
            Assert.AreEqual(12, Off<AlvrEvent>("refreshRateHint"));
            Assert.AreEqual(0, AlvrEvent.HudMessageUpdated);
            Assert.AreEqual(1, AlvrEvent.StreamingStarted);
            Assert.AreEqual(2, AlvrEvent.StreamingStopped);
        }

        [Test]
        public void NothingNativeIsCalledOffAndroid()
        {
            Assert.IsFalse(AlvrNative.Probe());
            Assert.IsFalse(AlvrNative.Start(64, 64, 60f));
            Assert.IsFalse(AlvrNative.IsStarted);
            AlvrEvent e;
            Assert.IsFalse(AlvrNative.PollEvent(out e));
            Assert.DoesNotThrow(() => AlvrNative.Stop());
            Assert.DoesNotThrow(() => AlvrNative.SendTracking(0, new AlvrDeviceMotion[1], 1));
        }
    }
}
