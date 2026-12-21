using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>
    /// Writes the thermal session log (numbers only) to the app's private storage, one file per app start,
    /// size-capped, newest <see cref="ThermalCsv.KeepFiles"/> kept. Never throws; if storage fails it quietly stops.
    /// </summary>
    public sealed class ThermalSessionLog
    {
        private readonly StringBuilder _sb = new StringBuilder(128);
        private readonly string _folder;
        private string _path;
        private long _bytes;
        private double _startTime;
        private bool _failed, _started;

        public ThermalSessionLog(string folder)
        {
            _folder = folder;
        }

        public bool IsActive { get { return _started && !_failed; } }
        public string Path { get { return _path; } }
        public long Bytes { get { return _bytes; } }

        public static string DefaultFolder()
        {
            return System.IO.Path.Combine(Application.persistentDataPath, "thermal-logs");
        }

        public void Start(double now)
        {
            _startTime = now;
            _started = true;
            try
            {
                Directory.CreateDirectory(_folder);
                var names = Directory.GetFiles(_folder);
                for (int i = 0; i < names.Length; i++) names[i] = System.IO.Path.GetFileName(names[i]);
                // Keep one fewer than the limit so that, with the new file, the limit holds.
                foreach (string old in ThermalCsv.FilesToDelete(names, ThermalCsv.KeepFiles - 1))
                    File.Delete(System.IO.Path.Combine(_folder, old));

                _path = System.IO.Path.Combine(_folder, ThermalCsv.FileName(DateTime.UtcNow));
                string head = ThermalCsv.Header + "\n";
                File.WriteAllText(_path, head);
                _bytes = head.Length;
            }
            catch (Exception)
            {
                _failed = true;
            }
        }

        public void AddRow(double now, int level, int status, float headroom, float batteryC, float fps, bool simulated)
        {
            if (!IsActive || _bytes >= ThermalCsv.MaxFileBytes) return;
            _sb.Length = 0;
            ThermalCsv.AppendRow(_sb, now - _startTime, level, status, headroom, batteryC, fps, simulated);
            try
            {
                File.AppendAllText(_path, _sb.ToString());
                _bytes += _sb.Length;
            }
            catch (Exception)
            {
                _failed = true;
            }
        }
    }
}
