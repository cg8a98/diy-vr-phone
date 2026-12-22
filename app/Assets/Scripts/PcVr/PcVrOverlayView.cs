using System.Collections.Generic;
using DiyVr.Home;
using DiyVr.Passthrough;
using DiyVr.Stereo;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.PcVr
{
    /// <summary>
    /// While the PC picture is shown, each eye camera draws only its video rectangle, the camera view quad (when tracking is
    /// lost) and the things that must stay visible: boundary grid, depth warnings, menus and panels, notifications, pointer and
    /// our own warning text. Those are moved to their own layer; everything else (scan, planes, room theme, objects) is not drawn.
    /// Layers and camera masks are put back afterwards.
    /// </summary>
    public sealed class PcVrOverlayView
    {
        public const int LeftVideoLayer = 25, RightVideoLayer = 26, OverlayLayer = 27;
        private const float RescanSeconds = 0.5f, MenuRescanSeconds = 0.15f;

        // Object names used by the boundary (BoundaryVisuals), depth warnings (DepthWarningVisuals), toasts and the pointer.
        private static readonly string[] KeepNames = { "Boundary Wall", "Depth Warning", "Notification Toast", "GazeReticle" };

        private readonly Dictionary<GameObject, int> _moved = new Dictionary<GameObject, int>();
        // Objects already found not to be kept: reading names again on every scan made garbage.
        private readonly HashSet<int> _rejected = new HashSet<int>();
        private Camera _left, _right;
        private float _nextScan;

        public static int Mask(bool left)
        {
            return (1 << OverlayLayer) | (1 << (left ? LeftVideoLayer : RightVideoLayer))
                | (1 << (left ? PassthroughLayout.LeftLayer : PassthroughLayout.RightLayer));
        }

        public static bool ShouldKeep(Transform t)
        {
            for (; t != null; t = t.parent)
            {
                for (int i = 0; i < KeepNames.Length; i++)
                    if (t.name == KeepNames[i]) return true;
                if (t.GetComponent<UiPanel>() != null) return true;
            }
            return false;
        }

        /// <summary>Call every frame while the picture is shown (cameras can be rebuilt at any time).</summary>
        public void Apply(StereoRig rig, float now)
        {
            if (rig == null) return;
            _left = rig.LeftEye;
            _right = rig.RightEye;
            if (_left != null && _left.cullingMask != Mask(true)) _left.cullingMask = Mask(true);
            if (_right != null && _right.cullingMask != Mask(false)) _right.cullingMask = Mask(false);
            if (now < _nextScan) return;
            _nextScan = now + (HomeMenu.IsOpen ? MenuRescanSeconds : RescanSeconds);
            Renderer[] all = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
            for (int i = 0; i < all.Length; i++)
            {
                GameObject go = all[i].gameObject;
                if (go.layer == OverlayLayer || go.layer >= LeftVideoLayer || _rejected.Contains(go.GetInstanceID())) continue;
                if (!ShouldKeep(go.transform)) { _rejected.Add(go.GetInstanceID()); continue; }
                _moved[go] = go.layer;
                go.layer = OverlayLayer;
            }
        }

        public void Restore()
        {
            foreach (var pair in _moved)
                if (pair.Key != null) pair.Key.layer = pair.Value;
            _moved.Clear();
            _rejected.Clear();
            const int normal = ~(1 << StereoRig.CompositeLayer);
            if (_left != null) _left.cullingMask = PassthroughLayout.EyeCullingMask(normal, true);
            if (_right != null) _right.cullingMask = PassthroughLayout.EyeCullingMask(normal, false);
            _left = _right = null;
            _nextScan = 0f;
        }
    }
}
