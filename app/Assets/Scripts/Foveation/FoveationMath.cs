using System;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Foveation
{
    public enum FoveationLevel { Off = 0, Low = 1, Medium = 2, High = 3 }

    /// <summary>Shape of one level: full detail inside FullDegrees of the sharp spot, half detail at HalfDegrees.</summary>
    public struct LevelShape
    {
        public double FullDegrees, HalfDegrees;
        public float MinDensity;
    }

    /// <summary>The numbers glTextureFoveationParametersQCOM takes for one eye texture (NDC of that texture).</summary>
    public struct FoveationParams
    {
        public float FocalX, FocalY, GainX, GainY, Area, MinDensity;

        /// <summary>Pixel density the extension asks for at a point, 1 = full (formula from QCOM_texture_foveated).</summary>
        public double Density(double ndcX, double ndcY)
        {
            double dx = (ndcX - FocalX) * GainX, dy = (ndcY - FocalY) * GainY;
            double d = 1.0 / Math.Max(dx * dx + dy * dy - Area, 1.0);
            return Math.Max(d, MinDensity);
        }
    }

    public static class FoveationMath
    {
        /// <summary>The sharp area is this much smaller (in angle) while it follows the eyes.</summary>
        public const float FollowScale = 0.75f;

        // HalfDegrees is small enough that tan(half)^2 <= 2 tan(full)^2, which keeps the extension's foveaArea >= 0.
        public static LevelShape Shape(FoveationLevel level)
        {
            switch (level)
            {
                case FoveationLevel.Low: return new LevelShape { FullDegrees = 30, HalfDegrees = 38, MinDensity = 0.5f };
                case FoveationLevel.Medium: return new LevelShape { FullDegrees = 24, HalfDegrees = 31, MinDensity = 0.25f };
                case FoveationLevel.High: return new LevelShape { FullDegrees = 17, HalfDegrees = 22, MinDensity = 0.25f };
                default: return new LevelShape { FullDegrees = 89, HalfDegrees = 89, MinDensity = 1f };
            }
        }

        /// <summary>Position in an eye texture (NDC, -1..1) of a view direction given as tangents (right, up).</summary>
        public static Vector2 Ndc(EyeGeometry g, double tanX, double tanY)
        {
            return new Vector2(
                (float)(2.0 * (tanX - g.TanLeft) / (g.TanRight - g.TanLeft) - 1.0),
                (float)(2.0 * (tanY - g.TanBottom) / (g.TanTop - g.TanBottom) - 1.0));
        }

        /// <summary>Where the lens centre (looking straight ahead) falls in the eye texture. Not the picture centre.</summary>
        public static Vector2 LensCentreNdc(EyeGeometry g) { return Ndc(g, 0, 0); }

        /// <param name="tan">Sharp spot as view tangents; zero = the lens centre.</param>
        /// <param name="angleScale">Shrinks the sharp area (used while following the eyes).</param>
        public static FoveationParams Params(EyeGeometry g, FoveationLevel level, Vector2 tan, float angleScale = 1f)
        {
            var focal = Ndc(g, tan.x, tan.y);
            var p = new FoveationParams { FocalX = focal.x, FocalY = focal.y, MinDensity = 1f };
            if (level == FoveationLevel.Off) return p; // gains 0 = full detail everywhere
            LevelShape s = Shape(level);
            double uf = Math.Tan(s.FullDegrees * angleScale * Math.PI / 180.0);
            double uh = Math.Tan(s.HalfDegrees * angleScale * Math.PI / 180.0);
            double g2 = 1.0 / (uh * uh - uf * uf);
            double gain = Math.Sqrt(g2);
            p.GainX = (float)(gain * (g.TanRight - g.TanLeft) / 2.0);
            p.GainY = (float)(gain * (g.TanTop - g.TanBottom) / 2.0);
            p.Area = (float)Math.Max(0.0, g2 * uf * uf - 1.0);
            p.MinDensity = s.MinDensity;
            return p;
        }

        /// <summary>Average density over the texture: an estimate of the share of pixels still shaded (1 = all).</summary>
        public static double ShadedShare(FoveationParams p, int grid = 64)
        {
            double sum = 0;
            for (int j = 0; j < grid; j++)
                for (int i = 0; i < grid; i++)
                    sum += p.Density((i + 0.5) / grid * 2 - 1, (j + 0.5) / grid * 2 - 1);
            return sum / (grid * grid);
        }

        /// <summary>
        /// Eye texture pixels per screen pixel at a screen point (metres from the lens centre), in the direction with
        /// the fewest. Above 1 the texture has detail the screen cannot show.
        /// </summary>
        public static double TexelsPerScreenPixel(EyeGeometry g, double relX, double relY, float renderScale)
        {
            const double h = 1e-4;
            Vector2 x1 = StereoGeometry.ScreenToTextureUV(g, relX + h, relY), x0 = StereoGeometry.ScreenToTextureUV(g, relX - h, relY);
            Vector2 y1 = StereoGeometry.ScreenToTextureUV(g, relX, relY + h), y0 = StereoGeometry.ScreenToTextureUV(g, relX, relY - h);
            // The texture has (half screen width x screen height) x renderScale pixels, so the pixel size cancels out.
            double w = g.P.ScreenWidth / 2.0 * renderScale, t = g.P.ScreenHeight * renderScale;
            double a = (x1.x - x0.x) / (2 * h) * w, b = (y1.x - y0.x) / (2 * h) * w;
            double c = (x1.y - x0.y) / (2 * h) * t, d = (y1.y - y0.y) / (2 * h) * t;
            // Smallest singular value of the 2x2 matrix [a b; c d].
            double sum = a * a + b * b + c * c + d * d, det = a * d - b * c;
            double root = Math.Sqrt(Math.Max(0.0, sum * sum - 4 * det * det));
            return Math.Sqrt(Math.Max(0.0, (sum - root) / 2.0));
        }

        /// <summary>True when every coarsened spot of the screen still gets at least one texture pixel per screen pixel.</summary>
        public static bool HiddenByScreen(EyeGeometry g, FoveationLevel level, float renderScale)
        {
            const int n = 24;
            FoveationParams p = Params(g, level, Vector2.zero);
            for (int j = 0; j <= n; j++)
            {
                for (int i = 0; i <= n; i++)
                {
                    double x = g.RelLeft + (g.RelRight - g.RelLeft) * i / n;
                    double y = g.RelBottom + (g.RelTop - g.RelBottom) * j / n;
                    Vector2 uv = StereoGeometry.ScreenToTextureUV(g, x, y);
                    if (uv.x < 0f || uv.x > 1f || uv.y < 0f || uv.y > 1f) continue; // drawn black
                    double density = p.Density(uv.x * 2 - 1, uv.y * 2 - 1);
                    if (density < 0.999 && density * TexelsPerScreenPixel(g, x, y, renderScale) < 1.0) return false;
                }
            }
            return true;
        }

        /// <summary>Low when the screen cannot show what Low removes, otherwise Off.</summary>
        public static FoveationLevel DefaultLevel(StereoParams p, float renderScale)
        {
            bool hidden = HiddenByScreen(StereoGeometry.ComputeEye(p, EyeSide.Left), FoveationLevel.Low, renderScale)
                && HiddenByScreen(StereoGeometry.ComputeEye(p, EyeSide.Right), FoveationLevel.Low, renderScale);
            return hidden ? FoveationLevel.Low : FoveationLevel.Off;
        }

        /// <summary>The least level a heat step asks for (step 2 is where the picture gets smaller).</summary>
        public static FoveationLevel HeatFloor(int heatStep)
        {
            if (heatStep <= 0) return FoveationLevel.Off;
            return heatStep == 1 ? FoveationLevel.Low : FoveationLevel.Medium;
        }

        /// <summary>Film or PC game: off (small text near the edge). Otherwise the owner's level, raised by heat.</summary>
        public static FoveationLevel Effective(FoveationLevel chosen, int heatStep, bool mediaShown)
        {
            if (mediaShown) return FoveationLevel.Off;
            var floor = HeatFloor(heatStep);
            return floor > chosen ? floor : chosen;
        }

        public static FoveationLevel Next(FoveationLevel level)
        {
            return level >= FoveationLevel.High ? FoveationLevel.Off : level + 1;
        }
    }

    /// <summary>
    /// Smooths the sharp spot. With gaze it follows quickly and slowly shrinks; when the gaze is lost it first grows,
    /// then drifts back to the lens centre, so nothing jumps.
    /// </summary>
    public struct GazeBlend
    {
        public const float FollowSeconds = 0.02f, ShrinkSeconds = 0.25f, GrowSeconds = 0.05f, ReturnSeconds = 0.3f;

        /// <summary>Sharp spot as view tangents.</summary>
        public Vector2 Tan;
        private float _shrink; // 0 = fixed size, 1 = following size

        public float AngleScale { get { return Mathf.Lerp(1f, FoveationMath.FollowScale, _shrink); } }

        public void Step(float dt, bool hasGaze, Vector2 gazeTan)
        {
            _shrink = Mathf.Lerp(_shrink, hasGaze ? 1f : 0f, Alpha(dt, hasGaze ? ShrinkSeconds : GrowSeconds));
            Tan = Vector2.Lerp(Tan, hasGaze ? gazeTan : Vector2.zero, Alpha(dt, hasGaze ? FollowSeconds : ReturnSeconds));
        }

        private static float Alpha(float dt, float tau) { return dt <= 0f ? 0f : 1f - Mathf.Exp(-dt / tau); }
    }
}
