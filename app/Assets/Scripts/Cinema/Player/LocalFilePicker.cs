using UnityEngine;

namespace DiyVr.Movies
{
    /// <summary>Android's file picker for one video (Java: CinemaFilePickerActivity). Returns a content:// address, nothing is copied.</summary>
    public static class LocalFilePicker
    {
        public const int Idle = 0, Picking = 1, Done = 2, Cancelled = 3, Failed = 4;
#if UNITY_ANDROID && !UNITY_EDITOR
        private const string JavaClass = "com.diyvr.cinema.CinemaFilePickerActivity";
#endif

        public static bool Start(out string error)
        {
            error = null;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var cls = new AndroidJavaClass(JavaClass))
                {
                    cls.CallStatic("start", activity);
                }
                return true;
            }
            catch (System.Exception e) { error = e.Message; return false; }
#else
            error = "picking a video only works on the phone";
            return false;
#endif
        }

        public static int State()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var cls = new AndroidJavaClass(JavaClass)) return cls.CallStatic<int>("getState"); }
            catch (System.Exception) { return Failed; }
#else
            return Idle;
#endif
        }

        public static string PickedUri() { return Str("getUri"); }
        public static string PickedName() { return Str("getDisplayName"); }
        public static string Error() { return Str("getError"); }

        public static void Reset()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var cls = new AndroidJavaClass(JavaClass)) cls.CallStatic("reset"); }
            catch (System.Exception) { }
#endif
        }

        private static string Str(string method)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { using (var cls = new AndroidJavaClass(JavaClass)) return cls.CallStatic<string>(method) ?? string.Empty; }
            catch (System.Exception e) { return e.Message; }
#else
            return string.Empty;
#endif
        }
    }
}
