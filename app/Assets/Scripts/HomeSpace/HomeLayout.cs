using System;
using System.Collections.Generic;
using System.IO;
using DiyVr.Room;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>
    /// Where one thing (a window or a panel) sits. Kept twice: relative to the head position and yaw at the moment home space
    /// opened (always), and relative to the room frame made by the wall markers (only when that was known).
    /// </summary>
    [Serializable]
    public sealed class LayoutItem
    {
        /// <summary>Package name for a window, empty for a panel.</summary>
        public string package = string.Empty;
        public float width;
        public float pitch;
        public bool hasHead;
        public Vector3 headPos;
        public float headYaw;
        public bool hasRoom;
        public Vector3 roomPos;
        public float roomYaw;

        public bool IsSet { get { return hasHead || hasRoom; } }

        /// <summary>
        /// Remembers a world pose. <paramref name="anchor"/> is the head at opening time, <paramref name="room"/> the room
        /// frame or null when unknown (then the old room pose is dropped: it no longer matches where the thing is).
        /// </summary>
        public void Capture(Vector3 position, float yaw, RoomPose anchor, RoomPose? room)
        {
            hasHead = true;
            headPos = anchor.WorldToRoom(position);
            headYaw = Mathf.DeltaAngle(anchor.YawDegrees, yaw);
            hasRoom = false;
            roomPos = Vector3.zero;
            roomYaw = 0f;
            if (room.HasValue) CaptureRoom(position, yaw, room.Value);
        }

        public void CaptureRoom(Vector3 position, float yaw, RoomPose room)
        {
            hasRoom = true;
            roomPos = room.WorldToRoom(position);
            roomYaw = Mathf.DeltaAngle(room.YawDegrees, yaw);
        }

        /// <summary>The world pose now: from the room frame when both know it, else from the anchor. False when neither can.</summary>
        public bool TryResolve(RoomPose anchor, RoomPose? room, out Vector3 position, out float yaw)
        {
            if (hasRoom && room.HasValue)
            {
                position = room.Value.RoomToWorld(roomPos);
                yaw = room.Value.YawDegrees + roomYaw;
                return true;
            }
            if (hasHead)
            {
                position = anchor.RoomToWorld(headPos);
                yaw = anchor.YawDegrees + headYaw;
                return true;
            }
            position = Vector3.zero;
            yaw = 0f;
            return false;
        }

        public void ForgetPose() { hasHead = false; hasRoom = false; pitch = 0f; }
    }

    /// <summary>The saved home space: the open app windows and the two panels. Private file on the phone, never sent anywhere.</summary>
    [Serializable]
    public sealed class HomeLayout
    {
        public const int CurrentVersion = 1;
        public const string FileName = "home-space.json";
        public const int MaxWindows = 3;
        private const float MaxValue = 720f;

        public int version = CurrentVersion;
        public List<LayoutItem> windows = new List<LayoutItem>();
        public LayoutItem info = new LayoutItem();
        public LayoutItem notifications = new LayoutItem();

        public LayoutItem Find(string package)
        {
            for (int i = 0; i < windows.Count; i++) if (windows[i].package == package) return windows[i];
            return null;
        }

        public LayoutItem GetOrAdd(string package)
        {
            LayoutItem item = Find(package);
            if (item != null) return item;
            item = new LayoutItem { package = package };
            windows.Add(item);
            while (windows.Count > MaxWindows) windows.RemoveAt(0);
            return item;
        }

        public bool Remove(string package)
        {
            LayoutItem item = Find(package);
            return item != null && windows.Remove(item);
        }

        public string ToJson() { return JsonUtility.ToJson(this, true); }

        /// <summary>Never throws: a broken, empty, older or newer file gives an empty layout; broken entries are dropped.</summary>
        public static HomeLayout FromJson(string json)
        {
            HomeLayout layout = null;
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    // version starts at 0 here so that a file without one is rejected.
                    layout = new HomeLayout { version = 0 };
                    JsonUtility.FromJsonOverwrite(json, layout);
                }
                catch (Exception) { layout = null; }
            }
            if (layout == null || layout.version != CurrentVersion) return new HomeLayout();
            if (layout.info == null || !Sane(layout.info)) layout.info = new LayoutItem();
            if (layout.notifications == null || !Sane(layout.notifications)) layout.notifications = new LayoutItem();
            var good = new List<LayoutItem>();
            if (layout.windows != null)
                foreach (LayoutItem w in layout.windows)
                {
                    if (w == null || string.IsNullOrEmpty(w.package) || !Sane(w) || good.Count >= MaxWindows) continue;
                    if (good.Exists(g => g.package == w.package)) continue;
                    good.Add(w);
                }
            layout.windows = good;
            return layout;
        }

        private static bool Sane(LayoutItem i)
        {
            return Sane(i.headPos) && Sane(i.roomPos) && Sane(i.headYaw) && Sane(i.roomYaw) && Sane(i.pitch) && Sane(i.width);
        }

        private static bool Sane(Vector3 v) { return Sane(v.x) && Sane(v.y) && Sane(v.z); }

        // Positions are metres, angles degrees: anything beyond a few turns or a large building is a broken file.
        private static bool Sane(float f) { return !float.IsNaN(f) && Mathf.Abs(f) <= MaxValue; }

        public static HomeLayout Load(string path)
        {
            try { return File.Exists(path) ? FromJson(File.ReadAllText(path)) : new HomeLayout(); }
            catch (Exception) { return new HomeLayout(); }
        }

        /// <summary>Writes through a temporary file so a crash cannot leave half a file. False when it could not be written.</summary>
        public bool Save(string path)
        {
            try
            {
                string temp = path + ".tmp";
                File.WriteAllText(temp, ToJson());
                if (File.Exists(path)) File.Delete(path);
                File.Move(temp, path);
                return true;
            }
            catch (Exception) { return false; }
        }
    }
}
