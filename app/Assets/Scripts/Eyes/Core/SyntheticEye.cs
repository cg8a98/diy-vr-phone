using System;

namespace DiyVr.Eyes
{
    /// <summary>How the drawn eye and its camera look. Lengths are millimetres unless said otherwise.</summary>
    public sealed class SyntheticEyeSettings
    {
        public int Width = 320, Height = 240;
        public float CameraBelow = 28;      // degrees the camera sits under the straight-ahead line
        public float CameraSide = 15;       // degrees to the side (mirrored for the other eye)
        public float CameraDistance = 35;   // from the eye's turning point plus the eye radius
        public float SlipX, SlipY, SlipZ;   // the headset moved: the camera is this much away from where it was
        public float PupilRadius = 2.2f;
        public float Noise = 4;             // grey levels, standard deviation
        public int Glints = 3;              // LED reflections, 0..4
        public int Lashes = 18;
        public float UnevenLight = 0.2f;    // left to right brightness change
        public float DarkCorner = 0.6f;     // how dark the picture corners get, 0..1
        public float LidCover;              // 0 = normal, 1 = upper lid drawn down to the middle of the eye
        public int Seed = 1;
    }

    /// <summary>
    /// Draws an infrared picture of an eye looking in a known direction, so everything can be tried and tested
    /// before cameras exist. A turning eyeball with a flat pupil and iris seen by a pinhole camera off to the side.
    /// It does not imitate the bending of light in the cornea, so real eyes will be harder.
    /// Yaw is positive to the wearer's right, pitch positive upwards, both in degrees. Draws without allocating.
    /// </summary>
    public sealed class SyntheticEye
    {
        const double PupilDepth = 10.5; // from the turning point to the pupil

        readonly SyntheticEyeSettings s;
        readonly EyeSide side;
        readonly float[] gaussian = new float[4096];
        readonly float[] lashAt, lashLength, lashBend, lashWidth;
        uint random;

        double cx, cy, cz, fx, fy, fz, rx, ry, rz, ux, uy, uz, focal;

        /// <summary>Where the pupil centre really is in the last picture drawn.</summary>
        public float TruePupilX { get; private set; }
        public float TruePupilY { get; private set; }

        public SyntheticEyeSettings Settings => s;

        public SyntheticEye(SyntheticEyeSettings settings = null, EyeSide side = EyeSide.Left)
        {
            s = settings ?? new SyntheticEyeSettings();
            this.side = side;
            var seeded = new Random(s.Seed * 31 + (int)side);
            for (int i = 0; i < gaussian.Length; i++)
                gaussian[i] = (float)(Math.Sqrt(-2 * Math.Log(1 - seeded.NextDouble())) *
                                      Math.Cos(2 * Math.PI * seeded.NextDouble()));
            lashAt = new float[s.Lashes]; lashLength = new float[s.Lashes];
            lashBend = new float[s.Lashes]; lashWidth = new float[s.Lashes];
            for (int i = 0; i < s.Lashes; i++)
            {
                lashAt[i] = (float)seeded.NextDouble() * 1.7f - 0.85f;
                lashLength[i] = 1.2f + (float)seeded.NextDouble() * 2.3f;
                lashBend[i] = (float)seeded.NextDouble() - 0.5f;
                lashWidth[i] = 0.5f + (float)seeded.NextDouble() * 0.7f;
            }
            random = (uint)(s.Seed * 2654435761u) | 1;
        }

        void PlaceCamera()
        {
            double below = s.CameraBelow * Math.PI / 180;
            double sideways = (side == EyeSide.Left ? -1 : 1) * s.CameraSide * Math.PI / 180;
            double dx = Math.Cos(below) * Math.Sin(sideways), dy = -Math.Sin(below), dz = Math.Cos(below) * Math.Cos(sideways);
            // Aim first, then slip: a slipped camera moves without turning.
            fx = -dx; fy = -dy; fz = -dz;
            cx = dx * s.CameraDistance + s.SlipX;
            cy = dy * s.CameraDistance + s.SlipY;
            cz = PupilDepth + dz * s.CameraDistance + s.SlipZ;
            // right = up x forward (x right, y up, z ahead of the wearer)
            double length = Math.Sqrt(fz * fz + fx * fx);
            rx = fz / length; ry = 0; rz = -fx / length;
            ux = fy * rz - fz * ry; uy = fz * rx - fx * rz; uz = fx * ry - fy * rx;
            focal = 0.9 * s.Width;
        }

        void Project(double x, double y, double z, out float px, out float py)
        {
            x -= cx; y -= cy; z -= cz;
            double depth = x * fx + y * fy + z * fz;
            px = (float)((s.Width - 1) / 2.0 + focal * (x * rx + y * ry + z * rz) / depth);
            py = (float)((s.Height - 1) / 2.0 - focal * (x * ux + y * uy + z * uz) / depth);
        }

        static void Direction(float yaw, float pitch, out double x, out double y, out double z)
        {
            double a = yaw * Math.PI / 180, b = pitch * Math.PI / 180;
            x = Math.Cos(b) * Math.Sin(a); y = Math.Sin(b); z = Math.Cos(b) * Math.Cos(a);
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;
        static float Edge(float signedPixels) => signedPixels <= -0.7f ? 1 : signedPixels >= 0.7f ? 0 : 0.5f - signedPixels / 1.4f;

        /// <param name="open">1 = eye open, 0 = closed.</param>
        public void Render(float yaw, float pitch, float open, byte[] gray, int stride)
        {
            int w = s.Width, h = s.Height;
            PlaceCamera();
            Direction(yaw, pitch, out var gx, out var gy, out var gz);
            double px = gx * PupilDepth, py = gy * PupilDepth, pz = gz * PupilDepth;
            Project(px, py, pz, out var tx, out var ty);
            TruePupilX = tx; TruePupilY = ty;
            Project(0, 0, PupilDepth, out var ox, out var oy);
            float mm = (float)(focal / s.CameraDistance);

            // The lids: an almond around the eye, following up and down looks a little.
            float halfWide = 13 * mm;
            float follow = 0.85f * (ty - oy);
            float top = 5.2f * mm - follow, bottom = 6.0f * mm + 0.35f * follow;
            top -= s.LidCover * top;
            float closed = 1 - Math.Max(0, Math.Min(1, open));

            double planeTop = (px - cx) * gx + (py - cy) * gy + (pz - cz) * gz;
            float irisRadius = 6, pupil = s.PupilRadius;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float across = (x - ox) / halfWide;
                    float arch = Math.Max(0, 1 - across * across);
                    float lower = oy + bottom * arch;
                    float upper = Mix(oy - top * arch, lower, closed);
                    float inEye = arch <= 0 ? 0 : Edge(Math.Max(upper - y, y - lower));

                    float skin = 128 + 12 * ((float)y / h - 0.5f);
                    // A darker lid margin along the edges.
                    float margin = Math.Min(Math.Abs(y - upper), Math.Abs(y - lower));
                    if (arch > 0 && margin < 0.6f * mm) skin -= 40 * (1 - margin / (0.6f * mm));
                    float value = skin;

                    if (inEye > 0)
                    {
                        float a = (float)((x - (w - 1) / 2.0) / focal), b = (float)(((h - 1) / 2.0 - y) / focal);
                        double dx = fx + rx * a + ux * b, dy = fy + ry * a + uy * b, dz = fz + rz * a + uz * b;
                        double t = planeTop / (dx * gx + dy * gy + dz * gz);
                        double hx = cx + dx * t - px, hy = cy + dy * t - py, hz = cz + dz * t - pz;
                        float rho = (float)Math.Sqrt(hx * hx + hy * hy + hz * hz);
                        float eyeball = 162 - 1.3f * Math.Min(20, Math.Abs(x - ox) / mm);
                        float iris = 88 + 7 * (float)Math.Sin(hx * 4.1 + hy * 2.3) * (float)Math.Sin(hy * 3.7 - hz * 2.9);
                        float eye = Mix(eyeball, iris, Edge((rho - irisRadius) * mm * 0.8f));
                        eye = Mix(eye, 28, Edge((rho - pupil) * mm * 0.85f));
                        value = Mix(skin, eye, inEye);
                    }
                    gray[y * stride + x] = (byte)value;
                }

            // Lashes hang from the upper lid.
            for (int i = 0; i < s.Lashes; i++)
            {
                float across = lashAt[i];
                float arch = 1 - across * across;
                float lower = oy + bottom * arch;
                float rootX = ox + across * halfWide, rootY = Mix(oy - top * arch, lower, closed);
                float length = lashLength[i] * mm;
                int steps = (int)length + 1;
                for (int k = 0; k <= steps; k++)
                {
                    float t = (float)k / steps;
                    float lx = rootX + (across * 0.6f + lashBend[i] * t) * length * t;
                    float ly = rootY + length * t * (1 - 0.35f * t);
                    Disc(gray, stride, lx, ly, lashWidth[i] * (1.6f - t), 45, 0.85f);
                }
            }

            // LED reflections ride on the cornea, which moves about half as far as the pupil.
            Project(gx * 5.5, gy * 5.5, gz * 5.5 + 5, out var gxp, out var gyp);
            float shown = 1 - closed;
            if (shown > 0.3f)
                for (int i = 0; i < Math.Min(4, s.Glints); i++)
                {
                    float offX = i == 0 ? -2.0f : i == 1 ? 1.9f : i == 2 ? 0.4f : 3.6f;
                    float offY = i == 0 ? 0.6f : i == 1 ? 1.0f : i == 2 ? -1.1f : -0.8f;
                    float x = gxp + offX * mm, y = gyp + offY * mm;
                    float across = (x - ox) / halfWide, arch = Math.Max(0, 1 - across * across);
                    float lower = oy + bottom * arch;
                    if (y < Mix(oy - top * arch, lower, closed) + 2 || y > lower) continue;
                    Disc(gray, stride, x, y, i == 3 ? 2.0f : 0.45f * mm * (i == 2 ? 0.7f : 1), 252, 1);
                }

            // Uneven light, dark corners, sensor noise.
            float half = w * 0.5f, middle = h * 0.5f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x - half) / half, v = (y - middle) / half;
                    float light = 1 + s.UnevenLight * 0.5f * u;
                    float far = u * u + v * v - 0.7f;
                    if (far > 0) light *= 1 - s.DarkCorner * Math.Min(1, far * 1.6f);
                    int i = y * stride + x;
                    int value = gray[i];
                    random ^= random << 13; random ^= random >> 17; random ^= random << 5;
                    float lit = value >= 250 ? value : value * light;
                    lit += s.Noise * gaussian[random & 4095] + 0.5f;
                    gray[i] = (byte)(lit < 0 ? 0 : lit > 255 ? 255 : lit);
                }
        }

        void Disc(byte[] gray, int stride, float x, float y, float radius, float level, float strength)
        {
            int x0 = Math.Max(0, (int)(x - radius - 1)), x1 = Math.Min(s.Width - 1, (int)(x + radius + 1));
            int y0 = Math.Max(0, (int)(y - radius - 1)), y1 = Math.Min(s.Height - 1, (int)(y + radius + 1));
            for (int v = y0; v <= y1; v++)
                for (int u = x0; u <= x1; u++)
                {
                    float d = (float)Math.Sqrt((u - x) * (u - x) + (v - y) * (v - y)) - radius;
                    float cover = Edge(d) * strength;
                    if (cover <= 0) continue;
                    int i = v * stride + u;
                    gray[i] = (byte)Mix(gray[i], level, cover);
                }
        }
    }
}
