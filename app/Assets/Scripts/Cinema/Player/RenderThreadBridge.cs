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

        /// <summary>Slot 0 is the cinema player (Bind / Issue below); slots 1..7 are for <see cref="Register"/>.</summary>
        public const int SlotCount = 8;
        private const int EventBits = 4; // the callback's int is (slot << 4) | event

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate void RenderEventFunc(int eventId);
        private static readonly RenderEventFunc Callback = OnRenderEvent; // kept alive so the pointer stays valid
        private static IntPtr _callbackPtr = IntPtr.Zero;

        // One entry per source. Written on the main thread before any event is issued, read on the render thread.
        private static readonly IntPtr[] JavaObjects = new IntPtr[SlotCount];
        private static readonly IntPtr[] InitMethods = new IntPtr[SlotCount];
        private static readonly IntPtr[] UpdateMethods = new IntPtr[SlotCount];
        private static readonly IntPtr[] ReleaseMethods = new IntPtr[SlotCount];
        // Keeps each Java reference valid: queued events run later on the render thread, also after the owner was disposed.
        private static readonly AndroidJavaObject[] KeepAlive = new AndroidJavaObject[SlotCount];
        private static readonly jvalue[] NoArgs = new jvalue[0];
        [ThreadStatic] private static bool _threadAttached;

        /// <summary>The Java CinemaPlayer object whose renderInit / renderUpdate / renderRelease the events call (slot 0).</summary>
        public static void Bind(AndroidJavaObject player)
        {
            BindSlot(0, player);
        }

        public static void Issue(int eventId)
        {
            IssueSlot(0, eventId);
        }

        /// <summary>
        /// A further source (another Java object with renderInit / renderUpdate / renderRelease). Returns its slot 1..7,
        /// or -1 when all are taken or this is not a phone build. The slot is freed after the release event ran on the render thread.
        /// </summary>
        public static int Register(AndroidJavaObject source)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            for (int slot = 1; slot < SlotCount; slot++)
            {
                if (JavaObjects[slot] != IntPtr.Zero) continue;
                BindSlot(slot, source);
                return slot;
            }
#endif
            return -1;
        }

        public static void IssueSlot(int slot, int eventId)
        {
            if (_callbackPtr == IntPtr.Zero || slot < 0 || slot >= SlotCount || JavaObjects[slot] == IntPtr.Zero) return;
            GL.IssuePluginEvent(_callbackPtr, (slot << EventBits) | eventId);
        }

        private static void BindSlot(int slot, AndroidJavaObject obj)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            IntPtr cls = AndroidJNI.GetObjectClass(obj.GetRawObject());
            InitMethods[slot] = AndroidJNI.GetMethodID(cls, "renderInit", "()V");
            UpdateMethods[slot] = AndroidJNI.GetMethodID(cls, "renderUpdate", "()V");
            ReleaseMethods[slot] = AndroidJNI.GetMethodID(cls, "renderRelease", "()V");
            AndroidJNI.DeleteLocalRef(cls);
            KeepAlive[slot] = obj;
            JavaObjects[slot] = obj.GetRawObject();
            if (_callbackPtr == IntPtr.Zero) _callbackPtr = Marshal.GetFunctionPointerForDelegate(Callback);
#endif
        }

        [MonoPInvokeCallback(typeof(RenderEventFunc))]
        private static void OnRenderEvent(int eventId)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            int slot = eventId >> EventBits;
            int ev = eventId & ((1 << EventBits) - 1);
            if (slot < 0 || slot >= SlotCount) return;
            IntPtr obj = JavaObjects[slot];
            if (obj == IntPtr.Zero) return;
            try
            {
                if (!_threadAttached)
                {
                    AndroidJNI.AttachCurrentThread();
                    _threadAttached = true;
                }
                IntPtr method = ev == EventInit ? InitMethods[slot] : ev == EventUpdate ? UpdateMethods[slot] : ReleaseMethods[slot];
                AndroidJNI.CallVoidMethod(obj, method, NoArgs);
                if (slot != 0 && ev == EventRelease) JavaObjects[slot] = IntPtr.Zero; // the source is finished; the slot can be reused
            }
            catch (Exception)
            {
                // Never let an exception escape into the render thread; the Java side keeps its own error text.
            }
#endif
        }
    }
}
