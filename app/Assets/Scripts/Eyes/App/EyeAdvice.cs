using System;

namespace DiyVr.Eyes.App
{
    /// <summary>A few numbers about one eye picture, for aiming the cameras and lights. The picture is not kept.</summary>
    public struct PictureStats
    {
        public float Mean;       // grey level 0..255
        public float White;      // share of pixels that are burnt out
        public float Sharpness;  // a strong edge: 99th percentile of the step between neighbouring pixels
    }

    /// <summary>Plain words about what is wrong with an eye picture.</summary>
    public static class EyeAdvice
    {
        public const string Good = "Looks good";
        public const string TooDark = "Too dark: more light";
        public const string TooBright = "Too bright: less light";
        public const string Blurry = "Blurry: adjust focus";
        public const string NotInPicture = "Eye not in picture: aim camera";

        /// <summary>Samples every second row. <paramref name="histogram"/> is a caller owned array of 256.</summary>
        public static PictureStats Measure(byte[] gray, int width, int height, int stride, int[] histogram)
        {
            var stats = new PictureStats();
            if (gray == null || width < 3 || height < 1) return stats;
            Array.Clear(histogram, 0, 256);
            long sum = 0;
            int n = 0, white = 0;
            for (int y = 0; y < height; y += 2)
            {
                int row = y * stride;
                for (int x = 0; x < width - 2; x++)
                {
                    int v = gray[row + x];
                    sum += v;
                    if (v >= 250) white++;
                    histogram[Math.Abs(gray[row + x + 2] - v)]++;
                    n++;
                }
            }
            stats.Mean = sum / (float)n;
            stats.White = white / (float)n;
            int above = 0, step = 255;
            for (; step > 0; step--)
            {
                above += histogram[step];
                if (above > n / 100) break;
            }
            stats.Sharpness = step;
            return stats;
        }

        /// <param name="secondsUnseen">How long no pupil has been found (a blink is short).</param>
        public static string Advise(in PictureStats stats, float secondsUnseen, float x, float y, int width, int height)
        {
            if (stats.Mean < 35) return TooDark;
            if (stats.Mean > 200 || stats.White > 0.1f) return TooBright;
            if (secondsUnseen > 1f) return NotInPicture;
            if (secondsUnseen <= 0 && width > 0 &&
                (x < width * 0.12f || x > width * 0.88f || y < height * 0.12f || y > height * 0.88f)) return NotInPicture;
            if (stats.Sharpness < 14) return Blurry;
            return Good;
        }
    }
}
