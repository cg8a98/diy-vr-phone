using System;
using System.Collections.Generic;

namespace DiyVr.Eyes.Cameras
{
    /// <summary>One picture format a camera offers. Type is the UVC frame type (5 = YUYV, 7 = MJPEG).</summary>
    public struct StreamMode
    {
        public const int Yuyv = 5, Mjpeg = 7;
        public int Type, Width, Height, Fps;

        public StreamMode(int type, int width, int height, int fps) { Type = type; Width = width; Height = height; Fps = fps; }
        public override string ToString() => $"{(Type == Mjpeg ? "MJPEG" : "YUYV")} {Width}x{Height} {Fps} fps";
    }

    /// <summary>Picks small, fast, low-bandwidth formats: two cameras share one USB cable.</summary>
    public static class FormatChooser
    {
        public const int MaxFps = 60;

        /// <summary>"type:width:height:fps,fps;..." as the Java side reports it. Bad entries are skipped.</summary>
        public static List<StreamMode> Parse(string text)
        {
            var modes = new List<StreamMode>();
            foreach (var entry in (text ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var p = entry.Split(':');
                if (p.Length != 4 || !int.TryParse(p[0], out int type) || !int.TryParse(p[1], out int w) || !int.TryParse(p[2], out int h)) continue;
                if ((type != StreamMode.Yuyv && type != StreamMode.Mjpeg) || w <= 0 || h <= 0) continue;
                foreach (var f in p[3].Split(','))
                    if (int.TryParse(f, out int fps) && fps > 0) modes.Add(new StreamMode(type, w, h, fps));
            }
            return modes;
        }

        /// <summary>
        /// Best first. All modes up to 60 come before any faster one (some modules only offer 100 or 120 at a size; those
        /// are the fallback, slowest first). Up to 60 the order is: a size near 320x240 to 640x480; then the higher rate (up to 60); then MJPEG (needs far less of
        /// the cable); then the smaller picture. Only one rate per size and type is kept, the next entry is the fallback
        /// when a camera gives no picture.
        /// </summary>
        public static List<StreamMode> Rank(List<StreamMode> modes)
        {
            var usable = new List<StreamMode>(modes);
            usable.Sort((a, b) =>
            {
                bool aFast = a.Fps > MaxFps, bFast = b.Fps > MaxFps;
                int c = aFast.CompareTo(bFast);
                if (c == 0 && aFast) c = a.Fps.CompareTo(b.Fps);
                if (c == 0) c = SizeClass(a).CompareTo(SizeClass(b));
                if (c == 0) c = b.Fps.CompareTo(a.Fps);
                if (c == 0) c = (b.Type == StreamMode.Mjpeg).CompareTo(a.Type == StreamMode.Mjpeg);
                if (c == 0) c = (a.Width * a.Height).CompareTo(b.Width * b.Height);
                return c;
            });
            var result = new List<StreamMode>();
            foreach (var m in usable)
                if (!result.Exists(r => r.Type == m.Type && r.Width == m.Width && r.Height == m.Height)) result.Add(m);
            return result;
        }

        // 0 = in the wanted range, 1 = smaller, 2 = bigger
        static int SizeClass(StreamMode m)
        {
            int area = m.Width * m.Height;
            if (area > 640 * 480) return 2;
            return area >= 320 * 240 ? 0 : 1;
        }
    }
}
