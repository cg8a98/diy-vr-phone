using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DiyVr.Jellyfin
{
    [Serializable] public class RecentServer { public string Url; public string Name; }

    /// <summary>What is remembered between runs. Lives only in the app's private folder; the token is in here, so this file never leaves the phone.</summary>
    [Serializable]
    public class StoredState
    {
        public string DeviceId;
        public string ServerUrl;
        public string ServerName;
        public string UserId;
        public string UserName;
        public string Token;
        public List<RecentServer> Recent = new List<RecentServer>();

        public bool SignedIn { get { return !string.IsNullOrEmpty(Token) && !string.IsNullOrEmpty(UserId) && !string.IsNullOrEmpty(ServerUrl); } }

        public void ClearSession() { Token = null; UserId = null; UserName = null; }

        public void Remember(string url, string name)
        {
            if (string.IsNullOrEmpty(url)) return;
            if (Recent == null) Recent = new List<RecentServer>();
            Recent.RemoveAll(r => r == null || r.Url == url);
            Recent.Insert(0, new RecentServer { Url = url, Name = name ?? string.Empty });
            if (Recent.Count > 5) Recent.RemoveRange(5, Recent.Count - 5);
        }
    }

    /// <summary>Reads and writes <see cref="StoredState"/> as one small file.</summary>
    public sealed class JellyfinStore
    {
        public const string FolderName = "jellyfin";
        public const string FileName = "state.json";

        public string FilePath { get; private set; }

        /// <summary><paramref name="privateRoot"/> is the app's private folder (on Android the internal files folder, which the backup rules exclude below "jellyfin").</summary>
        public JellyfinStore(string privateRoot) { FilePath = Path.Combine(Path.Combine(privateRoot, FolderName), FileName); }

        public StoredState Load()
        {
            try
            {
                if (File.Exists(FilePath))
                {
                    var s = JsonUtility.FromJson<StoredState>(File.ReadAllText(FilePath));
                    if (s != null)
                    {
                        if (s.Recent == null) s.Recent = new List<RecentServer>();
                        if (string.IsNullOrEmpty(s.DeviceId)) s.DeviceId = Guid.NewGuid().ToString("N");
                        return s;
                    }
                }
            }
            catch (Exception) { /* unreadable file: start fresh */ }
            return new StoredState { DeviceId = Guid.NewGuid().ToString("N") };
        }

        public bool Save(StoredState state)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, JsonUtility.ToJson(state));
                if (File.Exists(FilePath)) File.Delete(FilePath);
                File.Move(tmp, FilePath);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
