using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Keyboard
{
    public enum NavDirection { Left, Right, Up, Down }

    /// <summary>
    /// D-pad movement between keys. Pure. Left/right wrap inside the row. Up/down wrap between rows and go to the key
    /// closest to a remembered column, so passing through a short row (or the wide space bar) does not drift sideways.
    /// </summary>
    public sealed class KeyNavigator
    {
        private float _column = float.NaN;

        /// <summary>Forget the remembered column (the gaze picked a key, or the page changed).</summary>
        public void Reset() { _column = float.NaN; }

        public int Move(IReadOnlyList<PlacedKey> keys, int current, NavDirection dir)
        {
            if (keys == null || keys.Count == 0) return -1;
            if (current < 0 || current >= keys.Count)
            {
                // Nothing selected yet: start in the middle of the second letter row.
                Reset();
                return Nearest(keys, Mathf.Min(3, keys[keys.Count - 1].Row), 0f);
            }
            int row = keys[current].Row;
            if (dir == NavDirection.Left || dir == NavDirection.Right)
            {
                Reset();
                int step = dir == NavDirection.Right ? 1 : -1;
                int i = current + step;
                if (i >= 0 && i < keys.Count && keys[i].Row == row) return i;
                // Wrap: the far end of the same row.
                i = current;
                while (i - step >= 0 && i - step < keys.Count && keys[i - step].Row == row) i -= step;
                return i;
            }
            if (float.IsNaN(_column)) _column = keys[current].Rect.center.x;
            int rows = keys[keys.Count - 1].Row + 1;
            int next = (row + (dir == NavDirection.Down ? 1 : rows - 1)) % rows;
            return Nearest(keys, next, _column);
        }

        private static int Nearest(IReadOnlyList<PlacedKey> keys, int row, float x)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < keys.Count; i++)
            {
                if (keys[i].Row != row) continue;
                Rect r = keys[i].Rect;
                // Distance to the key itself (0 when the column is over it), then to its centre to break ties.
                float d = Mathf.Max(0f, Mathf.Max(r.xMin - x, x - r.xMax)) + Mathf.Abs(r.center.x - x) * 0.001f;
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            return best;
        }
    }

    /// <summary>Key repeat: true once on the press, then after a delay again and again while held. Pure.</summary>
    public struct KeyRepeat
    {
        public const float Delay = 0.5f;
        public const float Interval = 0.09f;

        private float _next;

        public void Start(float now) { _next = now + Delay; }

        public bool Tick(float now)
        {
            if (now < _next) return false;
            _next = now + Interval;
            return true;
        }
    }
}
