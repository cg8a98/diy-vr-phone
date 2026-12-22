namespace DiyVr.Eyes.Cameras
{
    /// <summary>
    /// The switch for the eye cameras (the home menu will call this). Off until asked for: without it the app behaves
    /// as if this code were not there.
    /// </summary>
    public static class EyeCameras
    {
        static UsbEyeCameraSource source;

        public static UsbEyeCameraSource Source => source ??= new UsbEyeCameraSource();
        public static bool IsOn => source != null && source.Running;
        public static string Status => Source.Status;

        /// <summary>At most 19 characters.</summary>
        public static string ShortStatus => Source.ShortStatus;

        public static void Toggle()
        {
            if (IsOn) Source.Stop();
            else Source.Start();
        }

        public static void SwapLeftRight() => Source.SwapLeftRight();
    }
}
