using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>How big the screen is, how far, how curved. Values are clamped to sensible limits.</summary>
    public sealed class ScreenSettings
    {
        public const float DefaultDistance = 3f;
        public const float DefaultWidth = 4f;
        public const float DefaultCurvature = 0.3f;
        public const float MinDistance = 1f, MaxDistance = 12f;
        public const float MinWidth = 1f, MaxWidth = 24f;

        private float _distance = DefaultDistance, _width = DefaultWidth, _curvature = DefaultCurvature;

        /// <summary>Metres from the head to the middle of the screen.</summary>
        public float Distance { get { return _distance; } set { _distance = Mathf.Clamp(value, MinDistance, MaxDistance); } }
        /// <summary>Metres, edge to edge, of one eye's picture.</summary>
        public float Width { get { return _width; } set { _width = Mathf.Clamp(value, MinWidth, MaxWidth); } }
        /// <summary>0 = flat. 1 = the screen wraps on a circle around the viewer.</summary>
        public float Curvature { get { return _curvature; } set { _curvature = Mathf.Clamp01(value); } }
        public bool SwapEyes;
        public StereoMode Stereo = StereoMode.Mono2D;
        public bool DarkRoom = true;
        /// <summary>1 = default subtitle size.</summary>
        public float SubtitleScale = 1f;
    }

    /// <summary>The screen's shape. Pure maths so it can be tested.</summary>
    public static class ScreenGeometry
    {
        public const int Columns = 48;

        /// <summary>Height from width and the picture's width/height.</summary>
        public static float Height(float width, float aspect)
        {
            return aspect > 0.01f ? width / aspect : width * 9f / 16f;
        }

        /// <summary>Radius of the curve, or 0 for a flat screen: the circle passes through the screen middle, centred on the viewer when curvature is 1.</summary>
        public static float Radius(float distance, float curvature)
        {
            return curvature < 0.001f ? 0f : distance / curvature;
        }

        /// <summary>The total angle the screen covers left to right, degrees, seen from the head.</summary>
        public static float HorizontalAngleDegrees(float width, float distance, float curvature)
        {
            float r = Radius(distance, curvature);
            if (r <= 0f) return 2f * Mathf.Atan(width * 0.5f / distance) * Mathf.Rad2Deg;
            // The arc is centred on the point r behind the screen middle, which sits (r - distance) in front of the head's back.
            float half = width * 0.5f / r; // radians along the arc
            Vector2 edge = new Vector2(r * Mathf.Sin(half), distance - r + r * Mathf.Cos(half));
            return 2f * Mathf.Atan2(edge.x, edge.y) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// Position of the point at u (0..1 left to right) and v (0..1 bottom to top), in the head's space with the
        /// middle of the screen straight ahead (+z) and at eye height.
        /// </summary>
        public static Vector3 Point(float u, float v, float width, float height, float distance, float curvature)
        {
            float x = (u - 0.5f) * width;
            float y = (v - 0.5f) * height;
            float r = Radius(distance, curvature);
            if (r <= 0f) return new Vector3(x, y, distance);
            float angle = x / r;
            return new Vector3(r * Mathf.Sin(angle), y, distance - r + r * Mathf.Cos(angle));
        }

        /// <summary>Fills the mesh arrays for a screen of <see cref="Columns"/> columns (two rows are enough, it only bends sideways).</summary>
        public static void Build(float width, float height, float distance, float curvature,
            out Vector3[] vertices, out Vector2[] uvs, out int[] triangles)
        {
            int cols = Columns;
            vertices = new Vector3[(cols + 1) * 2];
            uvs = new Vector2[vertices.Length];
            triangles = new int[cols * 6];
            for (int c = 0; c <= cols; c++)
            {
                float u = (float)c / cols;
                for (int row = 0; row < 2; row++)
                {
                    int i = c * 2 + row;
                    vertices[i] = Point(u, row, width, height, distance, curvature);
                    uvs[i] = new Vector2(u, row);
                }
            }
            for (int c = 0; c < cols; c++)
            {
                int a = c * 2, b = a + 1, d = a + 2, e = a + 3;
                int t = c * 6;
                // Seen from the head (looking along +z, Unity is left handed) the order a,b,d is clockwise = front.
                triangles[t] = a; triangles[t + 1] = b; triangles[t + 2] = d;
                triangles[t + 3] = d; triangles[t + 4] = b; triangles[t + 5] = e;
            }
        }

        /// <summary>Subtitle line height, metres, that looks the same angular size at any screen distance (about 2.4 degrees).</summary>
        public static float SubtitleLineHeight(float distance, float scale)
        {
            return distance * Mathf.Tan(2.4f * Mathf.Deg2Rad) * scale;
        }

        /// <summary>Where the subtitle sits: horizontally centred, near the bottom edge of the picture, in front of the screen.</summary>
        public static Vector3 SubtitlePosition(float height, float distance)
        {
            return new Vector3(0f, -height * 0.5f + height * 0.1f, distance - 0.02f);
        }
    }
}
