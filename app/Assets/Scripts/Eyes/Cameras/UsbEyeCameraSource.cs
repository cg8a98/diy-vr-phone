using System;
using UnityEngine;

namespace DiyVr.Eyes.Cameras
{
    /// <summary>
    /// Two USB infrared cameras as <see cref="IEyeFrameSource"/>. Nothing happens until <see cref="Start"/>, and with no
    /// camera plugged in it only listens for Android's "plugged in" message: no question, no polling.
    /// Pictures stay in memory only: never saved, logged or sent anywhere.
    /// </summary>
    public sealed class UsbEyeCameraSource : IEyeFrameSource
    {
        const string PrefsKey = "diyvr.eyes.sides";

        AndroidUsbDriver driver;
        EyeCameraController controller;
        EyeCameraTicker ticker;
        string status = "Eye cameras are off";

        readonly long[] javaNumber = new long[2];
        readonly long[] sideNumber = new long[2];

        public bool Running { get; private set; }

        /// <summary>
        /// The time now, in seconds, on the clock of <see cref="EyeFrame.Time"/>: the phone's monotonic clock (Java
        /// System.nanoTime), NOT Time.realtimeSinceStartup. A picture's age is Now - frame.Time. 0 while off.
        /// </summary>
        public double Now => driver != null ? driver.Now : 0;
        public string Status => controller != null ? controller.Status : status;
        public string ShortStatus => controller != null ? controller.ShortStatus : "Off";

        public void Start()
        {
            if (Running) return;
            if (Application.platform != RuntimePlatform.Android) { status = "Eye cameras only work on the phone"; return; }
#if UNITY_ANDROID
            // Android only allows a USB video device to an app that already has the camera permission.
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(UnityEngine.Android.Permission.Camera))
            {
                status = "Allow camera access for the app first";
                return;
            }
#endif
            try
            {
                driver = new AndroidUsbDriver();
                controller = new EyeCameraController(driver, LoadSides());
                ticker = EyeCameraTicker.Create(this);
                Running = true;
                driver.Start();
            }
            catch (Exception e)
            {
                Stop();
                status = "Eye cameras could not start (" + e.GetType().Name + ")";
            }
        }

        public void Stop()
        {
            Running = false;
            controller = null;
            status = "Eye cameras are off";
            driver?.Dispose();
            driver = null;
            if (ticker != null) UnityEngine.Object.Destroy(ticker.gameObject);
            ticker = null;
        }

        /// <summary>Exchange left and right, and remember it.</summary>
        public void SwapLeftRight()
        {
            if (controller == null) return;
            controller.Swap();
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(controller.Memory));
            PlayerPrefs.Save();
        }

        public bool TryGetLatest(EyeSide side, long lastNumber, ref EyeFrame frame)
        {
            if (!Running) return false;
            int slot = controller.SlotOf(side);
            if (slot < 0) return false;
            int s = (int)side;
            // Ask Java for anything newer than what we last handed out for this side. A caller that is behind gets it again.
            long last = lastNumber == sideNumber[s] ? javaNumber[s] : 0;
            if (!driver.TryCopy(slot, last, ref frame, out long number, out double time)) return false;
            if (number != javaNumber[s]) { javaNumber[s] = number; sideNumber[s]++; }
            frame.Number = sideNumber[s];
            frame.Time = time; // the phone's monotonic clock, NOT Time.realtimeSinceStartup: compare with Now
            return true;
        }

        internal void Tick()
        {
            if (!Running) return;
            double now = Time.realtimeSinceStartupAsDouble;
            while (driver.HasEvents)
            {
                var message = driver.Poll();
                if (message == null) break;
                controller.Handle(message, now);
            }
            // Until the first picture of a slot arrives, watch for it; afterwards this costs nothing.
            for (int slot = 0; slot < 2; slot++)
                if (driver.FirstPictureArrived(slot)) controller.Frame(slot);
            controller.Tick(now);
        }

        internal void Pause(bool paused)
        {
            // Android's own "allow" question also pauses the app: leave things alone then.
            if (!Running || controller.Asking) return;
            if (paused) { driver.Stop(); controller.Clear(); }
            else driver.Start();
        }

        static SideMemory LoadSides()
        {
            var json = PlayerPrefs.GetString(PrefsKey, "");
            try { return (json == "" ? null : JsonUtility.FromJson<SideMemory>(json)) ?? new SideMemory(); }
            catch (ArgumentException) { return new SideMemory(); }
        }
    }

    /// <summary>Hidden object that drives the source once per frame. Only exists while the cameras are switched on.</summary>
    sealed class EyeCameraTicker : MonoBehaviour
    {
        UsbEyeCameraSource source;

        public static EyeCameraTicker Create(UsbEyeCameraSource source)
        {
            var go = new GameObject("EyeCameras");
            DontDestroyOnLoad(go);
            var ticker = go.AddComponent<EyeCameraTicker>();
            ticker.source = source;
            return ticker;
        }

        void Update() => source?.Tick();
        void OnApplicationPause(bool paused) => source?.Pause(paused);
        void OnApplicationQuit() => source?.Stop();
    }
}
