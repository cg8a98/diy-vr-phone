using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DiyVr.Movies
{
    public struct SubtitleCue
    {
        public double Start;
        public double End;
        public string Text;
    }

    /// <summary>A list of timed subtitle lines for a sidecar .srt / .vtt file. Embedded subtitles come from the player already timed.</summary>
    public sealed class SubtitleTrack
    {
        private readonly List<SubtitleCue> _cues = new List<SubtitleCue>();
        private int _lastIndex;

        public int Count { get { return _cues.Count; } }
        /// <summary>Seconds added to the video time before looking up the line (positive = subtitles appear earlier).</summary>
        public double OffsetSeconds { get; set; }

        public SubtitleTrack(IEnumerable<SubtitleCue> cues)
        {
            if (cues != null) _cues.AddRange(cues);
            _cues.Sort((a, b) => a.Start.CompareTo(b.Start));
        }

        /// <summary>The text to show at <paramref name="seconds"/>, or an empty string. Overlapping lines are joined.</summary>
        public string TextAt(double seconds)
        {
            double t = seconds + OffsetSeconds;
            if (_cues.Count == 0) return string.Empty;
            // Fast path: playback moves forward, so start the search near the last hit; fall back to a binary search after a seek.
            int i = _lastIndex;
            if (i >= _cues.Count || _cues[i].Start > t) i = FirstStartingAfter(t) - 1;
            else while (i + 1 < _cues.Count && _cues[i + 1].Start <= t) i++;
            _lastIndex = Math.Max(0, i);
            string result = string.Empty;
            // Cues are sorted by start; look back a few for overlaps.
            for (int k = Math.Max(0, i - 3); k <= i && k >= 0; k++)
            {
                SubtitleCue c = _cues[k];
                if (t >= c.Start && t < c.End)
                    result = result.Length == 0 ? c.Text : result + "\n" + c.Text;
            }
            return result;
        }

        private int FirstStartingAfter(double t)
        {
            int lo = 0, hi = _cues.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (_cues[mid].Start <= t) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
    }

    /// <summary>Reads SubRip (.srt) and WebVTT (.vtt) text.</summary>
    public static class SubtitleParser
    {
        private static readonly Regex Timing = new Regex(
            @"(?:(\d+):)?(\d{1,2}):(\d{2})[,.](\d{1,3})\s*-->\s*(?:(\d+):)?(\d{1,2}):(\d{2})[,.](\d{1,3})",
            RegexOptions.Compiled);
        private static readonly Regex Tags = new Regex(@"<[^>]*>|\{\\[^}]*\}", RegexOptions.Compiled);

        public static SubtitleTrack Parse(string text)
        {
            var cues = new List<SubtitleCue>();
            if (string.IsNullOrEmpty(text)) return new SubtitleTrack(cues);
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            int i = 0;
            while (i < lines.Length)
            {
                Match m = Timing.Match(lines[i]);
                if (!m.Success) { i++; continue; }
                double start = ToSeconds(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
                double end = ToSeconds(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value);
                i++;
                var sb = new StringBuilder();
                while (i < lines.Length && lines[i].Trim().Length > 0)
                {
                    if (sb.Length > 0) sb.Append('\n');
                    sb.Append(Tags.Replace(lines[i], string.Empty).Trim());
                    i++;
                }
                if (sb.Length > 0 && end > start) cues.Add(new SubtitleCue { Start = start, End = end, Text = sb.ToString() });
            }
            return new SubtitleTrack(cues);
        }

        private static double ToSeconds(string h, string m, string s, string ms)
        {
            double hours = h.Length == 0 ? 0 : double.Parse(h, CultureInfo.InvariantCulture);
            double millis = double.Parse(ms.PadRight(3, '0'), CultureInfo.InvariantCulture);
            return hours * 3600 + double.Parse(m, CultureInfo.InvariantCulture) * 60 + double.Parse(s, CultureInfo.InvariantCulture) + millis / 1000.0;
        }
    }
}
