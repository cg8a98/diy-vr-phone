using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Models
{
    /// <summary>The public way to the model viewer: <see cref="Toggle"/>, <see cref="IsOn"/>, <see cref="Status"/>, <see cref="Close"/>.</summary>
    public static class Models
    {
        public const string TileId = "apps.models";
        private static ModelViewer _viewer;

        /// <summary>True while the model panel is open.</summary>
        public static bool IsOn { get { return _viewer != null && _viewer.PanelOpen; } }

        /// <summary>At most 19 characters (home menu tile).</summary>
        public static string Status { get { return _viewer != null ? _viewer.Status : "None open"; } }

        /// <summary>Opens or closes the panel. A part that is shown stays.</summary>
        public static void Toggle()
        {
            if (IsOn) _viewer.ClosePanel();
            else Ensure().Open();
        }

        /// <summary>Removes the part and the panels.</summary>
        public static void Close()
        {
            if (_viewer == null) return;
            _viewer.Teardown();
            ModelScene.Kill(_viewer.gameObject);
            _viewer = null;
        }

        private static ModelViewer Ensure()
        {
            if (_viewer == null)
                _viewer = ModelViewer.Create(new ModelStore(Application.persistentDataPath), new ModelPicker());
            return _viewer;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { _viewer = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (Application.isPlaying) Register();
        }

        /// <summary>Home menu tile. Safe to call twice.</summary>
        public static void Register()
        {
            HomeMenu.Register(TileId, "3D models", HomeMenu.GroupApps, 40, () => Status, Toggle, true);
        }
    }
}
