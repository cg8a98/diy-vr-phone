using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace DiyVr.PcVr
{
    // Struct layouts follow alvr_client_core.h of ALVR v20.14.1 (commit a9f6542f). The build workflow keeps that header as an
    // artifact; compare it with these structs the first time the library is built.
    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrQuat { public float x, y, z, w; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrPose { public AlvrQuat orientation; public float px, py, pz; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrFov { public float left, right, up, down; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrViewParams { public AlvrPose pose; public AlvrFov fov; }

    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrDeviceMotion
    {
        public ulong deviceId;
        public AlvrPose pose;
        public float lvx, lvy, lvz;
        public float avx, avy, avz;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrClientCapabilities
    {
        public uint defaultViewWidth, defaultViewHeight;
        public IntPtr refreshRates;
        public ulong refreshRatesCount;
        public byte foveatedEncoding, encoderHighProfile, encoder10Bits, encoderAv1, prefer10Bit, preferFullRange;
        public float preferredEncodingGamma;
        public byte preferHdr;
    }

    /// <summary>The C tagged union AlvrEvent (u8 tag, then the fields of that variant). Only the fields we use are mapped.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 64)]
    public struct AlvrEvent
    {
        public const byte HudMessageUpdated = 0, StreamingStarted = 1, StreamingStopped = 2, Haptics = 3, DecoderConfig = 4;
        [FieldOffset(0)] public byte tag;
        [FieldOffset(1)] public byte codec; // DecoderConfig only (u8 right after the u8 tag)
        [FieldOffset(4)] public uint viewWidth;
        [FieldOffset(8)] public uint viewHeight;
        [FieldOffset(12)] public float refreshRateHint;
        [FieldOffset(20)] public byte foveated; // StreamingStarted only
    }

    /// <summary>One video packet (AlvrVideoFrameData), passed by value to the decoder callback.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct AlvrVideoFrameData
    {
        public IntPtr context;
        public ulong timestampNs;
        public IntPtr buffer;
        public ulong size;
    }

    /// <summary>Called by ALVR on its own video thread. Return false when the frame was not taken. Must not call into ALVR.</summary>
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.U1)]
    public delegate bool AlvrDecoderInput(AlvrVideoFrameData frame);

    /// <summary>
    /// P/Invoke wrapper for libalvr_client_core.so (arm64, built by the "ALVR client core" workflow). A Rust panic inside the library
    /// aborts the whole app and cannot be caught, so the rules are strict:
    /// <list type="bullet">
    /// <item><see cref="Probe"/> only calls a pure function (a string hash). It needs no Android context.</item>
    /// <item>Everything else is refused until <see cref="Start"/> has succeeded, and after <see cref="Stop"/> has been called.</item>
    /// <item>Start order: Android context first, then initialize, then resume.</item>
    /// <item>Stop (pause, then destroy) waits for the connection to end and can take seconds, so it runs on a worker thread.</item>
    /// </list>
    /// Off Android (editor, tests) nothing is native.
    /// </summary>
    public static class AlvrNative
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private const string Lib = "alvr_client_core";

        [DllImport(Lib)] private static extern ulong alvr_path_string_to_id(byte[] nullTerminatedPath);
        [DllImport(Lib)] private static extern void alvr_initialize_android_context(IntPtr javaVm, IntPtr context);
        [DllImport(Lib)] private static extern void alvr_initialize(AlvrClientCapabilities capabilities);
        [DllImport(Lib)] private static extern void alvr_destroy();
        [DllImport(Lib)] private static extern void alvr_resume();
        [DllImport(Lib)] private static extern void alvr_pause();
        [DllImport(Lib)] [return: MarshalAs(UnmanagedType.U1)] private static extern bool alvr_poll_event(out AlvrEvent evt);
        [DllImport(Lib)] private static extern ulong alvr_hud_message(byte[] buffer);
        [DllImport(Lib)] private static extern void alvr_send_view_params(AlvrViewParams[] viewParams);
        [DllImport(Lib)] private static extern void alvr_send_tracking(ulong pollTimestampNs, AlvrDeviceMotion[] motions,
            ulong motionCount, IntPtr handSkeletons, IntPtr eyeGazes);
        [DllImport(Lib)] private static extern void alvr_set_decoder_input_callback(IntPtr context, IntPtr callback);
        [DllImport(Lib)] private static extern ulong alvr_get_decoder_config(byte[] buffer);
        [DllImport(Lib)] private static extern void alvr_report_frame_decoded(ulong timestampNs);
        [DllImport(Lib)] private static extern void alvr_report_compositor_start(ulong timestampNs, [In, Out] AlvrViewParams[] two);
        [DllImport(Lib)] private static extern void alvr_report_submit(ulong timestampNs, ulong vsyncQueueNs);

        private static readonly AlvrViewParams[] CompositorViews = new AlvrViewParams[2];
        private static AlvrDecoderInput _decoderInput; // the library keeps the pointer: the delegate must stay alive
        private static IntPtr _decoderInputPtr;

        // One global reference to the activity for the life of the process: no leak per Start. It has to be handed over again on
        // every Start, because alvr_destroy() releases the library's Android context (c_api.rs) and using it unset aborts the app.
        private static IntPtr _activityRef;
        private static volatile bool _contextSet;
#endif

        private static readonly float[] RefreshRates = new float[1];
        private static volatile bool _started;
        private static volatile bool _stopping;

        public static ulong HeadId { get; private set; }

        /// <summary>True between a successful <see cref="Start"/> and the call to <see cref="Stop"/>.</summary>
        public static bool IsStarted { get { return _started; } }

        /// <summary>True while a stop is still finishing on its worker thread. A new Start must wait for it.</summary>
        public static bool IsBusy { get { return _stopping; } }

        /// <summary>True when the native library loads and has the functions we call. Calls only a pure hash function.</summary>
        public static bool Probe()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                HeadId = alvr_path_string_to_id(Encoding.ASCII.GetBytes("/user/head\0"));
                return true;
            }
            catch (Exception)
            {
                return false;
            }
#else
            return false;
#endif
        }

        /// <summary>Starts the client core: Android context, initialize, resume. Refused while a stop is still finishing.</summary>
        public static bool Start(uint viewWidth, uint viewHeight, float refreshRate)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_started || _stopping) return false;
            try
            {
                if (_activityRef == IntPtr.Zero)
                {
                    using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                    using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                    {
                        _activityRef = AndroidJNI.NewGlobalRef(activity.GetRawObject());
                    }
                }
                if (!_contextSet) // setting it twice without a destroy in between aborts too
                {
                    alvr_initialize_android_context(AndroidJNI.GetJavaVM(), _activityRef);
                    _contextSet = true;
                }
                RefreshRates[0] = refreshRate;
                GCHandle pin = GCHandle.Alloc(RefreshRates, GCHandleType.Pinned);
                try
                {
                    alvr_initialize(new AlvrClientCapabilities
                    {
                        defaultViewWidth = viewWidth,
                        defaultViewHeight = viewHeight,
                        refreshRates = pin.AddrOfPinnedObject(),
                        refreshRatesCount = 1,
                        preferredEncodingGamma = 1f
                    });
                }
                finally { pin.Free(); }
                alvr_resume();
                _started = true;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
#else
            return false;
#endif
        }

        /// <summary>Stops at once from the caller's point of view; the blocking pause and destroy run on a worker thread.</summary>
        public static void Stop()
        {
            if (!_started) return;
            _started = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            _stopping = true;
            var worker = new Thread(() =>
            {
                try { alvr_pause(); alvr_destroy(); _contextSet = false; }
                catch (Exception) { }
                finally { _stopping = false; }
            });
            worker.IsBackground = true;
            worker.Start();
#endif
        }

        public static bool PollEvent(out AlvrEvent evt)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_started)
            {
                try { return alvr_poll_event(out evt); } catch (Exception) { }
            }
#endif
            evt = default(AlvrEvent);
            return false;
        }

        /// <summary>Reads the client's status text and returns only its class. The text itself is never kept or logged.</summary>
        public static PcVrHud ReadHud()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return PcVrHud.Other;
            try
            {
                ulong len = alvr_hud_message(null);
                if (len < 2 || len > 4096) return PcVrHud.Other;
                var buf = new byte[len];
                alvr_hud_message(buf);
                return PcVrHudClassifier.Classify(Encoding.UTF8.GetString(buf, 0, (int)len - 1));
            }
            catch (Exception) { }
#endif
            return PcVrHud.Other;
        }

        public static void SendViewParams(AlvrViewParams[] two)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return;
            try { alvr_send_view_params(two); } catch (Exception) { }
#endif
        }

        public static void SendTracking(ulong timestampNs, AlvrDeviceMotion[] motions, int count)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return;
            try { alvr_send_tracking(timestampNs, motions, (ulong)count, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
#endif
        }

        // The video functions below only read or lock the client core context (c_api.rs): safe any time between Start and Stop.
        // Stop must not be running (they would wait for it), which the _started guard and the video teardown order ensure.

        /// <summary>Registers the video packet receiver. ALVR also asks the PC for a fresh full picture (IDR) when connected.</summary>
        public static void SetDecoderInput(AlvrDecoderInput input)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started || input == null) return;
            if (_decoderInput == null) { _decoderInput = input; _decoderInputPtr = Marshal.GetFunctionPointerForDelegate(input); }
            try { alvr_set_decoder_input_callback(IntPtr.Zero, _decoderInputPtr); } catch (Exception) { }
#endif
        }

        /// <summary>The codec setup bytes of the last DecoderConfig event. Call on the thread that polls events, right after it.</summary>
        public static byte[] ReadDecoderConfig()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_started)
            {
                try
                {
                    ulong len = alvr_get_decoder_config(null);
                    if (len > 0 && len < 65536)
                    {
                        var bytes = new byte[len];
                        alvr_get_decoder_config(bytes);
                        return bytes;
                    }
                }
                catch (Exception) { }
            }
#endif
            return null;
        }

        public static void ReportFrameDecoded(ulong timestampNs)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return;
            try { alvr_report_frame_decoded(timestampNs); } catch (Exception) { }
#endif
        }

        public static void ReportCompositorStart(ulong timestampNs)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return;
            try { alvr_report_compositor_start(timestampNs, CompositorViews); } catch (Exception) { }
#endif
        }

        public static void ReportSubmit(ulong timestampNs, ulong vsyncQueueNs)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!_started) return;
            try { alvr_report_submit(timestampNs, vsyncQueueNs); } catch (Exception) { }
#endif
        }
    }
}
