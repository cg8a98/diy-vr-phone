using System;
using System.IO;
using System.Text;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// The trial's log file: time, Android version, step results and error texts only. Never app content, never pictures.
    /// Kept small (the file restarts after 64 KB). Never throws.
    /// </summary>
    public sealed class TrialLog
    {
        public const int MaxBytes = 64 * 1024;
        private readonly string _path;
        private readonly StringBuilder _recent = new StringBuilder();

        public TrialLog(string path) { _path = path; }

        public string Path { get { return _path; } }

        public void Write(string line)
        {
            if (string.IsNullOrEmpty(_path) || line == null) return;
            try
            {
                string text = DateTime.Now.ToString("HH:mm:ss") + " " + line.Replace('\n', ' ').Replace('\r', ' ') + "\n";
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxBytes) File.Delete(_path);
                File.AppendAllText(_path, text);
            }
            catch (Exception)
            {
                // A full disk or a missing folder must never stop the trial.
            }
        }

        public void WriteStep(StepReport r)
        {
            Write("step " + r.Step + " " + r.State.ToString().ToLowerInvariant() + ": " + r.Text);
        }
    }
}
