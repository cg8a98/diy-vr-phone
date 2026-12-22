using System;
using System.Diagnostics;
using System.Threading;
using AOT;
using DiyVr.Movies;
using DiyVr.Stereo;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace DiyVr.PcVr
{
    /// <summary>
    /// The PC's picture. ALVR hands each video packet to <see cref="OnVideoPacket"/> (its own thread), which copies it into a
    /// small ring; a feeder thread gives it to our MediaCodec decoder (Java, PcVrVideoDecoder); Unity's render thread draws the
    /// newest decoded picture into a texture; the main thread shows it on one rectangle per eye, turned to the head rotation
    /// it was rendered for. No ALVR graphics or decoder code is used. All failures end as a readable <see cref="Problem"/>.
    /// </summary>
    public sealed unsafe class PcVrVideo
    {
        private const int QueueSlots = 4;
        private const int SlotBytes = 4 * 1024 * 1024;
        private const float QuadDistance = 1f;
        private const float SurfaceTimeoutSeconds = 5f;

        // Static: ALVR's thread may still call in while everything else is being torn down. Never freed.
        private static readonly PcVrFrameQueue Queue = new PcVrFrameQueue(QueueSlots, SlotBytes);
        private static readonly PcVrFrameLog Log = new PcVrFrameLog();
        private static readonly AutoResetEvent Wake = new AutoResetEvent(false);
        private static readonly Stopwatch Clock = Stopwatch.StartNew();
        private static readonly IntPtr[] SlotPointers = new IntPtr[QueueSlots];
        private static NativeArray<sbyte>[] _slots;
        private static volatile bool _accept;

        private readonly PcVrRetryPolicy _retry = new PcVrRetryPolicy();
        private readonly PcVrStats _stats = new PcVrStats();
        private readonly Texture2D[] _textures = new Texture2D[3];
        private readonly GameObject[] _quads = new GameObject[2];
        private readonly Mesh[] _meshes = new Mesh[2];
        private readonly AlvrFovData[] _fovs = new AlvrFovData[2];
        private Material _material;

        private AndroidJavaObject _java;
        private int _renderSlot = -1;
        private Thread _feeder;
        private volatile bool _feed;
        private volatile float _decodeMs;
        private byte[] _setup;
        private PcVrCodec _codec;
        private Vector2Int _size;
        private float _beganAt;
        private int _errorCount;
        private long _published = -1;
        private ulong _toSubmit;
        private Quaternion _frameRotation = Quaternion.identity;
        private IntPtr _mPublished, _mErrorCount, _mQueue, _mTake;
        private readonly jvalue[] _noArgs = new jvalue[0];

        public bool HasPicture { get; private set; }
        /// <summary>Why there is no picture, or empty.</summary>
        public string Problem { get; private set; }
        /// <summary>Codec, size, frames per second, decode time and delay; refreshed once a second.</summary>
        public string StatsLine { get; private set; }

        public PcVrVideo() { Problem = ""; StatsLine = ""; }

        public void RecordPose(ulong timestampNs, Quaternion headRotation) { Log.Sent(timestampNs, headRotation); }

        /// <summary>Registers the packet receiver with ALVR (again = ask for a fresh full picture).</summary>
        public void Register() { AlvrNative.SetDecoderInput(OnVideoPacket); }

        [MonoPInvokeCallback(typeof(AlvrDecoderInput))]
        private static bool OnVideoPacket(AlvrVideoFrameData frame)
        {
            try
            {
                int slot;
                if (!_accept || frame.buffer == IntPtr.Zero || !Queue.TryAcquire((long)frame.size, out slot)) return false;
                UnsafeUtility.MemCpy((void*)SlotPointers[slot], (void*)frame.buffer, (long)frame.size);
                Log.Arrived(frame.timestampNs, Clock.Elapsed.TotalSeconds);
                Queue.Commit(slot, (int)frame.size, frame.timestampNs);
                Wake.Set();
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// <summary>Codec setup from the PC. Only the first one of a connection counts (ALVR's rule).</summary>
        public void OnDecoderConfig(PcVrCodec codec, byte[] setup)
        {
            if (_setup != null || setup == null) return;
            _codec = codec;
            _setup = setup;
        }

        /// <summary>A stream started with this size per eye.</summary>
        public void Begin(uint viewWidth, uint viewHeight, bool foveated, float now)
        {
            byte[] setup = _setup; // may have arrived just before the start event
            PcVrCodec codec = _codec;
            End();
            _setup = setup;
            _codec = codec;
            if (foveated) { Problem = "PC picture: switch Foveated encoding off in ALVR"; return; }
            _size = PcVrVideoMath.TextureSize(viewWidth, viewHeight);
            _beganAt = now;
            CreateSurface();
        }

        private void CreateSurface()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                _java = new AndroidJavaObject("com.diyvr.pcvr.PcVrVideoDecoder", _size.x, _size.y);
                IntPtr cls = AndroidJNI.GetObjectClass(_java.GetRawObject());
                _mPublished = AndroidJNI.GetMethodID(cls, "getPublished", "()J");
                _mErrorCount = AndroidJNI.GetMethodID(cls, "getErrorCount", "()I");
                _mQueue = AndroidJNI.GetMethodID(cls, "queueInput", "(Ljava/nio/ByteBuffer;IJ)I");
                _mTake = AndroidJNI.GetMethodID(cls, "takeDecodedUs", "()J");
                AndroidJNI.DeleteLocalRef(cls);
                _renderSlot = RenderThreadBridge.Register(_java);
                if (_renderSlot < 0) { Problem = "PC picture: no free video slot, restart the app"; return; }
                RenderThreadBridge.IssueSlot(_renderSlot, RenderThreadBridge.EventInit);
            }
            catch (Exception)
            {
                Problem = "PC picture: the video decoder is missing in this build";
            }
#endif
        }

        /// <summary>Stream over (or the mode off). Safe to call at any time; must run before the ALVR client is stopped.</summary>
        public void End()
        {
            StopDecoder();
            if (_java != null)
            {
                // The release event runs on the render thread and frees the slot; the bridge keeps the Java object until then.
                if (_renderSlot >= 0) RenderThreadBridge.IssueSlot(_renderSlot, RenderThreadBridge.EventRelease);
                _java = null;
            }
            _renderSlot = -1;
            for (int i = 0; i < _textures.Length; i++) { Kill(_textures[i]); _textures[i] = null; }
            for (int i = 0; i < 2; i++) { Kill(_quads[i]); Kill(_meshes[i]); _quads[i] = null; _meshes[i] = null; }
            Kill(_material);
            _material = null;
            _setup = null;
            _published = -1;
            _toSubmit = 0;
            _errorCount = 0;
            HasPicture = false;
            Problem = "";
            StatsLine = "";
            _retry.Reset();
            _stats.Reset();
            Log.Clear();
        }

        private void StartDecoder(float now)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            EnsureBuffers();
            string error = _java.Call<string>("configure", PcVrVideoMath.Mime(_codec), (sbyte[])(Array)_setup);
            if (error != null) { Failed(now); return; }
            Queue.Clear();
            _feed = true;
            _feeder = new Thread(Feed) { IsBackground = true, Name = "PcVrFeeder" };
            _feeder.Start(_java);
            _accept = true;
            Register(); // asks for a fresh full picture
#endif
        }

        private void StopDecoder()
        {
            _accept = false;
            _feed = false;
            Wake.Set();
            if (_feeder != null)
            {
                _feeder.Join(); // every step of the loop is bounded to a few milliseconds
                _feeder = null;
                if (_java != null) _java.Call("stopCodec");
            }
            Queue.Clear();
        }

        private void Failed(float now)
        {
            StopDecoder();
            if (_retry.Fail(now)) return; // the next Tick starts it again
            Problem = PcVrVideoMath.DecoderFailedText(_codec);
        }

        private static void EnsureBuffers()
        {
            if (_slots != null) return;
            _slots = new NativeArray<sbyte>[QueueSlots];
            for (int i = 0; i < QueueSlots; i++)
            {
                _slots[i] = new NativeArray<sbyte>(SlotBytes, Allocator.Persistent);
                SlotPointers[i] = (IntPtr)NativeArrayUnsafeUtility.GetUnsafePtr(_slots[i]);
            }
        }

        private void Feed(object javaObject)
        {
            var java = (AndroidJavaObject)javaObject;
            AndroidJNI.AttachCurrentThread();
            var buffers = new IntPtr[QueueSlots];
            var args = new jvalue[3];
            var none = new jvalue[0];
            try
            {
                IntPtr obj = java.GetRawObject();
                for (int i = 0; i < QueueSlots; i++)
                {
                    IntPtr local = AndroidJNI.NewDirectByteBuffer(_slots[i]);
                    buffers[i] = AndroidJNI.NewGlobalRef(local);
                    AndroidJNI.DeleteLocalRef(local);
                }
                while (_feed)
                {
                    long us;
                    while ((us = AndroidJNI.CallLongMethod(obj, _mTake, none)) >= 0)
                    {
                        PcVrFrameLog.Entry entry;
                        if (!Log.TryGet((ulong)us, out entry)) continue;
                        _decodeMs = (float)((Clock.Elapsed.TotalSeconds - entry.ArrivedSeconds) * 1000.0);
                        AlvrNative.ReportFrameDecoded(entry.TimestampNs);
                    }
                    int slot, size;
                    ulong ts;
                    if (!Queue.TryPeek(out slot, out size, out ts)) { Wake.WaitOne(2); continue; }
                    args[0].l = buffers[slot];
                    args[1].i = size;
                    args[2].j = (long)(ts / 1000UL);
                    if (AndroidJNI.CallIntMethod(obj, _mQueue, args) != 1) Queue.Release(); // 1 = decoder busy, try again
                }
            }
            catch (Exception)
            {
                // The main thread sees no new pictures; ALVR keeps asking for fresh ones as the ring fills.
            }
            finally
            {
                for (int i = 0; i < QueueSlots; i++)
                    if (buffers[i] != IntPtr.Zero) AndroidJNI.DeleteGlobalRef(buffers[i]);
                AndroidJNI.DetachCurrentThread();
            }
        }

        /// <summary>Once per frame while streaming. <paramref name="visible"/> false hides the picture (camera view shown).</summary>
        public void Tick(StereoRig rig, bool visible, float now, double poseClockSeconds, float frameSeconds)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_java == null || _renderSlot < 0) return;
            if (_toSubmit != 0)
            {
                AlvrNative.ReportSubmit(_toSubmit, (ulong)(frameSeconds * 1e9f));
                _toSubmit = 0;
            }
            RenderThreadBridge.IssueSlot(_renderSlot, RenderThreadBridge.EventUpdate);
            int errors = AndroidJNI.CallIntMethod(_java.GetRawObject(), _mErrorCount, _noArgs);
            if (errors != _errorCount) { _errorCount = errors; Failed(now); }

            if (Problem.Length == 0 && _feeder == null)
            {
                if (_java.Call<bool>("isReady")) { if (_setup != null) StartDecoder(now); }
                else if (now - _beganAt > SurfaceTimeoutSeconds) Problem = "PC picture: the video screen could not be set up";
            }

            long published = AndroidJNI.CallLongMethod(_java.GetRawObject(), _mPublished, _noArgs);
            if (published >= 0 && published != _published && Show((int)(published & 3)))
            {
                _published = published;
                PcVrFrameLog.Entry entry;
                if (Log.TryGet((ulong)(published >> 2), out entry))
                {
                    if (entry.HasPose) _frameRotation = entry.Rotation;
                    AlvrNative.ReportCompositorStart(entry.TimestampNs);
                    _toSubmit = entry.TimestampNs;
                    _stats.Frame(_decodeMs, (float)((poseClockSeconds - entry.TimestampNs * 1e-9 + frameSeconds) * 1000.0));
                }
                HasPicture = true;
                Problem = "";
            }
            if (_stats.Tick(now) && HasPicture)
                StatsLine = PcVrVideoMath.StatsLine(_codec, _size.x, _size.y, _stats.Fps, _stats.DecodeMs, _stats.LatencyMs);
            Place(rig, visible && HasPicture);
#endif
        }

        private bool Show(int slot)
        {
            if (slot < 0 || slot >= _textures.Length) return false;
            if (_textures[slot] == null)
            {
                int id = _java.Call<int>("getTextureId", slot);
                if (id == 0) return false;
                // linear = true: stored sRGB-encoded, the shader converts (same as the cinema).
                _textures[slot] = Texture2D.CreateExternalTexture(_size.x, _size.y, TextureFormat.RGBA32, false, true, (IntPtr)id);
                _textures[slot].filterMode = FilterMode.Bilinear;
                _textures[slot].wrapMode = TextureWrapMode.Clamp;
            }
            if (_material == null)
            {
                Shader shader = Resources.Load<Shader>("PcVrVideo");
                if (shader == null) { Problem = "PC picture: the picture shader is missing"; return false; }
                _material = new Material(shader) { name = "PcVrVideo" };
            }
            _material.mainTexture = _textures[slot];
            return true;
        }

        private void Place(StereoRig rig, bool visible)
        {
            if (_material == null || rig == null) return;
            for (int i = 0; i < 2; i++)
            {
                Camera eye = i == 0 ? rig.LeftEye : rig.RightEye;
                if (eye == null) continue;
                AlvrFovData fov = PcVrHost.EyeFov(rig, i == 0 ? EyeSide.Left : EyeSide.Right);
                if (_quads[i] == null || !fov.Equals(_fovs[i])) BuildQuad(i, fov);
                _quads[i].transform.SetPositionAndRotation(eye.transform.position, _frameRotation);
                if (_quads[i].activeSelf != visible) _quads[i].SetActive(visible);
            }
        }

        private void BuildQuad(int i, AlvrFovData fov)
        {
            Kill(_quads[i]);
            Kill(_meshes[i]);
            _fovs[i] = fov;
            var mesh = new Mesh { name = "PcVrQuad" };
            mesh.vertices = PcVrVideoMath.Corners(fov, QuadDistance);
            mesh.uv = PcVrVideoMath.Uvs(i == 0);
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateBounds();
            _meshes[i] = mesh;
            var go = new GameObject(i == 0 ? "PcVr Picture Left" : "PcVr Picture Right")
            {
                layer = i == 0 ? PcVrOverlayView.LeftVideoLayer : PcVrOverlayView.RightVideoLayer
            };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = _material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            UnityEngine.Object.DontDestroyOnLoad(go);
            _quads[i] = go;
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }
}
