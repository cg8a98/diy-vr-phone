using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>Installs the home menu tile. Nothing else is made until the owner opens it.</summary>
    public static class EyeBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            if (Application.isPlaying) RegisterTiles();
        }

        /// <summary>Safe to call twice.</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("tools.eyes", "Eye tracking", HomeMenu.GroupTools, 18,
                () => EyeService.ShortStatus,
                () => EyePanel.Toggle(), true);
        }
    }
}
