using System;
using System.Runtime.InteropServices;
using AOT;
using UnityEngine;
using UnityEngine.Rendering;

namespace DiyVr.Movies
{
    /// <summary>
    /// Runs Java methods on Unity's RENDER thread, where the OpenGL context lives (multithreaded rendering is on for
    /// Android in ProjectSettings, so the main thread has no context). GL.IssuePluginEvent queues a callback into
    /// Unity's render command buffer; it runs on the render thread in order with Unity's own drawing. The callback is a
    /// static C# method (IL2CPP gives it a native function pointer), so no native library is needed. The callback
    /// attaches that thread to the JVM once and then calls the cached Java method ids without allocating.
    /// </summary>
    public static class RenderThreadBridge
    {
        public const int EventInit = 1;
        public const int EventUpdate = 2;
        public const int EventRelease = 3;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RenderEventFunc(int eventId);
        private static readonly RenderEventFunc Callback = OnRenderEvent; // kept alive so the pointer stays valid
        private static IntPtr _callbackPtr = IntPtr.Zero;

        // Written on the main thread before any event is issued, read on the render thread.
        private static IntPtr _javaObject = IntPtr.Zero;
        // Keeps the Java reference valid: queued events run later on the render thread, also after the player was disposed.
        private static AndroidJavaObject _keepAlive;
        private static IntPtr _initMethod, _updateMethod, _releaseMethod;
        private static readonly jvalue[] NoArgs = new jvalue[0];
        [ThreadStatic] private static bool _threadAttached;

        /// <summary>The Java CinemaPlayer object whose renderInit / renderUpdate / renderRelease the events call.</summary>
        public static void Bind(AndroidJavaObject player)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            IntPtr cls = AndroidJNI.GetObjectClass(player.GetRawObject());
            _initMethod = AndroidJNI.GetMethodID(cls, "renderInit", "()V");
            _updateMethod = AndroidJNI.GetMethodID(cls, "renderUpdate", "()V");
            _releaseMethod = AndroidJNI.GetMethodID(cls, "renderRelease", "()V");
            AndroidJNI.DeleteLocalRef(cls);
            _keepAlive = player;
            _javaObject = player.GetRawObject();
            if (_callbackPtr == IntPtr.Zero) _callbackPtr = Marshal.GetFunctionPointerForDelegate(Callback);
#endif
        }

        public static void Issue(int eventId)
        {
            if (_callbackPtr == IntPtr.Zero || _javaObject == IntPtr.Zero) return;
            GL.IssuePluginEvent(_callbackPtr, eventId);
        }

        [MonoPInvokeCallback(typeof(RenderEventFunc))]
        private static void OnRenderEvent(int eventId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            IntPtr obj = _javaObject;
            if (obj == IntPtr.Zero) return;
            try
            {
                if (!_threadAttached)
                {
                    AndroidJNI.AttachCurrentThread();
                    _threadAttached = true;
                }
                IntPtr method = eventId == EventInit ? _initMethod : eventId == EventUpdate ? _updateMethod : _releaseMethod;
                AndroidJNI.CallVoidMethod(obj, method, NoArgs);
            }
            catch (Exception)
            {
                // Never let an exception escape into the render thread; the Java side keeps its own error text.
            }
#endif
        }
    }
}
