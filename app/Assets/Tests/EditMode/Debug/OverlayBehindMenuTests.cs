using DiyVr.Diagnostics;
using NUnit.Framework;

namespace DiyVr.Tests
{
    public class OverlayBehindMenuTests
    {
        [Test]
        public void TheDebugText_HidesOnlyWhileTheHomeMenuIsOpen() // 1.26
        {
            Assert.IsFalse(DebugOverlay.PanelShown(true, true));
            Assert.IsTrue(DebugOverlay.PanelShown(true, false));
            Assert.IsFalse(DebugOverlay.PanelShown(false, false));
        }
    }
}
