using DiyVr.Eyes;
using NUnit.Framework;
using Is = UnityEngine.TestTools.Constraints.Is;
using UnityEngine.TestTools.Constraints;

namespace DiyVr.Tests
{
    public class EyeAllocationTests
    {
        [Test]
        public void APictureMakesNoGarbage()
        {
            var eye = new SyntheticEye();
            var channel = new EyeChannel();
            var gray = new byte[320 * 240];
            eye.Render(2, 2, 1, gray, 320);
            var frame = EyeTestRig.Frame(gray, 320, 240);
            channel.Process(frame, 0);
            channel.Process(frame, 0);
            Assert.That(() =>
            {
                eye.Render(2, 2, 1, gray, 320);
                channel.Process(frame, 0);      // follows from the last picture
                channel.Finder.Reset();
                channel.Process(frame, 0);      // full search
            }, Is.Not.AllocatingGCMemory());
        }
    }
}
