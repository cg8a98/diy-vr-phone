using System;
using Unity.Collections;
using UnityEngine;

namespace DiyVr.Eyes.Cameras
{
    /// <summary>Calls into EyeCameraHost.java. The per-frame calls use cached ids so they make no garbage.</summary>
    sealed class AndroidUsbDriver : IUsbCameraDriver, IDisposable
    {
        sealed class Listener : AndroidJavaProxy
        {
            public volatile bool Changed;
            public Listener() : base("com.diyvr.eyecameras.EyeCameraHost$Listener") { }
            void onEvent() => Changed = true;
        }

        sealed class SlotView
        {
            public AndroidJavaObject Buffer;
            public NativeArray<byte> Bytes;
            public byte[] Managed;
            public int Width, Height;
            public bool Waiting; // started, first picture not seen yet
            public long Number;
            public double Time;
        }

        readonly Listener listener = new Listener();
        readonly AndroidJavaObject host;
        readonly IntPtr latest, latestNanos;
        readonly jvalue[] latestArgs = new jvalue[2];
        readonly jvalue[] slotArgs = new jvalue[1];
        readonly SlotView[] slots = { new SlotView(), new SlotView() };
        readonly StreamMode[] modes = new StreamMode[2];

        readonly AndroidJavaClass system = new AndroidJavaClass("java.lang.System");
        readonly IntPtr nanoTime;
        readonly jvalue[] noArgs = new jvalue[0];

        /// <summary>Seconds on System.nanoTime, the clock the pictures are stamped with.</summary>
        public double Now => AndroidJNI.CallStaticLongMethod(system.GetRawClass(), nanoTime, noArgs) * 1e-9;

        public AndroidUsbDriver()
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            host = new AndroidJavaObject("com.diyvr.eyecameras.EyeCameraHost", activity, listener);
            latest = AndroidJNI.GetMethodID(host.GetRawClass(), "latest", "(IJ)J");
            latestNanos = AndroidJNI.GetMethodID(host.GetRawClass(), "latestNanos", "(I)J");
            nanoTime = AndroidJNI.GetStaticMethodID(system.GetRawClass(), "nanoTime", "()J");
        }

        public void Start() => host.Call("start");
        public void Stop()
        {
            foreach (var s in slots) Drop(s);
            host.Call("stop");
        }
        public void Open(string name) => host.Call("open", name);

        public void Stream(string name, int slot, StreamMode mode)
        {
            Drop(slots[slot]);
            modes[slot] = mode;
            host.Call("stream", name, slot, mode.Type, mode.Width, mode.Height, mode.Fps);
        }

        public void Close(int slot)
        {
            if (slot < 0) return;
            Drop(slots[slot]);
            host.Call("close", slot);
        }

        public bool HasEvents => listener.Changed;

        public string Poll()
        {
            var message = host.Call<string>("poll");
            if (message == null)
            {
                // Clear first, then look once more, so an event arriving in between is not lost.
                listener.Changed = false;
                message = host.Call<string>("poll");
                if (message != null) listener.Changed = true;
            }
            if (message != null) Noticed(message);
            return message;
        }

        // "started": fetch the slot's new buffer.
        void Noticed(string message)
        {
            var p = message.Split('\u001f');
            if (p.Length < 3 || p[0] != "started" || !int.TryParse(p[2], out int slot) || slot < 0 || slot > 1) return;
            var s = slots[slot];
            Drop(s);
            s.Buffer = host.Call<AndroidJavaObject>("buffer", slot);
            if (s.Buffer == null || s.Buffer.GetRawObject() == IntPtr.Zero) return;
            var view = AndroidJNI.GetDirectByteBuffer(s.Buffer.GetRawObject());
            s.Bytes = view.Reinterpret<byte>();
            s.Width = modes[slot].Width;
            s.Height = modes[slot].Height;
            if (s.Bytes.Length < s.Width * s.Height) { Drop(s); return; }
            s.Managed = new byte[s.Width * s.Height];
            s.Waiting = true;
        }

        public bool FirstPictureArrived(int slot)
        {
            var s = slots[slot];
            if (!s.Waiting || Latest(slot, 0) == 0) return false;
            s.Waiting = false;
            return true;
        }

        long Latest(int slot, long last)
        {
            latestArgs[0].i = slot;
            latestArgs[1].j = last;
            return AndroidJNI.CallLongMethod(host.GetRawObject(), latest, latestArgs);
        }

        public bool TryCopy(int slot, long last, ref EyeFrame frame, out long number, out double time)
        {
            number = 0;
            time = 0;
            var s = slots[slot];
            if (s.Managed == null) return false;
            number = Latest(slot, last);
            if (number == 0) return false;
            slotArgs[0].i = slot;
            time = AndroidJNI.CallLongMethod(host.GetRawObject(), latestNanos, slotArgs) * 1e-9;
            NativeArray<byte>.Copy(s.Bytes, s.Managed, s.Managed.Length);
            frame.Gray = s.Managed;
            frame.Width = frame.Stride = s.Width;
            frame.Height = s.Height;
            return true;
        }

        static void Drop(SlotView s)
        {
            s.Buffer?.Dispose();
            s.Buffer = null;
            s.Bytes = default;
            s.Managed = null;
            s.Waiting = false;
        }

        public void Dispose()
        {
            try
            {
                foreach (var s in slots) Drop(s);
                host.Call("dispose");
            }
            catch (Exception) { /* closing anyway */ }
            host.Dispose();
            system.Dispose();
        }
    }
}
