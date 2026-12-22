using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>
    /// Phone notifications inside the headset (ticket VH.1). Public API for the home menu and other features:
    /// IsAvailable, Status, RequestAccess(), History, Changed, Toggle(). Nothing here opens a settings page by itself.
    /// If a permission is missing or the phone is not Android, the feature stays quiet and Status says why.
    /// Notification text lives in memory only: never saved, logged or sent anywhere.
    /// </summary>
    public static class VrNotifications
    {
        private const string HideKey = "diyvr.notifications.hidetext";
        private const string EnabledKey = "diyvr.notifications.enabled";

        /// <summary>The logic behind it all (history and toast queue). Exposed for tests and the toast view.</summary>
        public static readonly NotificationHub Hub = new NotificationHub(NotificationBridge.OwnPackage);

        // Refreshed about once a second by NotificationController.
        internal static bool ListenerAccess;
        internal static bool DndAccess;
        internal static bool ListenerConnected;
        internal static DndState DndStateNow = DndState.Idle;
        internal static bool EnabledFlag = true;
        private static bool _loaded;

        /// <summary>Raised when the history changes (new, updated, removed or cleared).</summary>
        public static event Action Changed
        {
            add { Hub.History.Changed += value; }
            remove { Hub.History.Changed -= value; }
        }

        /// <summary>Last 50 notifications, newest first. In memory only.</summary>
        public static IReadOnlyList<NotificationItem> History { get { return Hub.History.Items; } }

        /// <summary>The feature switch the owner controls (Toggle). Default on.</summary>
        public static bool Enabled
        {
            get
            {
                if (!_loaded) LoadEnabled();
                return EnabledFlag;
            }
        }

        /// <summary>True when notifications can reach the headset now: on the phone, switched on, notification access granted.</summary>
        public static bool IsAvailable
        {
            get { return NotificationBridge.Supported && Enabled && ListenerAccess; }
        }

        /// <summary>One plain sentence about what works and what is missing.</summary>
        public static string Status
        {
            get { return BuildStatus(NotificationBridge.Supported, Enabled, ListenerAccess, ListenerConnected, DndAccess, DndStateNow); }
        }

        /// <summary>A few words for the home menu tile (<see cref="Status"/> is a whole sentence).</summary>
        public static string ShortStatus
        {
            get { return BuildShortStatus(NotificationBridge.Supported, Enabled, ListenerAccess, ListenerConnected, DndAccess, DndStateNow); }
        }

        /// <summary>Pure so it can be tested.</summary>
        public static string BuildShortStatus(bool supported, bool enabled, bool listenerAccess, bool listenerConnected, bool dndAccess, DndState dnd)
        {
            if (!supported) return "Phone only";
            if (!enabled) return "Off";
            if (!listenerAccess) return "Needs access";
            if (!listenerConnected) return "On, connecting";
            if (!dndAccess) return "On, banners show";
            if (dnd == DndState.Failed) return "On, DND refused";
            return "On";
        }

        public enum SelectAction { Toggle, RequestAccess }

        /// <summary>
        /// What picking the tile does. Missing notification access: ask for it. Only Do Not Disturb access missing: ask once
        /// per run, after that the tile switches on and off (that permission is optional). Pure so it can be tested.
        /// </summary>
        public static SelectAction DecideSelect(bool enabled, bool listenerAccess, bool dndAccess, bool askedDnd)
        {
            if (!listenerAccess) return SelectAction.RequestAccess;
            if (enabled && !dndAccess && !askedDnd) return SelectAction.RequestAccess;
            return SelectAction.Toggle;
        }

        private static bool _askedDnd;

        /// <summary>The home menu tile was picked. Does nothing off the phone.</summary>
        public static void MenuSelect()
        {
            if (!NotificationBridge.Supported) return;
            if (DecideSelect(Enabled, ListenerAccess, DndAccess, _askedDnd) == SelectAction.Toggle)
            {
                Toggle();
                return;
            }
            if (ListenerAccess) _askedDnd = true;
            else if (!Enabled) SetEnabled(true);
            RequestAccess();
        }

        /// <summary>Show only app names (no title or text), for screen sharing. Default off, saved.</summary>
        public static bool HideText
        {
            get
            {
                if (!_loaded) LoadEnabled();
                return Hub.HideText;
            }
        }

        public static bool ToggleHideText()
        {
            SetHideText(!HideText);
            return Hub.HideText;
        }

        public static void SetHideText(bool on)
        {
            if (!_loaded) LoadEnabled();
            Hub.HideText = on;
            try
            {
                PlayerPrefs.SetInt(HideKey, on ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>Switches phone notifications in the headset on or off. Returns the new state.</summary>
        public static bool Toggle()
        {
            SetEnabled(!Enabled);
            return EnabledFlag;
        }

        public static void SetEnabled(bool on)
        {
            _loaded = true;
            EnabledFlag = on;
            Hub.ToastsEnabled = on;
            if (!on) Hub.Toasts.Clear();
            try
            {
                PlayerPrefs.SetInt(EnabledKey, on ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>
        /// Opens the first special-access page that is still missing: notification access, then Do Not Disturb access.
        /// Call it only when the owner asks (a menu item), never on launch. Returns a sentence saying what happened.
        /// On sideloaded installs Android may grey the switch out until "Allow restricted settings" is used (see
        /// <see cref="RestrictedSettingsHelp"/>).
        /// </summary>
        public static string RequestAccess()
        {
            if (!NotificationBridge.Supported) return "Phone notifications only work on the phone";
            var bridge = NotificationBridge.Instance;
            ListenerAccess = bridge.ListenerAccessGranted();
            DndAccess = bridge.HasAccess;
            if (!ListenerAccess)
            {
                bool ok = bridge.OpenListenerSettings();
                return ok ? "Opened the notification access page: switch on DIY VR notifications. " + RestrictedSettingsHelp
                          : "Could not open the notification access page";
            }
            if (!DndAccess)
            {
                bool ok = bridge.OpenDndSettings();
                return ok ? "Opened the Do Not Disturb access page: switch on this app" : "Could not open the Do Not Disturb access page";
            }
            return "Both permissions are already on";
        }

        /// <summary>Opens this app's info page (where "Allow restricted settings" is, in the three-dot menu).</summary>
        public static bool OpenAppInfo()
        {
            return NotificationBridge.Supported && NotificationBridge.Instance.OpenAppInfo();
        }

        public const string RestrictedSettingsHelp =
            "If the switch is greyed out or says restricted: Settings > Apps > this app > three dots (top right) > Allow restricted settings, then try again.";

        /// <summary>Pure so it can be tested.</summary>
        public static string BuildStatus(bool supported, bool enabled, bool listenerAccess, bool listenerConnected, bool dndAccess, DndState dnd)
        {
            if (!supported) return "Notifications: only on the phone";
            if (!enabled) return "Notifications: off";
            if (!listenerAccess) return "Notifications: needs notification access (RequestAccess). " + RestrictedSettingsHelp;
            var sb = new System.Text.StringBuilder("Notifications: on");
            if (!listenerConnected) sb.Append(", connecting");
            if (!dndAccess) sb.Append("; Do Not Disturb access missing, so the phone's own banners still show at the top");
            else if (dnd == DndState.UserHadDnd) sb.Append("; Do Not Disturb was already on, left alone");
            else if (dnd == DndState.Failed) sb.Append("; Android refused the Do Not Disturb change");
            return sb.ToString();
        }

        private static void LoadEnabled()
        {
            _loaded = true;
            try { EnabledFlag = PlayerPrefs.GetInt(EnabledKey, 1) != 0; }
            catch (Exception) { EnabledFlag = true; }
            Hub.ToastsEnabled = EnabledFlag;
            try { Hub.HideText = PlayerPrefs.GetInt(HideKey, 0) != 0; }
            catch (Exception) { Hub.HideText = false; }
        }
    }
}
