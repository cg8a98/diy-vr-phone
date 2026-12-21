using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>How the two eyes are packed into one video frame.</summary>
    public enum StereoMode
    {
        /// <summary>Plain flat video, both eyes see the whole frame.</summary>
        Mono2D = 0,
        /// <summary>Side by side, full width (frame is twice as wide as one eye's picture).</summary>
        SideBySide = 1,
        /// <summary>Side by side, half width (each eye squeezed into half the frame width).</summary>
        SideBySideHalf = 2,
        /// <summary>Top and bottom (over under), full height.</summary>
        TopBottom = 3,
        /// <summary>Top and bottom, half height (each eye squeezed into half the frame height).</summary>
        TopBottomHalf = 4
    }

    /// <summary>Which part of the video frame each eye shows, and the shape of the picture. Pure maths.</summary>
    public static class StereoLayout
    {
        public const int ModeCount = 5;

        /// <summary>
        /// The part of the frame (Unity UV: 0,0 is the bottom left) that <paramref name="rightEye"/> shows.
        /// Side by side: left eye = left half. Top and bottom: left eye = TOP half. swapEyes exchanges the eyes.
        /// <paramref name="texelInset"/> shrinks 3D halves by that many texels (pass 0.5 / texture size) so the
        /// smooth filtering never blends in the other eye's picture at the seam.
        /// </summary>
        public static Rect EyeRect(StereoMode mode, bool rightEye, bool swapEyes, Vector2 texelInset)
        {
            if (swapEyes) rightEye = !rightEye;
            switch (mode)
            {
                case StereoMode.SideBySide:
                case StereoMode.SideBySideHalf:
                    return new Rect(rightEye ? 0.5f + texelInset.x : 0f, 0f, 0.5f - texelInset.x, 1f);
                case StereoMode.TopBottom:
                case StereoMode.TopBottomHalf:
                    // the top half is v 0.5..1
                    return new Rect(0f, rightEye ? 0f : 0.5f + texelInset.y, 1f, 0.5f - texelInset.y);
                default:
                    return new Rect(0f, 0f, 1f, 1f);
            }
        }

        public static Rect EyeRect(StereoMode mode, bool rightEye, bool swapEyes)
        {
            return EyeRect(mode, rightEye, swapEyes, Vector2.zero);
        }

        /// <summary>
        /// Width divided by height of ONE eye's picture as it should look on the screen. Half-width and half-height
        /// files hold a squeezed picture, so they are stretched back to the normal shape.
        /// </summary>
        public static float DisplayAspect(StereoMode mode, float frameWidth, float frameHeight)
        {
            if (frameWidth <= 0f || frameHeight <= 0f) return 16f / 9f;
            switch (mode)
            {
                case StereoMode.SideBySide: return frameWidth * 0.5f / frameHeight;
                case StereoMode.TopBottom: return frameWidth / (frameHeight * 0.5f);
                default: return frameWidth / frameHeight; // flat, and the two "half" packings
            }
        }

        public static bool IsStereo(StereoMode mode) { return mode != StereoMode.Mono2D; }

        public static StereoMode Next(StereoMode mode)
        {
            return (StereoMode)(((int)mode + 1) % ModeCount);
        }

        public static string Label(StereoMode mode)
        {
            switch (mode)
            {
                case StereoMode.SideBySide: return "3D side by side (full)";
                case StereoMode.SideBySideHalf: return "3D side by side (half)";
                case StereoMode.TopBottom: return "3D top and bottom (full)";
                case StereoMode.TopBottomHalf: return "3D top and bottom (half)";
                default: return "2D";
            }
        }
    }
}
