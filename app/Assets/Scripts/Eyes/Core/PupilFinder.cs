using System;

namespace DiyVr.Eyes
{
    /// <summary>What was found in one eye picture. Positions and sizes are in pixels of that picture.</summary>
    public struct PupilResult
    {
        public bool Found;
        public float X, Y;          // centre of the pupil, sub-pixel; (0,0) is the centre of the top left pixel
        public float Major, Minor;  // half-axes of the outline
        public float Angle;         // major axis, radians
        public float Confidence;    // 0..1
        public float Openness;      // share of the outline's inside that is really dark: drops when a lid covers it
        public double Time;

        public float Radius => (float)Math.Sqrt(Major * Minor);
    }

    /// <summary>
    /// Finds the dark pupil in an infrared eye picture. Written for this project from published ideas:
    /// coarse dark-blob search with a centre-surround filter (Świrski, Bulling, Dodgson, "Robust real-time pupil
    /// tracking in highly off-axis images", ETRA 2012), edge points found along rays from inside the pupil
    /// (Li, Winfield, Parkhurst, "Starburst", 2005), and an ellipse chosen by random sampling
    /// (Fischler and Bolles, RANSAC, 1981). No allocation per frame. Not thread safe: one instance per eye; it may
    /// run on any thread.
    /// </summary>
    public sealed class PupilFinder
    {
        const int Rays = 72;
        const int GlintLevel = 225;    // brighter than this is a reflection of an infrared LED
        const int MinEdge = 11;        // grey levels across 4 pixels
        const int InsideRise = 35;     // how much lighter than the darkest part the inside may be
        const int Candidates = 6;
        const float MinHalfAxis = 5, MaxHalfAxis = 42, MinAxisRatio = 0.4f;
        const float Tolerance = 1.6f;  // pixels from the ellipse for a point to count

        int width, height, factor;
        byte[] work, blurTemp, mask;
        int[] coarse, integral;
        int coarseWidth, coarseHeight, coarseStep;

        readonly int[] histogram = new int[256];
        readonly float[] px = new float[Rays], py = new float[Rays], strength = new float[Rays];
        readonly float[] dirX = new float[Rays], dirY = new float[Rays];
        readonly int[] inliers = new int[Rays], sample = new int[5];
        readonly float[] profile = new float[160];
        readonly bool[] glinted = new bool[160];
        readonly float[] candX = new float[Candidates], candY = new float[Candidates],
                         candR = new float[Candidates], candScore = new float[Candidates];
        readonly Fitted[] tried = new Fitted[Candidates];
        readonly EllipseFit fit = new EllipseFit();
        uint random = 2463534242;
        int points;

        struct Fitted
        {
            public bool Ok;
            public Ellipse Ellipse;
            public float Confidence, Openness, Dark;
        }

        Fitted last;
        float usualDark = -1; // how dark this eye's pupil is, learnt from clear sightings

        /// <summary>Forgets where the pupil was, so the next picture is searched completely.</summary>
        public void Reset() => last = default;

        /// <summary>Also forgets how dark this pupil is. For a new wearer or a new camera.</summary>
        public void Forget()
        {
            Reset();
            usualDark = -1;
        }

        public PupilResult Find(in EyeFrame frame)
        {
            var result = new PupilResult { Time = frame.Time };
            if (frame.Gray == null || frame.Width < 80 || frame.Height < 60 || frame.Stride < frame.Width ||
                frame.Gray.Length < frame.Stride * (frame.Height - 1) + frame.Width)
            {
                Reset();
                return result;
            }
            Resize(frame.Width, frame.Height);
            random = 2463534242; // same picture, same answer

            Fitted best = default;
            // Quick path: look where it was last time.
            if (last.Ok && last.Confidence >= 0.7f)
            {
                float x = last.Ellipse.X, y = last.Ellipse.Y;
                float r = (float)Math.Sqrt(last.Ellipse.Major * last.Ellipse.Minor);
                // Only the surroundings of the pupil are prepared; that is most of the time saved.
                int reach = (int)(2.5f * r) + 30;
                Prepare(frame, (int)x - reach, (int)y - reach, (int)x + reach, (int)y + reach);
                var again = Refine(x, y, r, true);
                if (again.Ok && again.Confidence >= 0.7f && again.Dark <= last.Dark + 20) best = again;
            }
            if (!best.Ok)
            {
                Prepare(frame, 0, 0, width, height);
                best = Search();
            }

            if (!best.Ok || best.Confidence < 0.05f)
            {
                Reset();
                return result;
            }
            last = best;
            // With the pupil hidden by a lid the iris can look like one: it is much lighter than the pupil was.
            float confidence = best.Confidence;
            if (usualDark >= 0) confidence *= Clamp(1 - (best.Dark - usualDark - 15) / 20f);
            if (confidence >= 0.7f && (usualDark < 0 || best.Dark < usualDark)) usualDark = best.Dark;
            else if (usualDark >= 0) usualDark += 0.05f; // the light may really have changed
            float offset = (factor - 1) / 2f;
            result.Found = true;
            result.X = best.Ellipse.X * factor + offset;
            result.Y = best.Ellipse.Y * factor + offset;
            result.Major = best.Ellipse.Major * factor;
            result.Minor = best.Ellipse.Minor * factor;
            result.Angle = best.Ellipse.Angle;
            result.Confidence = confidence;
            result.Openness = best.Openness;
            return result;
        }

        // Sizes the scratch memory for this picture size.
        void Resize(int frameWidth, int frameHeight)
        {
            int f = Math.Max(1, frameWidth / 320);
            int w = frameWidth / f, h = frameHeight / f;
            if (w != width || h != height || f != factor)
            {
                width = w; height = h; factor = f;
                work = new byte[w * h];
                blurTemp = new byte[w * h];
                mask = new byte[w * h];
                coarseStep = Math.Max(1, w / 80);
                coarseWidth = w / coarseStep; coarseHeight = h / coarseStep;
                coarse = new int[coarseWidth * coarseHeight];
                integral = new int[(coarseWidth + 1) * (coarseHeight + 1)];
                Forget();
            }
        }

        // Makes the working picture (about 320 wide, lightly blurred) and the mask of bright reflections.
        void Prepare(in EyeFrame frame, int x0, int y0, int x1, int y1)
        {
            int w = width, h = height, f = factor;
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0);
            x1 = Math.Min(w, x1); y1 = Math.Min(h, y1);
            if (x1 <= x0 || y1 <= y0) return;
            var gray = frame.Gray;
            for (int y = y0; y < y1; y++)
            {
                if (f == 1) { Buffer.BlockCopy(gray, y * frame.Stride + x0, blurTemp, y * w + x0, x1 - x0); continue; }
                int top = y * f * frame.Stride;
                for (int x = x0; x < x1; x++)
                {
                    int i = top + x * f;
                    blurTemp[y * w + x] = (byte)((gray[i] + gray[i + 1] + gray[i + frame.Stride] +
                                                  gray[i + frame.Stride + 1] + 2) >> 2);
                }
            }

            Array.Clear(mask, 0, mask.Length);
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (blurTemp[y * w + x] <= GlintLevel) continue;
                    for (int v = Math.Max(0, y - 2); v <= Math.Min(h - 1, y + 2); v++)
                        for (int u = Math.Max(0, x - 2); u <= Math.Min(w - 1, x + 2); u++)
                            mask[v * w + u] = 1;
                }

            // 3x3 blur against sensor noise; the outer ring is copied.
            for (int y = y0; y < y1; y++) Buffer.BlockCopy(blurTemp, y * w + x0, work, y * w + x0, x1 - x0);
            for (int y = Math.Max(1, y0 + 1); y < Math.Min(h - 1, y1 - 1); y++)
            {
                int i = y * w + Math.Max(1, x0 + 1);
                for (int x = Math.Max(1, x0 + 1); x < Math.Min(w - 1, x1 - 1); x++, i++)
                    work[i] = (byte)((blurTemp[i - w - 1] + blurTemp[i - w] + blurTemp[i - w + 1] +
                                      blurTemp[i - 1] + blurTemp[i] + blurTemp[i + 1] +
                                      blurTemp[i + w - 1] + blurTemp[i + w] + blurTemp[i + w + 1]) / 9);
            }
        }

        Fitted Search()
        {
            int count = FindCandidates();
            float darkest = 255;
            for (int i = 0; i < count; i++)
            {
                tried[i] = Refine(candX[i], candY[i], candR[i], true); // fewer rounds: six places to try
                if (tried[i].Ok && tried[i].Confidence > 0.2f) darkest = Math.Min(darkest, tried[i].Dark);
            }
            Fitted best = default;
            float bestScore = float.MinValue;
            for (int i = 0; i < count; i++)
            {
                if (!tried[i].Ok) continue;
                // The pupil is the darkest round thing; the iris also has a neat outline but is lighter.
                float score = tried[i].Confidence - Math.Max(0, tried[i].Dark - darkest) / 50f;
                if (score > bestScore) { bestScore = score; best = tried[i]; }
            }
            return best;
        }

        // Centre-surround filter on a small copy: a dark square inside a lighter ring.
        int FindCandidates()
        {
            int cw = coarseWidth, ch = coarseHeight, s = coarseStep;
            for (int y = 0; y < ch; y++)
                for (int x = 0; x < cw; x++)
                {
                    int sum = 0, n = 0;
                    for (int v = 0; v < s; v++)
                    {
                        int i = (y * s + v) * width + x * s;
                        for (int u = 0; u < s; u++, i++)
                            if (mask[i] == 0) { sum += work[i]; n++; }
                    }
                    // A reflection must not make a dark pupil look bright: leave it out, or call it middle grey.
                    coarse[y * cw + x] = n > 0 ? sum / n : 90;
                }
            int iw = cw + 1;
            for (int y = 0; y < ch; y++)
            {
                int run = 0;
                for (int x = 0; x < cw; x++)
                {
                    run += coarse[y * cw + x];
                    integral[(y + 1) * iw + x + 1] = integral[y * iw + x + 1] + run;
                }
            }

            int count = 0;
            for (int r = 2; r <= 10; r += r < 4 ? 1 : 2)
                for (int y = r; y < ch - r; y++)
                    for (int x = r; x < cw - r; x++)
                    {
                        int inner = Box(x - r, y - r, x + r + 1, y + r + 1);
                        int innerArea = (2 * r + 1) * (2 * r + 1);
                        int x0 = Math.Max(0, x - 2 * r), y0 = Math.Max(0, y - 2 * r);
                        int x1 = Math.Min(cw, x + 2 * r + 1), y1 = Math.Min(ch, y + 2 * r + 1);
                        float inside = (float)inner / innerArea;
                        float ring = (float)(Box(x0, y0, x1, y1) - inner) / ((x1 - x0) * (y1 - y0) - innerArea);
                        float score = ring - 1.5f * inside;
                        count = Keep(count, (x + 0.5f) * s - 0.5f, (y + 0.5f) * s - 0.5f, r * s, score);
                    }
            return count;
        }

        int Box(int x0, int y0, int x1, int y1)
        {
            int iw = coarseWidth + 1;
            return integral[y1 * iw + x1] - integral[y0 * iw + x1] - integral[y1 * iw + x0] + integral[y0 * iw + x0];
        }

        // Keeps the best few places that are not on top of each other.
        int Keep(int count, float x, float y, float r, float score)
        {
            if (count == Candidates)
            {
                float lowest = float.MaxValue;
                for (int i = 0; i < count; i++) lowest = Math.Min(lowest, candScore[i]);
                if (score <= lowest) return count;
            }
            int slot = -1;
            for (int i = 0; i < count; i++)
            {
                float dx = candX[i] - x, dy = candY[i] - y, near = Math.Max(r, candR[i]);
                if (dx * dx + dy * dy < near * near)
                {
                    if (score <= candScore[i]) return count;
                    slot = i;
                    break;
                }
            }
            if (slot < 0)
            {
                if (count < Candidates) slot = count++;
                else
                {
                    slot = 0;
                    for (int i = 1; i < count; i++)
                        if (candScore[i] < candScore[slot]) slot = i;
                }
            }
            candX[slot] = x; candY[slot] = y; candR[slot] = r; candScore[slot] = score;
            return count;
        }

        float Sample(float x, float y)
        {
            int ix = (int)x, iy = (int)y;
            float fx = x - ix, fy = y - iy;
            int i = iy * width + ix;
            float top = work[i] + (work[i + 1] - work[i]) * fx;
            float bottom = work[i + width] + (work[i + width + 1] - work[i + width]) * fx;
            return top + (bottom - top) * fy;
        }

        bool Inside(float x, float y) => x >= 0 && y >= 0 && x < width - 1 && y < height - 1;

        // Grey level of the darkest tenth around a point: the reference for "inside the pupil".
        int DarkLevel(float x, float y, float r)
        {
            Array.Clear(histogram, 0, histogram.Length);
            int half = Math.Max(3, (int)r), total = 0;
            int cx = (int)(x + 0.5f), cy = (int)(y + 0.5f);
            for (int v = Math.Max(0, cy - half); v <= Math.Min(height - 1, cy + half); v++)
                for (int u = Math.Max(0, cx - half); u <= Math.Min(width - 1, cx + half); u++)
                {
                    int i = v * width + u;
                    if (mask[i] != 0) continue;
                    histogram[work[i]]++;
                    total++;
                }
            int seen = 0;
            for (int level = 0; level < 256; level++)
            {
                seen += histogram[level];
                if (seen * 10 >= total && total > 0) return level;
            }
            return 255;
        }

        // Walks outwards from 'from' along (dx,dy) and returns the distance of the first dark-to-light edge.
        bool Edge(float cx, float cy, float dx, float dy, int from, int to, int dark, out float distance,
                  out float edge)
        {
            distance = 0; edge = 0;
            int n = 0, limit = Math.Min(profile.Length, to + 4);
            for (int r = Math.Max(0, from - 2); r < limit; r++, n++)
            {
                float x = cx + dx * r, y = cy + dy * r;
                if (!Inside(x, y)) break;
                profile[n] = Sample(x, y);
                glinted[n] = mask[(int)(y + 0.5f) * width + (int)(x + 0.5f)] != 0;
            }
            int maxInside = dark + InsideRise;
            for (int i = 2; i + 2 < n; i++)
            {
                if (glinted[i - 2] || glinted[i] || glinted[i + 2]) continue;
                // Gone light without a sharp edge (lid shadow, blurred corner): no point on this ray.
                if (profile[i - 2] > maxInside) return false;
                float g = profile[i + 2] - profile[i - 2];
                if (g < MinEdge) continue;
                // Climb to the steepest place.
                while (i + 3 < n && !glinted[i + 3] && profile[i + 3] - profile[i - 1] > g)
                {
                    i++;
                    g = profile[i + 2] - profile[i - 2];
                }
                if (i + 3 >= n || profile[i + 2] < dark + 14) return false;
                // A lash across the pupil is thin: it is dark again behind it. Then keep walking.
                int beyond = Math.Min(n - 1, i + 6);
                if (!glinted[beyond] && profile[beyond] < dark + 16) continue;
                float before = profile[i + 1] - profile[i - 3 < 0 ? 0 : i - 3];
                float after = profile[i + 3] - profile[i - 1];
                float curve = before - 2 * g + after;
                float shift = curve < -1e-3f ? 0.5f * (before - after) / curve : 0;
                shift = Math.Max(-0.5f, Math.Min(0.5f, shift));
                distance = Math.Max(0, from - 2) + i + shift;
                edge = g;
                return true;
            }
            return false;
        }

        void CastRays(float cx, float cy, float r, int dark)
        {
            points = 0;
            int reach = (int)Math.Min(2.5f * r + 10, 75);
            for (int k = 0; k < Rays; k++)
            {
                double angle = k * 2 * Math.PI / Rays;
                float dx = (float)Math.Cos(angle), dy = (float)Math.Sin(angle);
                if (!Edge(cx, cy, dx, dy, 2, reach, dark, out var d, out var g)) continue;
                px[points] = cx + dx * d; py[points] = cy + dy * d;
                dirX[points] = dx; dirY[points] = dy;
                strength[points] = g;
                points++;
            }
        }

        // Searches across the outline of a known ellipse, at right angles to it.
        void CastNormals(in Ellipse e, int dark)
        {
            points = 0;
            float cos = (float)Math.Cos(e.Angle), sin = (float)Math.Sin(e.Angle);
            for (int k = 0; k < Rays; k++)
            {
                double t = k * 2 * Math.PI / Rays;
                float u = (float)Math.Cos(t), v = (float)Math.Sin(t);
                float x = e.X + e.Major * u * cos - e.Minor * v * sin;
                float y = e.Y + e.Major * u * sin + e.Minor * v * cos;
                float nu = u / e.Major, nv = v / e.Minor;
                float length = (float)Math.Sqrt(nu * nu + nv * nv);
                float nx = (nu * cos - nv * sin) / length, ny = (nu * sin + nv * cos) / length;
                const int back = 6;
                if (!Edge(x - nx * back, y - ny * back, nx, ny, 0, 2 * back, dark, out var d, out var g)) continue;
                px[points] = x + nx * (d - back); py[points] = y + ny * (d - back);
                dirX[points] = nx; dirY[points] = ny;
                strength[points] = g;
                points++;
            }
        }

        static bool Plausible(in Ellipse e) =>
            e.Major <= MaxHalfAxis && e.Minor >= MinHalfAxis && e.Minor >= e.Major * MinAxisRatio;

        uint Next()
        {
            random ^= random << 13; random ^= random >> 17; random ^= random << 5;
            return random;
        }

        float Score(out int count)
        {
            float score = 0;
            count = 0;
            for (int i = 0; i < points; i++)
            {
                float d = fit.Distance(px[i], py[i], out var nx, out var ny);
                // The edge must also face the right way: lashes and lid edges mostly do not.
                if (d >= Tolerance || nx * dirX[i] + ny * dirY[i] < 0.5f) continue;
                score += 1 - d * d / (Tolerance * Tolerance);
                inliers[count++] = i;
            }
            return score;
        }

        bool ChooseEllipse(int rounds, out Ellipse ellipse, out int count)
        {
            ellipse = default;
            count = 0;
            if (points < 8) return false;
            Ellipse best = default;
            float bestScore = 0;
            for (int round = 0; round <= rounds; round++)
            {
                // Round 0 uses every point; the others five points from five different stretches.
                if (round == 0)
                {
                    for (int i = 0; i < points; i++) inliers[i] = i;
                    if (!fit.Fit(px, py, inliers, points, out var all) || !Plausible(all)) continue;
                    bestScore = Score(out _);
                    best = all;
                    continue;
                }
                for (int k = 0; k < 5; k++)
                {
                    int low = k * points / 5, size = (k + 1) * points / 5 - low;
                    sample[k] = low + (int)(Next() % (uint)size);
                }
                if (round % 2 == 0)
                    for (int k = 0; k < 5; k++) sample[k] = (sample[k] + points / 10 * (round % 10 / 2)) % points;
                if (!fit.Fit(px, py, sample, 5, out var guess) || !Plausible(guess)) continue;
                float score = Score(out _);
                if (score > bestScore) { bestScore = score; best = guess; }
            }
            if (bestScore <= 0) return false;

            // Fit again on all points that agree, twice.
            ellipse = best;
            for (int pass = 0; pass < 3; pass++)
            {
                count = 0;
                float cos = (float)Math.Cos(ellipse.Angle), sin = (float)Math.Sin(ellipse.Angle);
                for (int i = 0; i < points; i++)
                    if (Near(ellipse, cos, sin, px[i], py[i], pass == 0 ? Tolerance : 1.3f)) inliers[count++] = i;
                if (!fit.Fit(px, py, inliers, count, out var refit) || !Plausible(refit)) return false;
                ellipse = refit;
            }
            return true;
        }

        static bool Near(in Ellipse e, float cos, float sin, float x, float y, float tolerance)
        {
            float dx = x - e.X, dy = y - e.Y;
            float u = dx * cos + dy * sin, v = -dx * sin + dy * cos;
            float q = (float)Math.Sqrt(u * u / (e.Major * e.Major) + v * v / (e.Minor * e.Minor));
            if (q < 1e-3f) return false;
            float radial = (float)Math.Sqrt(dx * dx + dy * dy) * Math.Abs(1 - 1 / q);
            return radial < tolerance;
        }

        Fitted Refine(float x, float y, float r, bool tracking = false)
        {
            var none = default(Fitted);
            int dark = DarkLevel(x, y, r);
            if (dark > 170) return none;

            CastRays(x, y, r, dark);
            if (!ChooseEllipse(tracking ? 20 : 60, out var ellipse, out _)) return none;

            // Look again from the better centre, then right across the outline.
            r = (float)Math.Sqrt(ellipse.Major * ellipse.Minor);
            dark = DarkLevel(ellipse.X, ellipse.Y, r * 0.7f);
            CastRays(ellipse.X, ellipse.Y, r, dark);
            if (!ChooseEllipse(tracking ? 12 : 40, out ellipse, out _)) return none;
            CastNormals(ellipse, dark);
            if (!ChooseEllipse(tracking ? 8 : 20, out ellipse, out var count)) return none;
            if (ellipse.X < 0 || ellipse.Y < 0 || ellipse.X >= width || ellipse.Y >= height) return none;

            float edge = 0, error = 0;
            float cos = (float)Math.Cos(ellipse.Angle), sin = (float)Math.Sin(ellipse.Angle);
            for (int i = 0; i < count; i++)
            {
                int p = inliers[i];
                edge += strength[p];
                float d = fit.Distance(px[p], py[p], out _, out _);
                error += d * d;
            }
            edge /= count;
            error = (float)Math.Sqrt(error / count);

            // How much of the inside is really dark.
            int darkInside = 0, total = 0;
            for (int ring = 1; ring <= 5; ring++)
                for (int k = 0; k < 16; k++)
                {
                    double t = (k + 0.5 * (ring % 2)) * Math.PI / 8;
                    float u = (float)Math.Cos(t) * ellipse.Major * ring * 0.17f;
                    float v = (float)Math.Sin(t) * ellipse.Minor * ring * 0.17f;
                    float sx = ellipse.X + u * cos - v * sin, sy = ellipse.Y + u * sin + v * cos;
                    if (!Inside(sx, sy) || mask[(int)(sy + 0.5f) * width + (int)(sx + 0.5f)] != 0) continue;
                    total++;
                    if (Sample(sx, sy) <= dark + InsideRise) darkInside++;
                }
            float openness = total > 8 ? (float)darkInside / total : 0;

            float confidence = Clamp((count / (float)Rays - 0.2f) / 0.45f) * Clamp((edge - 9) / 14f) *
                               Clamp(1 - (error - 0.6f) / 0.9f) * Clamp((openness - 0.5f) / 0.4f) *
                               // Very flat outlines are a pupil cut off by a lid or lashes.
                               Clamp((ellipse.Minor / ellipse.Major - 0.44f) / 0.16f);
            return new Fitted { Ok = true, Ellipse = ellipse, Confidence = confidence, Openness = openness, Dark = dark };
        }

        static float Clamp(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }
}
