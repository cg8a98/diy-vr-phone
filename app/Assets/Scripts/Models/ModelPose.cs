using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DiyVr.Models
{
    /// <summary>The unit a STL file's numbers are in (the file does not say).</summary>
    public enum StlUnit { Millimetre, Centimetre, Inch, Metre }

    /// <summary>Units, display scale and the size text. Pure.</summary>
    public static class ModelUnits
    {
        public static readonly string[] UnitLabels = { "mm", "cm", "inch", "m" };
        private static readonly float[] Metres = { 0.001f, 0.01f, 0.0254f, 1f };

        public static readonly float[] Ratios = { 0.5f, 1f, 2f, 5f };
        public static readonly string[] RatioLabels = { "1:2", "1:1", "2:1", "5:1" };
        public const int RealSize = 1;

        public static float MetresPer(StlUnit unit) { return Metres[(int)unit]; }

        /// <summary>"142 x 78 x 60 mm": width, depth, height, as the part stands. Always the REAL size.</summary>
        public static string SizeText(Vector3 metres)
        {
            return Mm(metres.x) + " x " + Mm(metres.z) + " x " + Mm(metres.y) + " mm";
        }

        private static string Mm(float metres)
        {
            float mm = metres * 1000f;
            return mm.ToString(mm < 9.95f ? "0.0" : "0", CultureInfo.InvariantCulture);
        }

        /// <summary>Empty at 1:1.</summary>
        public static string ScaleNote(int ratio)
        {
            return ratio == RealSize ? string.Empty : "NOT real size (" + RatioLabels[ratio] + ")";
        }
    }

    /// <summary>Where the part stands and how it is turned. The part's root sits at the middle of its underside. Pure.</summary>
    public static class ModelPose
    {
        public const float Distance = 1f, NearGap = 0.6f, MinBelowEye = 0.4f, TopBelowEye = 0.15f;
        public const float MinMoveDistance = 0.25f, MaxMoveDistance = 5f, MaxMovePitch = 75f;
        public const float TurnDegrees = 15f;

        /// <summary>
        /// How the loaded mesh is rotated before "Turn". glTF's front faces away after loading, so it gets half a turn.
        /// One tip is a quarter turn backwards, which also stands up a part drawn with Y up (the SolidWorks habit).
        /// </summary>
        public static Quaternion Orientation(int tipSteps, bool gltf)
        {
            Quaternion front = gltf ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            return Quaternion.Euler(-90f * (((tipSteps % 4) + 4) % 4), 0f, 0f) * front;
        }

        /// <summary>The box around a box of this size after rotating it.</summary>
        public static Vector3 RotatedSize(Vector3 size, Quaternion rotation)
        {
            Vector3 x = rotation * new Vector3(size.x, 0f, 0f);
            Vector3 y = rotation * new Vector3(0f, size.y, 0f);
            Vector3 z = rotation * new Vector3(0f, 0f, size.z);
            return new Vector3(Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                               Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                               Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
        }

        /// <summary>Local position of the mesh under the root, so that it stands on the root, centred over it.</summary>
        public static Vector3 ContentOffset(Vector3 meshCentre, float scale, Quaternion rotation, float standingHeight)
        {
            return -(rotation * (meshCentre * scale)) + new Vector3(0f, standingHeight * 0.5f, 0f);
        }

        public static float Yaw(Vector3 forward) { return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg; }

        public static float Pitch(Vector3 forward) { return Mathf.Asin(Mathf.Clamp(forward.normalized.y, -1f, 1f)) * Mathf.Rad2Deg; }

        /// <summary>A fresh place: about 1 m ahead (further for big parts), the whole part below the eyes.</summary>
        public static Vector3 Place(Vector3 head, Vector3 headForward, Vector3 standingSize, out float yaw)
        {
            yaw = Yaw(headForward);
            float distance = Mathf.Max(Distance, standingSize.z * 0.5f + NearGap, standingSize.x * 0.5f + NearGap);
            Vector3 p = head + Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * distance;
            p.y = head.y - Mathf.Max(MinBelowEye, standingSize.y + TopBelowEye);
            return p;
        }

        /// <summary>Where a held part goes: it keeps its angle to the head, so it does not jump when grabbed.</summary>
        public static Vector3 Follow(Vector3 head, Vector3 headForward, float distance, float yawOffset, float pitchOffset)
        {
            float yaw = Yaw(headForward) + yawOffset;
            float pitch = Mathf.Clamp(Pitch(headForward) + pitchOffset, -MaxMovePitch, MaxMovePitch);
            return head + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * Mathf.Clamp(distance, MinMoveDistance, MaxMoveDistance);
        }

        /// <summary>The highest surface below the eyes (heights of the surfaces under the part), or false when there is none.</summary>
        public static bool BestSurface(IList<float> heights, float eyeHeight, out float y)
        {
            y = float.MinValue;
            for (int i = 0; heights != null && i < heights.Count; i++)
                if (heights[i] < eyeHeight - 0.05f && heights[i] > y) y = heights[i];
            return y > float.MinValue;
        }
    }
}
