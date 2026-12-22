using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace DiyVr.Models
{
    public sealed class ModelEntry
    {
        public string Name;
        public string Path;
        public bool IsGlb;
        public long Bytes;
    }

    /// <summary>
    /// The last <see cref="Keep"/> models, in the app's private folder (never uploaded). File names are the owner's part
    /// names, so nothing here writes to the log.
    /// </summary>
    public sealed class ModelStore
    {
        public const string FolderName = "models";
        public const string IncomingFileName = "incoming.tmp";
        public const int Keep = 10;
        /// <summary>Added to a model's file name: the side file with its unit and tip.</summary>
        public const string ViewEnding = ".view";
        private const int MaxName = 40;

        private readonly string _dir;
        private readonly Func<DateTime> _now;

        public ModelStore(string rootDir, Func<DateTime> now = null)
        {
            _dir = Path.Combine(rootDir, FolderName);
            _now = now ?? (() => DateTime.UtcNow);
        }

        public string IncomingPath { get { return Path.Combine(_dir, IncomingFileName); } }

        public void PrepareIncoming()
        {
            Directory.CreateDirectory(_dir);
            if (File.Exists(IncomingPath)) File.Delete(IncomingPath);
        }

        public static bool IsGlb(byte[] head)
        {
            return head != null && head.Length >= 12 && head[0] == 'g' && head[1] == 'l' && head[2] == 'T' && head[3] == 'F';
        }

        /// <summary>A name that is safe as a file name, without its ending.</summary>
        public static string SafeName(string displayName)
        {
            string name = displayName ?? string.Empty;
            int slash = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
            name = name.Substring(slash + 1);
            if (name.EndsWith(".stl", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".glb", StringComparison.OrdinalIgnoreCase))
                name = name.Substring(0, name.Length - 4);
            var sb = new StringBuilder();
            foreach (char c in name)
                if (sb.Length < MaxName) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' || c == ' ' ? c : '_');
            string safe = sb.ToString().Trim();
            return safe.Length == 0 ? "model" : safe;
        }

        /// <summary>Checks the copied file and keeps it. The format is decided by what is inside, not by the name.</summary>
        public bool TryImport(string displayName, out ModelEntry entry, out string error)
        {
            entry = null;
            error = null;
            try
            {
                var file = new FileInfo(IncomingPath);
                if (!file.Exists) { error = "No file was copied."; return false; }
                if (file.Length > ModelLimits.MaxFileBytes) { file.Delete(); error = ModelLimits.TooBigText; return false; }
                var head = new byte[(int)Math.Min(512, file.Length)];
                using (var stream = file.OpenRead())
                {
                    int got = 0, n;
                    while (got < head.Length && (n = stream.Read(head, got, head.Length - got)) > 0) got += n;
                }
                bool glb = IsGlb(head);
                if (!glb && !StlParser.LooksLikeStl(head, file.Length))
                {
                    file.Delete();
                    error = "Not an STL or .glb, or it is damaged.";
                    return false;
                }
                string name = SafeName(displayName);
                string path = Path.Combine(_dir, name + (glb ? ".glb" : ".stl"));
                // The unit and tip stay for a new export of the same format, not for the other one.
                string other = Path.Combine(_dir, name + (glb ? ".stl" : ".glb"));
                File.Delete(other);
                File.Delete(other + ViewEnding);
                File.Delete(path);
                File.Move(IncomingPath, path);
                Touch(path);
                Trim();
                entry = new ModelEntry { Name = name, Path = path, IsGlb = glb, Bytes = new FileInfo(path).Length };
                return true;
            }
            catch (Exception)
            {
                error = "Could not keep the file."; // the exception text could contain the name
                return false;
            }
        }

        /// <summary>Newest used first.</summary>
        public List<ModelEntry> List()
        {
            var result = new List<ModelEntry>();
            try
            {
                if (!Directory.Exists(_dir)) return result;
                var files = new List<FileInfo>(new DirectoryInfo(_dir).GetFiles());
                files.RemoveAll(f => !f.Name.EndsWith(".stl", StringComparison.Ordinal) && !f.Name.EndsWith(".glb", StringComparison.Ordinal));
                files.Sort((a, b) => b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
                foreach (FileInfo f in files)
                    result.Add(new ModelEntry
                    {
                        Name = Path.GetFileNameWithoutExtension(f.Name), Path = f.FullName,
                        IsGlb = f.Name.EndsWith(".glb", StringComparison.Ordinal), Bytes = f.Length
                    });
            }
            catch (Exception) { /* an unreadable folder is an empty list */ }
            return result;
        }

        /// <summary>Marks a model as used now.</summary>
        public void Touch(string path)
        {
            try { File.SetLastWriteTimeUtc(path, _now()); }
            catch (Exception) { /* only the order suffers */ }
        }

        public bool Delete(string path)
        {
            try
            {
                // Only ever a file of this folder.
                string own = Path.Combine(_dir, Path.GetFileName(path ?? string.Empty));
                if (!File.Exists(own)) return false;
                File.Delete(own);
                File.Delete(own + ViewEnding);
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>Remembers how this model was last looked at. The scale is not kept: it always starts at 1:1.</summary>
        public void SaveView(string path, StlUnit unit, int tipSteps)
        {
            try
            {
                if (File.Exists(path)) File.WriteAllText(path + ViewEnding, (int)unit + " " + tipSteps);
            }
            catch (Exception) { /* it opens with the defaults next time */ }
        }

        /// <summary>Millimetres and no tip when nothing (or nonsense) was saved.</summary>
        public void LoadView(string path, out StlUnit unit, out int tipSteps)
        {
            unit = StlUnit.Millimetre;
            tipSteps = 0;
            try
            {
                if (!File.Exists(path + ViewEnding)) return;
                string[] parts = File.ReadAllText(path + ViewEnding).Split(' ');
                int u, t;
                if (parts.Length != 2 || !int.TryParse(parts[0], out u) || !int.TryParse(parts[1], out t)) return;
                if (u >= 0 && u <= (int)StlUnit.Metre) unit = (StlUnit)u;
                if (t >= 0 && t < 4) tipSteps = t;
            }
            catch (Exception) { }
        }

        private void Trim()
        {
            var all = List();
            for (int i = Keep; i < all.Count; i++) Delete(all[i].Path);
        }
    }
}
