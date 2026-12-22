using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Adds the re-skin (ticket 3.8) and its hand probe when the first scene has loaded, without touching AppRoot. The re-skin itself stays off until the tile is picked.</summary>
    public static class ReskinBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (Object.FindFirstObjectByType<ReskinController>() == null)
                new GameObject("Room Reskin").AddComponent<ReskinController>();
            if (Object.FindFirstObjectByType<ReskinHandProbe>() == null)
                new GameObject("Reskin Hand Probe").AddComponent<ReskinHandProbe>();
        }

        /// <summary>The re-skin status cut down to what a tile can show.</summary>
        public static string TileText(string status)
        {
            if (status == null) return string.Empty;
            if (status == RoomReskin.NotReadyText) return "Needs a scan";
            if (status.StartsWith("Done: ")) return "Done in " + status.Substring(status.LastIndexOf(' ') + 1);
            if (status.EndsWith("(paused, camera view)")) return "Paused (camera)";
            if (status.StartsWith("Re-skin stopped")) return "Stopped";
            if (status.StartsWith("No free floor")) return "No free floor";
            if (status.StartsWith("The scan has no meshes")) return "Scan has no mesh";
            if (status.StartsWith("Re-skin: theme shader")) return "Shader missing";
            return status;
        }

        /// <summary>Home menu tiles in the Room group (safe to call twice).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("room.reskin", "Re-skin my room", HomeMenu.GroupRoom, 60,
                () => TileText(RoomReskin.Status),
                () => RoomReskin.Toggle(),
                true);
            HomeMenu.Register("room.reskin.theme", "Re-skin theme", HomeMenu.GroupRoom, 70,
                () => RoomReskin.ThemeName,
                () => RoomReskin.NextTheme());
        }
    }
}
