using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// A <see cref="PlayArea"/> placed in the world. The area is worked out in the scan's own frame (so it never
    /// has to be recomputed when the alignment changes); this wrapper turns world points into that frame and
    /// results back. The scan's placement may only turn around the vertical axis and move (no tilt).
    /// </summary>
    public sealed class PlayAreaView
    {
        private readonly PlayArea _area;
        private Matrix4x4 _localToWorld = Matrix4x4.identity;
        private Matrix4x4 _worldToLocal = Matrix4x4.identity;
        private float _scale = 1f;
        private Vector3[] _outline = new Vector3[0];
        private readonly System.Random _rng = new System.Random();

        public PlayAreaView(PlayArea area, Matrix4x4 localToWorld)
        {
            _area = area;
            SetPlacement(localToWorld);
        }

        public PlayArea Area { get { return _area; } }
        public Matrix4x4 LocalToWorld { get { return _localToWorld; } }

        /// <summary>Moves the area (the scan was aligned again).</summary>
        public void SetPlacement(Matrix4x4 localToWorld)
        {
            _localToWorld = localToWorld;
            _worldToLocal = localToWorld.inverse;
            _scale = Mathf.Max(1e-6f, localToWorld.MultiplyVector(Vector3.right).magnitude);
            Vector2[] src = _area.Outline;
            if (_outline.Length != src.Length) _outline = new Vector3[src.Length];
            for (int i = 0; i < src.Length; i++) _outline[i] = _localToWorld.MultiplyPoint3x4(new Vector3(src[i].x, _area.FloorY, src[i].y));
        }

        /// <summary>A world point in the area's own frame.</summary>
        public Vector3 WorldToLocal(Vector3 world) { return _worldToLocal.MultiplyPoint3x4(world); }

        /// <summary>Floor height in world coordinates.</summary>
        public float FloorY { get { return _localToWorld.MultiplyPoint3x4(new Vector3(0f, _area.FloorY, 0f)).y; } }

        /// <summary>The outer outline in world coordinates, at floor height, counter-clockwise seen from above.</summary>
        public Vector3[] Outline { get { return _outline; } }

        /// <summary>True if the spot under this world point is walkable floor at least <paramref name="margin"/> metres from anything blocked (height is ignored).</summary>
        public bool IsFree(Vector3 world, float margin = 0f)
        {
            Vector3 p = _worldToLocal.MultiplyPoint3x4(world);
            return _area.IsFree(p.x, p.z, margin / _scale);
        }

        /// <summary>Horizontal distance to the nearest boundary in metres, and the horizontal unit direction towards it. Returns true if the point is on free floor.</summary>
        public bool Nearest(Vector3 world, out float distance, out Vector3 direction)
        {
            Vector3 p = _worldToLocal.MultiplyPoint3x4(world);
            Vector2 dir;
            bool inside = _area.Nearest(p.x, p.z, out distance, out dir);
            distance *= _scale;
            Vector3 d = _localToWorld.MultiplyVector(new Vector3(dir.x, 0f, dir.y));
            d.y = 0f;
            direction = d.sqrMagnitude > 1e-12f ? d.normalized : Vector3.zero;
            return inside;
        }

        /// <summary>A random spot on free floor (at floor height), at least <paramref name="margin"/> metres from anything blocked.</summary>
        public bool RandomFreePoint(out Vector3 world, float margin = 0f)
        {
            Vector2 p;
            if (!_area.RandomFreePoint(_rng, margin / _scale, out p))
            {
                world = Vector3.zero;
                return false;
            }
            world = _localToWorld.MultiplyPoint3x4(new Vector3(p.x, _area.FloorY, p.y));
            return true;
        }
    }
}
