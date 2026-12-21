using System;
using System.Globalization;
using System.IO;

namespace DiyVr.Room
{
    /// <summary>
    /// Keeps the worked-out play area in the app's private storage so the next start is instant. The area is
    /// computed in the scan's own frame, so the key is the scan file (name, size, time) and the method version: a
    /// new alignment only moves the scan and never changes the result, so it does not need a new entry. Never
    /// leaves the phone, never committed.
    /// </summary>
    public sealed class PlayAreaCache
    {
        public const string FolderName = "boundary";
        private readonly string _dir;

        public PlayAreaCache(string rootDir)
        {
            _dir = Path.Combine(rootDir, FolderName);
        }

        public string DirectoryPath { get { return _dir; } }

        /// <summary>Text that identifies the scan file and the method.</summary>
        public static string KeyFor(string scanName, long fileBytes, long fileTicks)
        {
            return string.Format(CultureInfo.InvariantCulture, "v{0}|{1}|{2}|{3}", PlayAreaSettings.Version, scanName ?? string.Empty, fileBytes, fileTicks);
        }

        public string PathFor(string key)
        {
            return Path.Combine(_dir, "area-" + Hash(key) + ".bin");
        }

        public PlayArea TryLoad(string key)
        {
            try
            {
                string path = PathFor(key);
                if (!File.Exists(path)) return null;
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream))
                    return PlayArea.Read(reader, key);
            }
            catch (Exception)
            {
                return null;
            }
        }

        public bool TrySave(string key, PlayArea area)
        {
            try
            {
                Directory.CreateDirectory(_dir);
                string path = PathFor(key);
                string tmp = path + ".tmp";
                using (var stream = File.Create(tmp))
                using (var writer = new BinaryWriter(stream))
                    area.Write(writer, key);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>64-bit FNV-1a as hex: a short file name that does not reveal the scan's name.</summary>
        public static string Hash(string text)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < text.Length; i++)
            {
                h ^= text[i];
                h *= 1099511628211UL;
            }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
