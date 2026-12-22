using DiyVr.PcVr;
using DiyVr.Stereo;
using NUnit.Framework;
using UnityEngine;

namespace DiyVr.Tests.PcVr
{
    public class PcVrPoseMathTests
    {
        private const float Eps = 1e-4f;

        private static void AssertVec(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.x, actual.x, Eps);
            Assert.AreEqual(expected.y, actual.y, Eps);
            Assert.AreEqual(expected.z, actual.z, Eps);
        }

        [Test]
        public void Position_FlipsZOnly()
        {
            AssertVec(new Vector3(1f, 2f, -3f), PcVrPoseMath.ToAlvrPosition(new Vector3(1f, 2f, 3f)));
        }

        [Test]
        public void Rotation_Identity_StaysIdentity()
        {
            Quaternion q = PcVrPoseMath.ToAlvrRotation(Quaternion.identity);
            Assert.AreEqual(1f, Mathf.Abs(Quaternion.Dot(q, Quaternion.identity)), Eps);
        }

        [Test]
        public void Rotation_TurnRight_StillTurnsRightInAlvrSpace()
        {
            // Unity: turning 90 degrees right moves "forward" (+z) to "right" (+x).
            Quaternion unity = Quaternion.Euler(0f, 90f, 0f);
            AssertVec(Vector3.right, unity * Vector3.forward);
            // ALVR: forward is -z and right is +x; the converted rotation must do the same turn.
            Quaternion alvr = PcVrPoseMath.ToAlvrRotation(unity);
            AssertVec(Vector3.right, alvr * new Vector3(0f, 0f, -1f));
        }

        [Test]
        public void Rotation_LookUp_StillLooksUpInAlvrSpace()
        {
            Quaternion unity = Quaternion.Euler(-30f, 0f, 0f); // Unity: negative x angle looks up
            Vector3 fwdUnity = unity * Vector3.forward;
            Assert.Greater(fwdUnity.y, 0.4f);
            Vector3 fwdAlvr = PcVrPoseMath.ToAlvrRotation(unity) * new Vector3(0f, 0f, -1f);
            Assert.Greater(fwdAlvr.y, 0.4f);
            AssertVec(PcVrPoseMath.ToAlvrPosition(fwdUnity), fwdAlvr);
        }

        [Test]
        public void Conversion_CommutesWithRotatingAVector()
        {
            Quaternion[] qs =
            {
                Quaternion.Euler(10f, 20f, 30f), Quaternion.Euler(-70f, 130f, 5f), Quaternion.Euler(0f, 0f, 45f), Quaternion.Euler(80f, -200f, 100f)
            };
            var v = new Vector3(0.3f, -1.2f, 2.5f);
            foreach (Quaternion q in qs)
            {
                Vector3 rotatedThenConverted = PcVrPoseMath.ToAlvrPosition(q * v);
                Vector3 convertedThenRotated = PcVrPoseMath.ToAlvrRotation(q) * PcVrPoseMath.ToAlvrPosition(v);
                AssertVec(rotatedThenConverted, convertedThenRotated);
            }
        }

        [Test]
        public void Rotation_StaysUnitLength()
        {
            Quaternion q = PcVrPoseMath.ToAlvrRotation(Quaternion.Euler(33f, 66f, 99f));
            Assert.AreEqual(1f, q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w, Eps);
        }

        [Test]
        public void Head_AtStart_IsAtOriginWithEyeHeight()
        {
            var pos = new Vector3(2f, 0.3f, -4f);
            Quaternion rot = Quaternion.Euler(0f, 40f, 0f);
            var origin = PcVrPoseMath.Origin.FromHead(pos, rot, 1.6f);
            AlvrPoseData p = PcVrPoseMath.HeadToAlvr(pos, rot, origin);
            AssertVec(new Vector3(0f, 1.6f, 0f), p.Position);
            Assert.AreEqual(1f, Mathf.Abs(Quaternion.Dot(p.Rotation, Quaternion.identity)), Eps);
        }

        [Test]
        public void Head_WalkingForward_MovesAwayAlongMinusZ()
        {
            var pos = new Vector3(2f, 0.3f, -4f);
            Quaternion rot = Quaternion.Euler(0f, 90f, 0f); // facing +x in the AR world
            var origin = PcVrPoseMath.Origin.FromHead(pos, rot, 1.6f);
            AlvrPoseData p = PcVrPoseMath.HeadToAlvr(pos + new Vector3(1f, 0f, 0f), rot, origin);
            AssertVec(new Vector3(0f, 1.6f, -1f), p.Position);
        }

        [Test]
        public void Head_StepRight_MovesPlusX_AndCrouchLowersHeight()
        {
            var pos = Vector3.zero;
            Quaternion rot = Quaternion.identity;
            var origin = PcVrPoseMath.Origin.FromHead(pos, rot, 1.6f);
            AlvrPoseData p = PcVrPoseMath.HeadToAlvr(new Vector3(0.5f, -0.4f, 0f), rot, origin);
            AssertVec(new Vector3(0.5f, 1.2f, 0f), p.Position);
        }

        [Test]
        public void Head_TurningAfterStart_IsRelativeToStartHeading()
        {
            var pos = Vector3.zero;
            var origin = PcVrPoseMath.Origin.FromHead(pos, Quaternion.Euler(0f, 90f, 0f), 1.6f);
            // Turn a further 90 degrees right: ALVR must see a 90 degree right turn (forward -z becomes +x).
            AlvrPoseData p = PcVrPoseMath.HeadToAlvr(pos, Quaternion.Euler(0f, 180f, 0f), origin);
            AssertVec(Vector3.right, p.Rotation * new Vector3(0f, 0f, -1f));
        }

        [Test]
        public void EyeOffsets_AreHalfTheIpdEachSide()
        {
            AlvrPoseData l = PcVrPoseMath.EyeOffset(EyeSide.Left, 0.0665f);
            AlvrPoseData r = PcVrPoseMath.EyeOffset(EyeSide.Right, 0.0665f);
            Assert.AreEqual(-0.03325f, l.Position.x, 1e-6f);
            Assert.AreEqual(0.03325f, r.Position.x, 1e-6f);
            Assert.AreEqual(0.0665f, r.Position.x - l.Position.x, 1e-6f);
            Assert.AreEqual(0f, l.Position.y);
            Assert.AreEqual(0f, l.Position.z);
        }

        [Test]
        public void EyeOffsets_ClampAbsurdIpd()
        {
            Assert.AreEqual(PcVrPoseMath.MaxIpd, PcVrPoseMath.EyeOffset(EyeSide.Right, 1f).Position.x * 2f, 1e-6f);
            Assert.AreEqual(PcVrPoseMath.MinIpd, PcVrPoseMath.EyeOffset(EyeSide.Right, 0f).Position.x * 2f, 1e-6f);
        }

        [Test]
        public void Fov_FromDefaultRig_HasAlvrSignsAndMatchesGeometry()
        {
            var profile = LensProfile.CreateDefault();
            foreach (EyeSide side in new[] { EyeSide.Left, EyeSide.Right })
            {
                EyeGeometry g = StereoGeometry.ComputeEye(profile.ToParams(), side);
                AlvrFovData f = PcVrPoseMath.FovFromEye(g);
                Assert.Less(f.Left, 0f);
                Assert.Less(f.Down, 0f);
                Assert.Greater(f.Right, 0f);
                Assert.Greater(f.Up, 0f);
                Assert.AreEqual(g.FovLeftDeg, -f.Left * Mathf.Rad2Deg, 1e-3);
                Assert.AreEqual(g.FovUpDeg, f.Up * Mathf.Rad2Deg, 1e-3);
                Assert.Less(f.Right - f.Left, Mathf.PI);
            }
        }

        [Test]
        public void Fov_LeftEyeSeesMoreToTheLeft_RightEyeMoreToTheRight()
        {
            var profile = LensProfile.CreateDefault();
            AlvrFovData l = PcVrPoseMath.FovFromEye(StereoGeometry.ComputeEye(profile.ToParams(), EyeSide.Left));
            AlvrFovData r = PcVrPoseMath.FovFromEye(StereoGeometry.ComputeEye(profile.ToParams(), EyeSide.Right));
            Assert.GreaterOrEqual(-l.Left, -r.Left);
            Assert.GreaterOrEqual(r.Right, l.Right);
        }
    }
}
