using DiyVr.Room;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>
    /// Default places of the panels: ahead-left and ahead-right, above the row of app windows (their slots are at 0 and
    /// 46 degrees to each side, up to about 15 degrees above the eyes), tilted to face the head. A panel's position is its
    /// top centre, as UiPanel uses it.
    /// </summary>
    public static class HomeSpacePlacement
    {
        public const float Distance = 1.9f;
        public const float Scale = 0.75f;
        public const float InfoYaw = -23f;
        public const float NotificationYaw = 23f;
        /// <summary>The panel's lower edge sits this far above eye level.</summary>
        public const float BottomElevation = 16f;
        public const float MaxMovePitch = 45f;

        /// <summary>World pose (top centre) of a panel of <paramref name="height"/> metres (after scaling).</summary>
        public static void Default(RoomPose anchor, float yawOffset, float height, out Vector3 position, out float yaw, out float pitch)
        {
            yaw = anchor.YawDegrees + yawOffset;
            float elevation = BottomElevation + Mathf.Atan(height * 0.5f / Distance) * Mathf.Rad2Deg;
            pitch = -elevation; // negative x rotation tilts the far side up, so the face looks down at the head
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 centre = anchor.Origin + rotation * Vector3.forward * Distance;
            position = centre + rotation * Vector3.up * (height * 0.5f);
        }

        /// <summary>
        /// While a panel is moved, the point <paramref name="grip"/> (its Move button, local to the top centre, already
        /// scaled) stays where the head looks.
        /// </summary>
        public static void Follow(Vector3 head, Vector3 forward, float distance, Vector3 grip, out Vector3 position, out float yaw, out float pitch)
        {
            Vector3 f = forward.normalized;
            yaw = f.x * f.x + f.z * f.z < 1e-6f ? 0f : Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg, -MaxMovePitch, MaxMovePitch);
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            position = head + rotation * Vector3.forward * distance - rotation * grip;
        }
    }
}
