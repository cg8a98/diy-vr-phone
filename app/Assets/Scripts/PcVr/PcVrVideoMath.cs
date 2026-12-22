using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace DiyVr.PcVr
{
    /// <summary>Video codec numbers of alvr_client_core.h.</summary>
    public enum PcVrCodec : byte { H264 = 0, Hevc = 1, AV1 = 2 }

    /// <summary>
    /// Pure maths for showing a streamed frame. The frame for one eye was rendered by the PC for a head rotation that is a
    /// little old. It is put on a rectangle that fills exactly the field of view it was rendered with, turned to that old
    /// rotation and centred on the eye's CURRENT position, then seen by the live eye camera. When the head has turned since,
    /// the picture stays where it belongs in the room and black shows at the edge.
    /// </summary>
    public static class PcVrVideoMath
    {
        public const int MaxTextureSide = 4096;

        /// <summary>Corners (bottom-left, bottom-right, top-right, top-left) in the frame's own space (+z forward).</summary>
        public static Vector3[] Corners(AlvrFovData fov, float distance)
        {
            float l = Mathf.Tan(fov.Left) * distance, r = Mathf.Tan(fov.Right) * distance;
            float u = Mathf.Tan(fov.Up) * distance, d = Mathf.Tan(fov.Down) * distance;
            return new[] { new Vector3(l, d, distance), new Vector3(r, d, distance), new Vector3(r, u, distance), new Vector3(l, u, distance) };
        }

        /// <summary>World position of a corner: eye position now, rotation of the frame.</summary>
        public static Vector3 CornerWorld(Vector3 corner, Vector3 eyePosition, Quaternion frameRotation)
        {
            return eyePosition + frameRotation * corner;
        }

        /// <summary>Texture coordinates of one eye's half of the side-by-side picture, same corner order.</summary>
        public static Vector2[] Uvs(bool left)
        {
            float u0 = left ? 0f : 0.5f, u1 = u0 + 0.5f;
            return new[] { new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, 1f), new Vector2(u0, 1f) };
        }

        /// <summary>Size of the texture for both eyes, from the per-eye size the PC negotiated.</summary>
        public static Vector2Int TextureSize(uint viewWidth, uint viewHeight)
        {
            long w = viewWidth * 2L, h = viewHeight;
            return new Vector2Int((int)System.Math.Max(64L, System.Math.Min(w, MaxTextureSide)),
                (int)System.Math.Max(64L, System.Math.Min(h, MaxTextureSide)));
        }

        public static string Mime(PcVrCodec codec)
        {
            return codec == PcVrCodec.H264 ? "video/avc" : codec == PcVrCodec.Hevc ? "video/hevc" : "video/av01";
        }

        public static string CodecName(PcVrCodec codec)
        {
            return codec == PcVrCodec.H264 ? "H.264" : codec == PcVrCodec.Hevc ? "HEVC" : "AV1";
        }

        public static string DecoderFailedText(PcVrCodec codec)
        {
            return codec == PcVrCodec.H264
                ? "PC picture: the phone cannot play this video. In ALVR lower the resolution or bitrate"
                : "PC picture: " + CodecName(codec) + " not possible, set H.264 in ALVR";
        }

        public static string StatsLine(PcVrCodec codec, int width, int height, int fps, float decodeMs, float latencyMs)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} {1}x{2}, {3} fps, decode {4:0} ms, delay {5:0} ms",
                CodecName(codec), width, height, fps, decodeMs, latencyMs);
        }
    }

    /// <summary>
    /// Bookkeeping of a fixed ring of input buffers between the network thread (one producer) and the decoder feeder (one
    /// consumer). Never grows: when full the new frame is refused, and ALVR then asks the PC for a fresh full picture.
    /// </summary>
    public sealed class PcVrFrameQueue
    {
        private readonly int[] _sizes;
        private readonly ulong[] _stamps;
        private readonly int _slotBytes;
        private int _head, _count;

        public PcVrFrameQueue(int slots, int slotBytes) { _sizes = new int[slots]; _stamps = new ulong[slots]; _slotBytes = slotBytes; }

        public int Count { get { lock (this) return _count; } }

        /// <summary>The slot to write into, or false when full or the frame is too big.</summary>
        public bool TryAcquire(long size, out int slot)
        {
            lock (this)
            {
                slot = (_head + _count) % _sizes.Length;
                return size > 0 && size <= _slotBytes && _count < _sizes.Length;
            }
        }

        public void Commit(int slot, int size, ulong timestampNs)
        {
            lock (this) { _sizes[slot] = size; _stamps[slot] = timestampNs; _count++; }
        }

        public bool TryPeek(out int slot, out int size, out ulong timestampNs)
        {
            lock (this)
            {
                slot = _head;
                size = _sizes[_head];
                timestampNs = _stamps[_head];
                return _count > 0;
            }
        }

        public void Release()
        {
            lock (this)
            {
                if (_count == 0) return;
                _head = (_head + 1) % _sizes.Length;
                _count--;
            }
        }

        /// <summary>Only while the consumer is stopped.</summary>
        public void Clear()
        {
            lock (this) { _head = (_head + _count) % _sizes.Length; _count = 0; }
        }
    }

    /// <summary>
    /// Remembers, per timestamp, the head rotation we sent and when the frame arrived. The decoder keeps microseconds, so
    /// lookups are by microsecond; the exact nanosecond value ALVR knows is kept and returned. Fixed size, no garbage.
    /// </summary>
    public sealed class PcVrFrameLog
    {
        public struct Entry { public ulong TimestampNs; public Quaternion Rotation; public double ArrivedSeconds; public bool HasPose; }

        private readonly Entry[] _entries;
        private int _next;

        public PcVrFrameLog(int capacity = 256) { _entries = new Entry[capacity]; }

        private int Find(ulong timestampUs)
        {
            for (int k = 1; k <= _entries.Length; k++)
            {
                int i = (_next - k + _entries.Length) % _entries.Length;
                if (_entries[i].TimestampNs != 0 && _entries[i].TimestampNs / 1000UL == timestampUs) return i;
            }
            return -1;
        }

        private int FindOrAdd(ulong timestampNs)
        {
            int i = Find(timestampNs / 1000UL);
            if (i >= 0) return i;
            i = _next;
            _next = (_next + 1) % _entries.Length;
            _entries[i] = new Entry { TimestampNs = timestampNs, Rotation = Quaternion.identity };
            return i;
        }

        public void Sent(ulong timestampNs, Quaternion rotation)
        {
            lock (this) { int i = FindOrAdd(timestampNs); _entries[i].Rotation = rotation; _entries[i].HasPose = true; }
        }

        public void Arrived(ulong timestampNs, double seconds)
        {
            lock (this) _entries[FindOrAdd(timestampNs)].ArrivedSeconds = seconds;
        }

        public bool TryGet(ulong timestampUs, out Entry entry)
        {
            lock (this)
            {
                int i = Find(timestampUs);
                entry = i >= 0 ? _entries[i] : default(Entry);
                return i >= 0;
            }
        }

        public void Clear()
        {
            lock (this) { System.Array.Clear(_entries, 0, _entries.Length); _next = 0; }
        }
    }

    /// <summary>Allows a few decoder restarts; too many in a short time means the video cannot be played.</summary>
    public sealed class PcVrRetryPolicy
    {
        public const int MaxFailures = 3;
        public const float WindowSeconds = 30f;
        private readonly List<float> _failures = new List<float>();

        /// <summary>Notes a failure. True = try again.</summary>
        public bool Fail(float now)
        {
            _failures.RemoveAll(t => now - t > WindowSeconds);
            _failures.Add(now);
            return _failures.Count < MaxFailures;
        }

        public void Reset() { _failures.Clear(); }
    }

    /// <summary>Frames per second and average decode and total delay, updated once a second.</summary>
    public sealed class PcVrStats
    {
        private float _since = -1f;
        private int _frames;
        private float _decodeSum, _latencySum;

        public int Fps { get; private set; }
        public float DecodeMs { get; private set; }
        public float LatencyMs { get; private set; }

        public void Frame(float decodeMs, float latencyMs) { _frames++; _decodeSum += decodeMs; _latencySum += latencyMs; }

        /// <summary>True when the numbers were just refreshed.</summary>
        public bool Tick(float now)
        {
            if (_since < 0f) { _since = now; return false; }
            float span = now - _since;
            if (span < 1f) return false;
            Fps = Mathf.RoundToInt(_frames / span);
            DecodeMs = _frames > 0 ? _decodeSum / _frames : 0f;
            LatencyMs = _frames > 0 ? _latencySum / _frames : 0f;
            _frames = 0; _decodeSum = 0f; _latencySum = 0f; _since = now;
            return true;
        }

        public void Reset() { _since = -1f; _frames = 0; _decodeSum = _latencySum = 0f; Fps = 0; DecodeMs = LatencyMs = 0f; }
    }
}
