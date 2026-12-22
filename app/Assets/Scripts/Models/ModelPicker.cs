using UnityEngine;

namespace DiyVr.Models
{
    /// <summary>Android's file picker for a model (tests use a fake).</summary>
    public interface IModelPicker
    {
        bool Start(string destPath, long maxBytes, out string error);
        /// <summary>One of the constants in <see cref="ModelPicker"/>.</summary>
        int State();
        string PickedName();
        string Error();
        void Reset();
    }

    /// <summary>The Java side is Assets/Plugins/Android/ModelPicker.androidlib. Nothing is uploaded anywhere.</summary>
    public sealed class ModelPicker : IModelPicker
    {
        // Must match the constants in ModelPickerActivity.java.
        public const int Idle = 0, Picking = 1, Done = 2, Cancelled = 3, Failed = 4;

        private const string JavaClass = "com.diyvr.modelpicker.ModelPickerActivity";

        public bool Start(string destPath, long maxBytes, out string error)
        {
            error = null;
            if (Application.platform != RuntimePlatform.Android)
            {
                error = "Picking a file only works on the phone.";
                return false;
            }
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var cls = new AndroidJavaClass(JavaClass))
                    cls.CallStatic("start", activity, destPath, maxBytes);
                return true;
            }
            catch (System.Exception e)
            {
                error = "Could not open the file picker (" + e.GetType().Name + ").";
                return false;
            }
        }

        public int State()
        {
            try { using (var cls = new AndroidJavaClass(JavaClass)) return cls.CallStatic<int>("getState"); }
            catch (System.Exception) { return Failed; }
        }

        public string PickedName() { return Text("getDisplayName"); }

        public string Error() { return Text("getError"); }

        public void Reset()
        {
            try { using (var cls = new AndroidJavaClass(JavaClass)) cls.CallStatic("reset"); }
            catch (System.Exception) { }
        }

        private static string Text(string method)
        {
            try { using (var cls = new AndroidJavaClass(JavaClass)) return cls.CallStatic<string>(method) ?? string.Empty; }
            catch (System.Exception) { return string.Empty; }
        }
    }
}
