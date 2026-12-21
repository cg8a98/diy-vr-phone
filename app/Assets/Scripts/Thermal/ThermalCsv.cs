using System;
using System.Globalization;
using System.Text;

namespace DiyVr.Thermal
{
    /// <summary>
    /// Text format of the thermal session log (numbers only) and the clean-up rule for old log files. Pure.
    /// Columns: seconds since start, level, android status code (-1 unknown), headroom (empty = unknown),
    /// battery degrees C (empty = unknown), frames per second, hand rate per second, picture percent,
    /// simulated (1 while "simulate heat" is active).
    /// </summary>
    public static class ThermalCsv
    {
        public const string Header = "seconds,level,status,headroom,battery_c,fps,hands_per_s,picture_pct,simulated";
        public const string FilePrefix = "thermal-";
        public const string FileSuffix = ".csv";
        /// <summary>A log file stops growing at this size.</summary>
        public const int MaxFileBytes = 120 * 1024;
        public const int KeepFiles = 5;

        /// <summary>Appends one row (with trailing newline) to <paramref name="sb"/>.</summary>
        public static void AppendRow(StringBuilder sb, double seconds, int level, int status, float headroom,
            float batteryC, float fps, bool simulated)
        {
            var c = CultureInfo.InvariantCulture;
            sb.Append(seconds.ToString("0", c)).Append(',')
              .Append(level.ToString(c)).Append(',')
              .Append(status.ToString(c)).Append(',');
            if (!float.IsNaN(headroom) && !float.IsInfinity(headroom)) sb.Append(headroom.ToString("0.00", c));
            sb.Append(',');
            if (!float.IsNaN(batteryC) && !float.IsInfinity(batteryC)) sb.Append(batteryC.ToString("0.0", c));
            sb.Append(',')
              .Append(fps.ToString("0.0", c)).Append(',')
              .Append(ThermalLevels.HandRate(level).ToString(c)).Append(',')
              .Append(((int)(ThermalLevels.ResolutionScale(level) * 100f + 0.5f)).ToString(c)).Append(',')
              .Append(simulated ? '1' : '0').Append('\n');
        }

        /// <summary>File name for a session started at the given time (UTC).</summary>
        public static string FileName(DateTime utc)
        {
            return FilePrefix + utc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + FileSuffix;
        }

        /// <summary>
        /// Which of the given file names (names only, no folders) to delete so that only the newest
        /// <paramref name="keep"/> log files remain. Names that are not log files are never returned.
        /// File names sort by date, so a plain text sort finds the oldest.
        /// </summary>
        public static string[] FilesToDelete(string[] names, int keep)
        {
            if (names == null) return new string[0];
            var logs = new System.Collections.Generic.List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                string n = names[i];
                if (n != null && n.StartsWith(FilePrefix, StringComparison.Ordinal)
                    && n.EndsWith(FileSuffix, StringComparison.Ordinal))
                    logs.Add(n);
            }
            logs.Sort(StringComparer.Ordinal);
            int extra = logs.Count - Math.Max(0, keep);
            if (extra <= 0) return new string[0];
            return logs.GetRange(0, extra).ToArray();
        }
    }
}
