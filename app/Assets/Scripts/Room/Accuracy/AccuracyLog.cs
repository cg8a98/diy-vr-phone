using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Check C. One small file in the app's private storage: every app start (once the tool has been used) and, per scan,
    /// the latest position check of each start. Never leaves the phone, never logged.
    /// </summary>
    public sealed class AccuracyLog
    {
        public const string FileName = "scan-accuracy.json";
        public const int ShownStarts = 5;
        private const int KeepStarts = 30;

        [Serializable]
        public sealed class StartEntry { public long id; public string date; }

        [Serializable]
        public sealed class RunEntry
        {
            public string scan;
            public long start;
            public string date;
            public float x, y, z; // scan error in metres (right, up, forward of the first wall)
            public float turn;    // degrees
        }

        [Serializable]
        public sealed class FileData
        {
            public int version = 1;
            public List<StartEntry> starts = new List<StartEntry>();
            public List<RunEntry> runs = new List<RunEntry>();
        }

        /// <summary>One line of the "last 5 starts" list.</summary>
        public struct Line
        {
            public string Date;
            public bool HasResult;
            public bool Passed;
            public float ShiftMeters;
            public float TurnDegrees;
        }

        private readonly string _path;
        private readonly long _sessionId;
        private FileData _data = new FileData();

        public AccuracyLog(string path, long sessionId)
        {
            _path = path;
            _sessionId = sessionId;
            Load();
        }

        public bool FileExists { get { return File.Exists(_path); } }
        public long SessionId { get { return _sessionId; } }

        /// <summary>Adds this app start to the list (once). Returns false if saving failed.</summary>
        public bool RegisterStart(string date)
        {
            for (int i = 0; i < _data.starts.Count; i++) if (_data.starts[i].id == _sessionId) return true;
            _data.starts.Add(new StartEntry { id = _sessionId, date = date });
            while (_data.starts.Count > KeepStarts) _data.starts.RemoveAt(0);
            return Save();
        }

        /// <summary>Stores the position check for this start (replaces the earlier one of this start and scan).</summary>
        public bool Record(string scanKey, string date, Vector3 errorMeters, float turnDegrees)
        {
            RegisterStartQuiet(date);
            RunEntry e = null;
            for (int i = 0; i < _data.runs.Count; i++)
                if (_data.runs[i].scan == scanKey && _data.runs[i].start == _sessionId) { e = _data.runs[i]; break; }
            if (e == null) { e = new RunEntry { scan = scanKey, start = _sessionId }; _data.runs.Add(e); }
            e.date = date;
            e.x = errorMeters.x; e.y = errorMeters.y; e.z = errorMeters.z;
            e.turn = turnDegrees;
            // Keep the file small: drop runs of starts that are no longer listed.
            long oldest = _data.starts.Count > 0 ? _data.starts[0].id : 0;
            _data.runs.RemoveAll(r => r.start < oldest);
            return Save();
        }

        private void RegisterStartQuiet(string date)
        {
            for (int i = 0; i < _data.starts.Count; i++) if (_data.starts[i].id == _sessionId) return;
            _data.starts.Add(new StartEntry { id = _sessionId, date = date });
            while (_data.starts.Count > KeepStarts) _data.starts.RemoveAt(0);
        }

        /// <summary>The last (up to) five starts, oldest first, with this scan's result for each.</summary>
        public void LastStarts(string scanKey, List<Line> into)
        {
            into.Clear();
            int from = Math.Max(0, _data.starts.Count - ShownStarts);
            for (int i = from; i < _data.starts.Count; i++)
            {
                StartEntry s = _data.starts[i];
                var line = new Line { Date = s.date };
                for (int r = 0; r < _data.runs.Count; r++)
                {
                    RunEntry e = _data.runs[r];
                    if (e.scan != scanKey || e.start != s.id) continue;
                    line.HasResult = true;
                    line.ShiftMeters = new Vector3(e.x, e.y, e.z).magnitude;
                    line.TurnDegrees = e.turn;
                    line.Passed = Correction.Passes(line.ShiftMeters, line.TurnDegrees);
                    break;
                }
                into.Add(line);
            }
        }

        /// <summary>"5 of 5 passed" when done, otherwise how far along.</summary>
        public static string SummaryText(List<Line> lines)
        {
            int passed = 0;
            for (int i = 0; i < lines.Count; i++) if (lines[i].HasResult && lines[i].Passed) passed++;
            if (lines.Count < ShownStarts) return passed + " of " + lines.Count + " starts passed (need " + ShownStarts + " starts in a row)";
            return passed + " of " + ShownStarts + " passed" + (passed == ShownStarts ? ": DONE" : "");
        }

        public static string LineText(int number, Line l)
        {
            string head = number + ". " + l.Date + "  ";
            if (!l.HasResult) return head + "no position check";
            return head + (l.ShiftMeters * 100f).ToString("0.0", CultureInfo.InvariantCulture) + " cm, "
                + Mathf.Abs(l.TurnDegrees).ToString("0.0", CultureInfo.InvariantCulture) + " deg  " + (l.Passed ? "OK" : "TOO FAR");
        }

        private bool Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(_path, JsonUtility.ToJson(_data, true));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void Load()
        {
            _data = new FileData();
            try
            {
                if (!File.Exists(_path)) return;
                FileData read = JsonUtility.FromJson<FileData>(File.ReadAllText(_path));
                if (read != null && read.starts != null && read.runs != null) _data = read;
            }
            catch (Exception)
            {
                _data = new FileData();
            }
        }
    }
}
