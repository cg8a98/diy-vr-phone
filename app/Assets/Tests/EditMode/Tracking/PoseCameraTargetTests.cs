using DiyVr.Tracking;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests
{
    public class PoseCameraTargetTests
    {
        /// <summary>1.26: a camera target without depth made URP log an error every frame. The eye cameras: see Thermal.</summary>
        [Test]
        public void ThePoseCamerasTarget_HasADepthBuffer()
        {
            RenderTexture rt = HeadPoseDriver.CreatePoseTarget();
            try { Assert.Greater(rt.depth, 0); }
            finally { Object.DestroyImmediate(rt); }
        }
    }
}
