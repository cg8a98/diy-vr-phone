using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.PcVr
{
    /// <summary>A pose in ALVR's (OpenXR) space: right-handed, +x right, +y up, -z forward, metres.</summary>
    public struct AlvrPoseData
    {
        public Quaternion Rotation;
        public Vector3 Position;
    }

    /// <summary>Field of view in radians as ALVR wants it: left and down negative, right and up positive.</summary>
    public struct AlvrFovData
    {
        public float Left, Right, Up, Down;
    }

    /// <summary>
    /// Pure maths for the head pose we send to the PC. Unity is left-handed (+z forward); ALVR/SteamVR is right-handed (-z forward).
    /// Mirroring z maps a position (x,y,z) to (x,y,-z) and a rotation (x,y,z,w) to (-x,-y,z,w).
    /// </summary>
    public static class PcVrPoseMath
    {
        /// <summary>Sensible eye height for a game that starts "standing": the head's start height is reported as this.</summary>
        public const float DefaultEyeHeightMetres = 1.6f;
        public const float MinIpd = 0.050f, MaxIpd = 0.080f;

        public static Vector3 ToAlvrPosition(Vector3 unity) { return new Vector3(unity.x, unity.y, -unity.z); }

        public static Quaternion ToAlvrRotation(Quaternion unity) { return new Quaternion(-unity.x, -unity.y, unity.z, unity.w); }

        /// <summary>Where the game's "front and centre" is: the head position and heading when streaming starts.</summary>
        public struct Origin
        {
            public Vector3 Position;
            public float YawDegrees;
            public float EyeHeight;

            public static Origin FromHead(Vector3 unityPosition, Quaternion unityRotation, float eyeHeight)
            {
                Vector3 fwd = unityRotation * Vector3.forward;
                fwd.y = 0f;
                float yaw = fwd.sqrMagnitude < 1e-6f ? 0f : Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                return new Origin { Position = unityPosition, YawDegrees = yaw, EyeHeight = eyeHeight };
            }
        }

        /// <summary>
        /// Head pose for the PC: relative to the start spot and heading (so the game starts in front of you), height replaced by
        /// start-height-is-eye-height, then converted to ALVR's handedness.
        /// </summary>
        public static AlvrPoseData HeadToAlvr(Vector3 unityPosition, Quaternion unityRotation, Origin origin)
        {
            Quaternion undoYaw = Quaternion.Euler(0f, -origin.YawDegrees, 0f);
            Vector3 rel = unityPosition - origin.Position;
            Vector3 local = undoYaw * new Vector3(rel.x, 0f, rel.z);
            local.y = rel.y + origin.EyeHeight;
            return new AlvrPoseData
            {
                Position = ToAlvrPosition(local),
                Rotation = ToAlvrRotation(undoYaw * unityRotation)
            };
        }

        /// <summary>Eye pose relative to the head: sideways by half the eye spacing, no rotation.</summary>
        public static AlvrPoseData EyeOffset(EyeSide side, float ipdMetres)
        {
            float ipd = Mathf.Clamp(ipdMetres, MinIpd, MaxIpd);
            float x = side == EyeSide.Left ? -ipd * 0.5f : ipd * 0.5f;
            return new AlvrPoseData { Position = new Vector3(x, 0f, 0f), Rotation = Quaternion.identity };
        }

        /// <summary>Field of view of one eye from our stereo rig's geometry.</summary>
        public static AlvrFovData FovFromEye(EyeGeometry g)
        {
            return new AlvrFovData
            {
                Left = -(float)g.FovLeftDeg * Mathf.Deg2Rad,
                Right = (float)g.FovRightDeg * Mathf.Deg2Rad,
                Up = (float)g.FovUpDeg * Mathf.Deg2Rad,
                Down = -(float)g.FovDownDeg * Mathf.Deg2Rad
            };
        }
    }
}
