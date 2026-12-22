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

        /// <summary>Home menu tiles in the Room group (safe to call twice).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("room.reskin", "Re-skin my room", HomeMenu.GroupRoom, 60,
                () => RoomReskin.Status,
                () => RoomReskin.Toggle(),
                true);
            HomeMenu.Register("room.reskin.theme", "Re-skin theme", HomeMenu.GroupRoom, 70,
                () => RoomReskin.ThemeName,
                () => RoomReskin.NextTheme());
        }
    }
}
