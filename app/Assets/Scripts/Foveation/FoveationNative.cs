using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace DiyVr.Foveation
{
    /// <summary>
    /// Calls into Plugins/Android/Foveation/diyvr_foveation.c (compiled into the app by IL2CPP). All GL work runs on
    /// Unity's render thread through GL.IssuePluginEvent. Outside a phone build everything does nothing.
    /// </summary>
    internal static class FoveationNative
    {
        public const int StatusUnknown = 0, StatusOk = 1, StatusUnsupported = -1, StatusError = -2;
        private const int EventApply = 1, EventTimerTick = 2, EventTimerStop = 3;

#if UNITY_ANDROID && !UNITY_EDITOR
        [DllImport("__Internal")] private static extern void DiyVrFov_SetEye(int eye, int texture, float focalX, float focalY,
            float gainX, float gainY, float area, float minDensity);
        [DllImport("__Internal")] private static extern IntPtr DiyVrFov_GetRenderEventFunc();
        [DllImport("__Internal")] private static extern int DiyVrFov_GetStatus();
        [DllImport("__Internal")] private static extern int DiyVrFov_GetError();
        [DllImport("__Internal")] private static extern int DiyVrFov_GetGpuMicros();

        private static IntPtr _func;
        private static void Issue(int id)
        {
            if (_func == IntPtr.Zero) _func = DiyVrFov_GetRenderEventFunc();
            GL.IssuePluginEvent(_func, id);
        }

        public static bool Available { get { return SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.OpenGLES3; } }
        public static void SetEye(int eye, int texture, FoveationParams p)
        {
            DiyVrFov_SetEye(eye, texture, p.FocalX, p.FocalY, p.GainX, p.GainY, p.Area, p.MinDensity);
        }
        public static void Apply() { Issue(EventApply); }
        public static void TimerTick() { Issue(EventTimerTick); }
        public static void TimerStop() { Issue(EventTimerStop); }
        public static int Status { get { return DiyVrFov_GetStatus(); } }
        public static int Error { get { return DiyVrFov_GetError(); } }
        /// <summary>GPU time of the last measured frame in microseconds, 0 = not known.</summary>
        public static int GpuMicros { get { return DiyVrFov_GetGpuMicros(); } }
#else
        public static bool Available { get { return false; } }
        public static void SetEye(int eye, int texture, FoveationParams p) { }
        public static void Apply() { }
        public static void TimerTick() { }
        public static void TimerStop() { }
        public static int Status { get { return StatusUnknown; } }
        public static int Error { get { return 0; } }
        public static int GpuMicros { get { return 0; } }
#endif
    }
}
