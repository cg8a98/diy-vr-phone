using System;
using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>
    /// Turns an eye direction into a pointer that is comfortable on buttons: stays on a target through small jitter,
    /// snaps to the nearest target within the calibration error, holds through blinks and fades back to the head when
    /// the eyes are lost. Works in world directions. No garbage.
    /// </summary>
    public sealed class GazeAssist
    {
        public const float FadeSeconds = 0.25f, MinConfidence = 0.35f;

        float weight;
        Vector3 held;
        object target;

        /// <summary>0 = the head points, 1 = the eyes point.</summary>
        public float Weight => weight;

        public void Reset()
        {
            weight = 0;
            target = null;
        }

        /// <param name="probe">The target a ray in this world direction would hit, or null.</param>
        public Vector3 Direction(Vector3 headForward, bool usable, bool holding, Vector3 eyes, float errorDegrees,
            float deltaTime, Func<Vector3, object> probe)
        {
            // A blink may keep an eye pointer, but never starts one.
            if (usable && holding && weight <= 0) usable = false;
            if (usable && !holding) Follow(eyes.normalized, errorDegrees, probe);
            weight = Mathf.MoveTowards(weight, usable ? 1 : 0, deltaTime / FadeSeconds);
            if (weight <= 0) { target = null; return headForward; }
            return Vector3.Slerp(headForward, held, Mathf.SmoothStep(0, 1, weight));
        }

        void Follow(Vector3 raw, float errorDegrees, Func<Vector3, object> probe)
        {
            float stick = Mathf.Clamp(errorDegrees, 1f, 3f);
            if (target != null && Vector3.Angle(raw, held) < stick && ReferenceEquals(probe(held), target)) return;
            held = raw;
            target = probe(raw);
            if (target != null) return;
            float reach = Mathf.Clamp(errorDegrees, 1f, 4f);
            var aim = Quaternion.LookRotation(raw);
            for (int ring = 1; ring <= 2; ring++)
                for (int i = 0; i < 8; i++)
                {
                    var near = aim * (Quaternion.Euler(0, 0, i * 45) * (Quaternion.Euler(-reach * ring / 2, 0, 0) * Vector3.forward));
                    var hit = probe(near);
                    if (hit == null) continue;
                    held = near;
                    target = hit;
                    return;
                }
        }

        /// <summary>Head-relative direction for angles in degrees, right and up positive.</summary>
        public static Vector3 Local(float yaw, float pitch) => Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
    }
}
