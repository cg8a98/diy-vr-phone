using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>Pure maths for where a world-fixed panel goes.</summary>
    public static class UiPlacement
    {
        /// <summary>Panel centre sits this far below eye level.</summary>
        public const float DropBelowEye = 0.1f;

        /// <summary>The head's forward direction with the pitch removed (so the panel stands upright). World forward when looking straight up/down.</summary>
        public static Vector3 FlatForward(Vector3 headForward)
        {
            var f = new Vector3(headForward.x, 0f, headForward.z);
            return f.sqrMagnitude < 1e-6f ? Vector3.forward : f.normalized;
        }

        /// <summary>Position of a panel placed <paramref name="distance"/> in front of the head, slightly below eye level.</summary>
        public static Vector3 Position(Vector3 headPos, Vector3 headForward, float distance)
        {
            return headPos + FlatForward(headForward) * distance + Vector3.down * DropBelowEye;
        }

        /// <summary>Rotation of a panel so that the viewer in front of it can read it (its +Z points away from the viewer).</summary>
        public static Quaternion Rotation(Vector3 headForward)
        {
            return Quaternion.LookRotation(FlatForward(headForward), Vector3.up);
        }
    }
}
