using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Keyboard
{
    /// <summary>A key and where it sits on the panel (metres from the panel centre, x right, y up).</summary>
    public struct PlacedKey
    {
        public KeyDef Def;
        public int Row;
        public Rect Rect;
    }

    /// <summary>
    /// Sizes and placement. Pure. The panel is 1.6 m from the eyes, its centre 21 degrees below eye level, turned to face
    /// them, so a key is about 3.7 degrees wide and the lowest one stays above 40 degrees down.
    /// </summary>
    public static class KeyboardGeometry
    {
        public const float Distance = 1.6f;
        public const float CentreDropDegrees = 21f;
        public const float KeySize = 0.105f;
        public const float Gap = 0.012f;
        public const float Pitch = KeySize + Gap;
        public const float TitleHeight = 0.07f;
        public const float Padding = 0.03f;
        public const int RowCount = 6;

        public const float Width = KeyboardLayouts.WidthUnits * Pitch - Gap + Padding * 2f;
        public const float Height = RowCount * Pitch - Gap + TitleHeight + Padding * 2f;

        public static float TitleY { get { return Height * 0.5f - Padding - TitleHeight * 0.5f; } }

        public static float RowY(int row)
        {
            return Height * 0.5f - Padding - TitleHeight - KeySize * 0.5f - row * Pitch;
        }

        /// <summary>Rows are centred; row 0 is pushed to the right because the text field fills the rest of it.</summary>
        public static List<PlacedKey> Place(List<KeyDef[]> rows)
        {
            var keys = new List<PlacedKey>();
            float right = (KeyboardLayouts.WidthUnits * Pitch - Gap) * 0.5f;
            for (int r = 0; r < rows.Count; r++)
            {
                float units = 0f;
                for (int i = 0; i < rows[r].Length; i++) units += rows[r][i].Units;
                float x = r == 0 ? right - units * Pitch + Gap : -(units * Pitch - Gap) * 0.5f;
                for (int i = 0; i < rows[r].Length; i++)
                {
                    float w = rows[r][i].Units * Pitch - Gap;
                    keys.Add(new PlacedKey { Def = rows[r][i], Row = r, Rect = new Rect(x, RowY(r) - KeySize * 0.5f, w, KeySize) });
                    x += rows[r][i].Units * Pitch;
                }
            }
            return keys;
        }

        /// <summary>The text field: the part of row 0 left of its keys.</summary>
        public static Rect Field(List<PlacedKey> keys)
        {
            float left = -(KeyboardLayouts.WidthUnits * Pitch - Gap) * 0.5f;
            float end = -left;
            for (int i = 0; i < keys.Count; i++)
                if (keys[i].Row == 0 && keys[i].Rect.xMin - Gap < end) end = keys[i].Rect.xMin - Gap;
            return new Rect(left, RowY(0) - KeySize * 0.5f, end - left, KeySize);
        }

        /// <summary>Pose of the panel for a head at <paramref name="eye"/> looking roughly along <paramref name="forward"/>.</summary>
        public static void Pose(Vector3 eye, Vector3 forward, out Vector3 position, out Quaternion rotation)
        {
            var flat = new Vector3(forward.x, 0f, forward.z);
            flat = flat.sqrMagnitude < 1e-6f ? Vector3.forward : flat.normalized;
            float a = CentreDropDegrees * Mathf.Deg2Rad;
            Vector3 dir = flat * Mathf.Cos(a) + Vector3.down * Mathf.Sin(a);
            position = eye + dir * Distance;
            rotation = Quaternion.LookRotation(dir, Vector3.up);
        }
    }
}
