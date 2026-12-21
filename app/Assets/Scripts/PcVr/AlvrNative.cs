using System;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace DiyVr.PcVr
{
    // Struct layouts follow alvr_client_core.h of ALVR v20.14.1 (commit a9f6542f). The build workflow keeps that header as an
    // artifact; compare it with these structs the first time the library is built.
    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrQuat { public float x, y, z, w; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrPose { public AlvrQuat orientation; public float px, py, pz; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrFov { public float left, right, up, down; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrViewParams { public AlvrPose pose; public AlvrFov fov; }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrDeviceMotion
    {
        public ulong deviceId;
        public AlvrPose pose;
        public float lvx, lvy, lvz;
        public float avx, avy, avz;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct AlvrClientCapabilities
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
    internal struct AlvrEvent
    {
        public const byte HudMessageUpdated = 0, StreamingStarted = 1, StreamingStopped = 2, Haptics = 3, DecoderConfig = 4;
        [FieldOffset(0)] public byte tag;
        [FieldOffset(4)] public uint viewWidth;
        [FieldOffset(8)] public uint viewHeight;
        [FieldOffset(12)] public float refreshRateHint;
    }

    /// <summary>
    /// P/Invoke wrapper for libalvr_client_core.so (arm64, built by the "ALVR client core" workflow). Every call is safe when the
    /// library is missing: <see cref="Probe"/> returns false and nothing else is called. Off Android (editor, tests) nothing is native.
    /// </summary>
    internal static class AlvrNative
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        private const string Lib = "alvr_client_core";

        [DllImport(Lib)] private static extern ulong alvr_protocol_id(byte[] buffer);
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
#endif

        private static float[] _refreshRates = new float[1];

        public static ulong HeadId { get; private set; }

        /// <summary>True when the native library loads and has the functions we call.</summary>
        public static bool Probe()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                alvr_protocol_id(null);
                return true;
            }
            catch (Exception e) when (e is DllNotFoundException || e is EntryPointNotFoundException)
            {
                return false;
            }
            catch (Exception)
            {
                return false;
            }
#else
            return false;
#endif
        }

        /// <summary>Starts the client core. The Android activity and VM are handed over so it can find the Wi-Fi.</summary>
        public static bool Start(uint viewWidth, uint viewHeight, float refreshRate)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    IntPtr context = AndroidJNI.NewGlobalRef(activity.GetRawObject());
                    alvr_initialize_android_context(AndroidJNI.GetJavaVM(), context);
                }
                _refreshRates[0] = refreshRate;
                GCHandle pin = GCHandle.Alloc(_refreshRates, GCHandleType.Pinned);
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
                HeadId = alvr_path_string_to_id(Encoding.ASCII.GetBytes("/user/head\0"));
                alvr_resume();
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

        public static void Stop()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { alvr_pause(); alvr_destroy(); } catch (Exception) { }
#endif
        }

        public static bool PollEvent(out AlvrEvent evt)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { return alvr_poll_event(out evt); } catch (Exception) { }
#endif
            evt = default(AlvrEvent);
            return false;
        }

        /// <summary>Reads the client's status text and returns only its class. The text itself is never kept or logged.</summary>
        public static PcVrHud ReadHud()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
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
            try { alvr_send_view_params(two); } catch (Exception) { }
#endif
        }

        public static void SendTracking(ulong timestampNs, AlvrDeviceMotion[] motions, int count)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try { alvr_send_tracking(timestampNs, motions, (ulong)count, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
#endif
        }
    }
}
