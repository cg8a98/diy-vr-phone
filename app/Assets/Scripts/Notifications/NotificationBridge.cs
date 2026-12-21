using UnityEngine;

namespace DiyVr.Notifications
{
    /// <summary>
    /// The only place that talks to Java (Assets/Plugins/Android/Notifications.androidlib). Every call is guarded:
    /// off the phone, or when anything throws, it returns a harmless default. Implements the Do Not Disturb controls
    /// for <see cref="DndStateMachine"/>. Notification text is only ever passed through memory.
    /// </summary>
    public sealed class NotificationBridge : IDndBackend, IDndStore
    {
        public static readonly NotificationBridge Instance = new NotificationBridge();

#if UNITY_ANDROID && !UNITY_EDITOR
        private const string ListenerClass = "com.diyvr.notifications.VrNotificationListener";
        private const string DndClass = "com.diyvr.notifications.DndBridge";

        private static AndroidJavaObject Activity()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                return player.GetStatic<AndroidJavaObject>("currentActivity");
        }
#endif

        /// <summary>True on the phone; false in the Unity editor and in tests.</summary>
        public static bool Supported
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        /// <summary>Package name of this app (to skip our own notifications).</summary>
        public static string OwnPackage
        {
            get { return Application.identifier ?? string.Empty; }
        }

        // ------------------------------------------------------------ notification listener

        /// <summary>Has the owner switched notification access on for this app?</summary>
        public bool ListenerAccessGranted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(ListenerClass))
                    return cls.CallStatic<bool>("isAccessGranted", activity);
            }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

        /// <summary>True when the listener service is bound and passing notifications.</summary>
        public bool ListenerConnected()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var cls = new AndroidJavaClass(ListenerClass)) return cls.CallStatic<bool>("isConnected");
            }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

        /// <summary>Asks Android to bind the service again (access is on but it is not connected).</summary>
        public void RequestRebind()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(ListenerClass)) cls.CallStatic("rebind", activity);
            }
            catch (System.Exception) { }
#endif
        }

        /// <summary>Everything the service collected since the last call (wire format, see NotificationWire).</summary>
        public string Drain()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var cls = new AndroidJavaClass(ListenerClass)) return cls.CallStatic<string>("drain") ?? string.Empty;
            }
            catch (System.Exception) { return string.Empty; }
#else
            return string.Empty;
#endif
        }

        /// <summary>Small white icon of the app, 32x32 RGBA32 bytes, or null.</summary>
        public byte[] GetIcon(string package)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var cls = new AndroidJavaClass(ListenerClass)) return cls.CallStatic<byte[]>("getIcon", package);
            }
            catch (System.Exception) { return null; }
#else
            return null;
#endif
        }

        // ------------------------------------------------------------ settings pages

        public bool OpenListenerSettings() { return CallActivityBool("openListenerSettings"); }
        public bool OpenDndSettings() { return CallActivityBool("openDndSettings"); }
        public bool OpenAppInfo() { return CallActivityBool("openAppInfo"); }

        private static bool CallActivityBool(string method)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass)) return cls.CallStatic<bool>(method, activity);
            }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

        public void SetAppInFront(bool front)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var cls = new AndroidJavaClass(DndClass)) cls.CallStatic("setAppInFront", front);
            }
            catch (System.Exception) { }
#endif
        }

        // ------------------------------------------------------------ IDndBackend

        public bool HasAccess
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using (var activity = Activity())
                    using (var cls = new AndroidJavaClass(DndClass)) return cls.CallStatic<bool>("hasAccess", activity);
                }
                catch (System.Exception) { return false; }
#else
                return false;
#endif
            }
        }

        public bool PerAppRule
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                try
                {
                    using (var cls = new AndroidJavaClass(DndClass)) return cls.CallStatic<bool>("isPerAppRule");
                }
                catch (System.Exception) { return false; }
#else
                return false;
#endif
            }
        }

        public int GetFilter()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass)) return cls.CallStatic<int>("getFilter", activity);
            }
            catch (System.Exception) { return DndFilter.Unknown; }
#else
            return DndFilter.Unknown;
#endif
        }

        public bool SetFilter(int filter)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass)) return cls.CallStatic<bool>("setFilter", activity, filter);
            }
            catch (System.Exception) { return false; }
#else
            return false;
#endif
        }

        // ------------------------------------------------------------ IDndStore

        public DndRecord Load()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass))
                {
                    int[] r = cls.CallStatic<int[]>("loadRecord", activity);
                    if (r != null && r.Length >= 3) return new DndRecord { Engaged = r[0] != 0, Previous = r[1], Applied = r[2] };
                }
            }
            catch (System.Exception) { }
#endif
            return default(DndRecord);
        }

        public void Save(DndRecord record)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass))
                    cls.CallStatic("saveRecord", activity, record.Engaged, record.Previous, record.Applied);
            }
            catch (System.Exception) { }
#endif
        }

        public void Clear()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = Activity())
                using (var cls = new AndroidJavaClass(DndClass)) cls.CallStatic("clearRecord", activity);
            }
            catch (System.Exception) { }
#endif
        }
    }
}
