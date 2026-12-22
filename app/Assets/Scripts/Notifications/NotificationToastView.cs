using System.Collections.Generic;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Draws the current toast low in view, 2 m ahead (the same depth as the other panels), and trails the head lazily:
    /// small head movements leave it where it is, big ones pull it along. Rebuilds the panel only when the toast changes.
    /// </summary>
    public sealed class NotificationToastView : MonoBehaviour
    {
        /// <summary>Distance ahead of the head, metres (see PanelPlacement).</summary>
        public const float Distance = PanelPlacement.LensPanelDistance;
        /// <summary>Height of the panel's centre below eye level, metres (about 17 degrees down).</summary>
        public const float Drop = 0.62f;

        private ToastQueue _queue;
        private Transform _head;
        private int _builtVersion = -1;
        private bool _snap = true;
        private GameObject _panel;
        private readonly List<Material> _materials = new List<Material>();
        private readonly Dictionary<string, Texture2D> _icons = new Dictionary<string, Texture2D>();
        private Quaternion _rotation = Quaternion.identity;

        public GameObject Panel { get { return _panel; } }

        public void Init(ToastQueue queue)
        {
            _queue = queue;
        }

        private float _nextHeadLookup;

        private void LateUpdate()
        {
            if (_queue == null) return;
            if (_queue.Current == null)
            {
                if (_panel != null) Clear();
                _snap = true; // next toast starts straight ahead
                _builtVersion = _queue.Version;
                return;
            }

            if (_head == null && Time.unscaledTime >= _nextHeadLookup)
            {
                _nextHeadLookup = Time.unscaledTime + 1f;
                var rig = FindFirstObjectByType<StereoRig>();
                if (rig != null) _head = rig.transform;
                else if (Camera.main != null) _head = Camera.main.transform;
                if (_head == null) return;
            }

            if (_queue.Version != _builtVersion || _panel == null) Rebuild();

            Quaternion target = LazyFollow.Level(_head.rotation);
            _rotation = _snap ? target : LazyFollow.Step(_rotation, target, Time.unscaledDeltaTime);
            _snap = false;
            transform.position = _head.position;
            transform.rotation = _rotation;
        }

        private void Rebuild()
        {
            Clear();
            NotificationItem item = _queue.Current;
            _builtVersion = _queue.Version;
            if (item == null) return;
            ToastLayout layout = ToastLayout.From(item);
            _panel = ToastBuilder.Build(layout, IconFor(item), _materials);
            _panel.transform.SetParent(transform, false);
            _panel.transform.localPosition = new Vector3(0f, -Drop, Distance);
            _panel.transform.localRotation = Quaternion.identity;
        }

        private Texture2D IconFor(NotificationItem item)
        {
            if (string.IsNullOrEmpty(item.Package)) return null;
            Texture2D tex;
            if (_icons.TryGetValue(item.Package, out tex)) return tex;
            byte[] raw = NotificationBridge.Instance.GetIcon(item.Package);
            if (raw != null && raw.Length == 32 * 32 * 4)
            {
                tex = new Texture2D(32, 32, TextureFormat.RGBA32, false);
                tex.LoadRawTextureData(raw);
                tex.Apply(false, true);
            }
            if (_icons.Count > 64) ClearIcons();
            _icons[item.Package] = tex; // null is remembered too: no icon for this app
            return tex;
        }

        private void Clear()
        {
            if (_panel != null) Destroy(_panel);
            _panel = null;
            for (int i = 0; i < _materials.Count; i++)
                if (_materials[i] != null) Destroy(_materials[i]);
            _materials.Clear();
        }

        private void ClearIcons()
        {
            foreach (var kv in _icons)
                if (kv.Value != null) Destroy(kv.Value);
            _icons.Clear();
        }

        private void OnDestroy()
        {
            Clear();
            ClearIcons();
        }
    }
}
