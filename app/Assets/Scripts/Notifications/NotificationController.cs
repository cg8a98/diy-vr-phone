using System;
using DiyVr.Home;
using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Runs the feature: collects notifications from the listener, keeps Do Not Disturb on while the app is in front
    /// (and restores it on pause, quit and after a crash) and feeds the toast view. Installs itself, see
    /// <see cref="NotificationBootstrap"/>.
    /// </summary>
    public sealed class NotificationController : MonoBehaviour
    {
        private const float PollSeconds = 0.25f;
        private const float AccessSeconds = 1f;
        private const float RebindSeconds = 10f;

        private DndStateMachine _dnd;
        private NotificationToastView _view;
        private float _poll, _access, _rebind;
        private bool _inFront = true;
        private bool _lastEnabled = true;

        private void Awake()
        {
            var bridge = NotificationBridge.Instance;
            _dnd = new DndStateMachine(bridge, bridge);
            // A crash may have left Do Not Disturb on: undo that before anything else.
            if (NotificationBridge.Supported) _dnd.RecoverOnStart();

            var viewGo = new GameObject("Notification Toast View");
            viewGo.transform.SetParent(transform, false);
            _view = viewGo.AddComponent<NotificationToastView>();
            _view.Init(VrNotifications.Hub.Toasts);
        }

        private void Start()
        {
            if (!NotificationBridge.Supported) return;
            NotificationBridge.Instance.SetAppInFront(true);
            _lastEnabled = VrNotifications.Enabled;
            RefreshAccess();
            ApplyDnd();
        }

        private void Update()
        {
            if (!NotificationBridge.Supported) return;
            float dt = Time.unscaledDeltaTime;
            VrNotifications.Hub.Toasts.Tick(dt);
            if (VrNotifications.Enabled != _lastEnabled)
            {
                _lastEnabled = VrNotifications.Enabled;
                ApplyDnd();
            }
            _dnd.Tick(dt);

            _access += dt;
            if (_access >= AccessSeconds)
            {
                _access = 0f;
                RefreshAccess();
            }

            _poll += dt;
            if (_poll >= PollSeconds)
            {
                _poll = 0f;
                Poll();
            }

            if (VrNotifications.ListenerAccess && !VrNotifications.ListenerConnected)
            {
                _rebind += dt;
                if (_rebind >= RebindSeconds)
                {
                    _rebind = 0f;
                    NotificationBridge.Instance.RequestRebind();
                }
            }
        }

        private void Poll()
        {
            if (!VrNotifications.ListenerAccess) return;
            try
            {
                string wire = NotificationBridge.Instance.Drain();
                if (string.IsNullOrEmpty(wire)) return;
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                var events = NotificationWire.Parse(wire);
                for (int i = 0; i < events.Count; i++) VrNotifications.Hub.Ingest(events[i], now);
            }
            catch (Exception)
            {
                // Never log the content; a bad batch is dropped.
            }
        }

        private void RefreshAccess()
        {
            var bridge = NotificationBridge.Instance;
            VrNotifications.ListenerAccess = bridge.ListenerAccessGranted();
            VrNotifications.ListenerConnected = bridge.ListenerConnected();
            bool dndAccess = bridge.HasAccess;
            bool changed = dndAccess != VrNotifications.DndAccess;
            VrNotifications.DndAccess = dndAccess;
            VrNotifications.DndStateNow = _dnd.State;
            if (changed && _inFront) ApplyDnd();
        }

        private void ApplyDnd()
        {
            if (!_inFront) return;
            if (VrNotifications.Enabled) _dnd.Engage();
            else _dnd.Restore();
            VrNotifications.DndStateNow = _dnd.State;
        }

        private void OnApplicationPause(bool paused)
        {
            if (!NotificationBridge.Supported || _dnd == null) return;
            _inFront = !paused;
            NotificationBridge.Instance.SetAppInFront(!paused);
            if (paused)
            {
                _dnd.Restore();
                VrNotifications.DndStateNow = _dnd.State;
            }
            else
            {
                RefreshAccess();
                ApplyDnd();
            }
        }

        private void OnApplicationQuit()
        {
            RestoreNow();
        }

        private void OnDestroy()
        {
            RestoreNow();
        }

        private void RestoreNow()
        {
            if (!NotificationBridge.Supported || _dnd == null) return;
            NotificationBridge.Instance.SetAppInFront(false);
            _dnd.Restore();
        }
    }

    /// <summary>Adds the notification feature when the first scene has loaded, without touching AppRoot.</summary>
    public static class NotificationBootstrap
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Init()
        {
            if (!Application.isPlaying) return;
            RegisterTiles();
            if (UnityEngine.Object.FindFirstObjectByType<NotificationController>() != null) return;
            var go = new GameObject("Notifications");
            go.AddComponent<NotificationController>();
        }

        /// <summary>Home menu tiles (safe to call twice: tiles with the same id are replaced).</summary>
        public static void RegisterTiles()
        {
            HomeMenu.Register("view.notifications", "Phone notifications", HomeMenu.GroupView, 16,
                () => VrNotifications.ShortStatus,
                () => VrNotifications.MenuSelect());
            HomeMenu.Register("view.notifications.hidetext", "Hide message text", HomeMenu.GroupView, 17,
                () => VrNotifications.HideText ? "On" : "Off",
                () => VrNotifications.ToggleHideText());
        }
    }
}
