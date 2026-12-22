namespace DiyVr.Room
{
    /// <summary>
    /// Shrinks a depth image to a coarse grid (for example 16 x 9). Each cell is the median of up to nine valid
    /// pixels around the cell centre, so single bad pixels do not matter. Invalid cells get 0.
    /// </summary>
    public sealed class DepthGridSampler
    {
        private readonly float[] _taps = new float[9];

        /// <summary>Fills <paramref name="depth"/> and <paramref name="confidence"/> (both cols * rows, row 0 = top of the image).</summary>
        public void Fill(IDepthSource src, int cols, int rows, float[] depth, float[] confidence)
        {
            int w = src.Width, h = src.Height;
            int n = cols * rows;
            if (w <= 0 || h <= 0 || depth.Length < n)
            {
                for (int i = 0; i < depth.Length; i++) depth[i] = 0f;
                return;
            }
            bool hasConf = src.HasConfidence;
            int stepX = System.Math.Max(1, (w / cols) / 4);
            int stepY = System.Math.Max(1, (h / rows) / 4);
            for (int r = 0; r < rows; r++)
            {
                int cy = (int)((r + 0.5f) * h / rows);
                for (int c = 0; c < cols; c++)
                {
                    int cx = (int)((c + 0.5f) * w / cols);
                    int count = 0;
                    float confSum = 0f;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        int y = cy + dy * stepY;
                        if (y < 0 || y >= h) continue;
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int x = cx + dx * stepX;
                            if (x < 0 || x >= w) continue;
                            float d = src.GetMetres(x, y);
                            if (!(d > 0f) || float.IsInfinity(d)) continue;
                            _taps[count++] = d;
                            if (hasConf) confSum += src.GetConfidence(x, y);
                        }
                    }
                    int idx = r * cols + c;
                    if (count < 3)
                    {
                        depth[idx] = 0f;
                        if (confidence != null) confidence[idx] = 0f;
                        continue;
                    }
                    depth[idx] = Median(_taps, count);
                    if (confidence != null) confidence[idx] = hasConf ? confSum / count : 1f;
                }
            }
        }

        private static float Median(float[] a, int count)
        {
            for (int i = 1; i < count; i++)
            {
                float v = a[i];
                int j = i - 1;
                while (j >= 0 && a[j] > v) { a[j + 1] = a[j]; j--; }
                a[j + 1] = v;
            }
            return a[count / 2];
        }
    }
}
