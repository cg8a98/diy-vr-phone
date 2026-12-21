using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Pure placement maths for the warning marker, in head space (x right, y up, z forward).</summary>
    public static class DepthWarningLayout
    {
        /// <summary>Roughly what the lenses show: a direction inside these angles gets the glow, outside gets the edge arrow.</summary>
        public const float HalfFovHorizontalDegrees = 30f;
        public const float HalfFovVerticalDegrees = 28f;
        public const float ArrowDepth = 0.8f;
        public const float ArrowEdgeX = 0.30f;
        public const float ArrowEdgeY = 0.26f;
        /// <summary>The glow spans about this fraction of its distance (about 25 degrees), so it never fills the view.</summary>
        public const float GlowWidthPerMetre = 0.45f;

        public static bool InView(Vector3 local)
        {
            if (local.z <= 0.05f) return false;
            float ax = Mathf.Atan2(Mathf.Abs(local.x), local.z) * Mathf.Rad2Deg;
            float ay = Mathf.Atan2(Mathf.Abs(local.y), local.z) * Mathf.Rad2Deg;
            return ax < HalfFovHorizontalDegrees && ay < HalfFovVerticalDegrees;
        }

        /// <summary>Where along the hazard's direction the glow floats, metres from the head. In front of the hazard, never too near to focus on.</summary>
        public static float GlowDistance(float hazardDistance)
        {
            return Mathf.Clamp(0.8f * hazardDistance, 0.35f, 0.9f);
        }

        /// <summary>Edge arrow position in head space and the rotation (degrees about z) that points an up-arrow towards the hazard.</summary>
        public static Vector3 ArrowPosition(Vector3 local, out float rotationDegrees)
        {
            float dx = local.x, dy = local.y;
            float m = Mathf.Sqrt(dx * dx + dy * dy);
            if (m < 1e-3f) { dx = 1f; dy = 0f; m = 1f; } // straight behind or in front: point right
            dx /= m; dy /= m;
            rotationDegrees = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg - 90f;
            return new Vector3(dx * ArrowEdgeX, dy * ArrowEdgeY, ArrowDepth);
        }

        /// <summary>Index into the label table: distance in tenths of a metre, clamped 0..20.</summary>
        public static int LabelIndex(float distance)
        {
            return Mathf.Clamp(Mathf.RoundToInt(distance * 10f), 0, 20);
        }
    }
}
