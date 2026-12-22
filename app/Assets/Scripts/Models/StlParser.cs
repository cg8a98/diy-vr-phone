using System;
using System.Buffers.Text;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Models
{
    /// <summary>Why the limits are what they are: two eyes at 60 fps on the phone, and the memory the loading needs.</summary>
    public static class ModelLimits
    {
        /// <summary>Drawn twice a frame next to tracking and camera view, so 600,000 triangles of GPU work at most.</summary>
        public const int MaxTriangles = 300000;
        /// <summary>A text STL of <see cref="MaxTriangles"/> triangles is about this big; the file is held in memory while read.</summary>
        public const long MaxFileBytes = 80L * 1024 * 1024;

        public static string TooBigText { get { return "File is over " + MaxFileBytes / (1024 * 1024) + " MB. Save it coarser."; } }
        public static string TooManyText(long triangles)
        {
            return "Too detailed: " + triangles.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) +
                   " triangles (limit 300,000). Save it coarser.";
        }
    }

    public sealed class StlResult
    {
        /// <summary>Three per triangle, in the file's units, Unity axes and winding, centred on the middle of the part.</summary>
        public Vector3[] Vertices;
        /// <summary>Width (x), height (y), depth (z) in the file's units.</summary>
        public Vector3 Size;
        /// <summary>Triangles dropped because they had no area or broken numbers.</summary>
        public int Dropped;
        /// <summary>Null when it worked.</summary>
        public string Error;

        public int Triangles { get { return Vertices == null ? 0 : Vertices.Length / 3; } }
    }

    /// <summary>
    /// Reads binary and text STL. STL is right-handed with Z up; Unity is left-handed with Y up. Swapping Y and Z turns
    /// one into the other without mirroring the part, and reverses the winding, so two corners are swapped too. Pure.
    /// </summary>
    public static class StlParser
    {
        private const int Header = 84, Record = 50;
        private const float MaxCoordinate = 1e7f;
        private const string Damaged = "The STL file is cut short or damaged.";

        /// <summary>STL point (x right, y away, z up) to Unity (x right, y up, z away).</summary>
        public static Vector3 ToUnity(float x, float y, float z) { return new Vector3(x, z, y); }

        /// <summary>True when the start of a file reads like a text STL (binary headers may also say "solid").</summary>
        public static bool LooksAscii(byte[] data, int length)
        {
            if (data == null) return false;
            length = Math.Min(length, data.Length);
            for (int i = 0; i < length && i < 512; i++) if (data[i] == 0) return false;
            int p = 0;
            if (length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF) p = 3;
            while (p < length && IsSpace(data[p])) p++;
            return Matches(data, p, length, "solid");
        }

        /// <summary>Binary when the length agrees with the triangle count in the header.</summary>
        private static bool CountAgrees(byte[] data, long fileLength)
        {
            if (data.Length < Header || fileLength < Header) return false;
            return Header + Record * (long)BitConverter.ToUInt32(data, 80) == fileLength;
        }

        /// <summary>Whether a file is worth calling an STL, from its first bytes (at least 512, or all of it) and its length.</summary>
        public static bool LooksLikeStl(byte[] head, long fileLength)
        {
            if (head == null) return false;
            if (CountAgrees(head, fileLength) || LooksAscii(head, head.Length)) return true;
            return fileLength > Header && (fileLength - Header) % Record == 0 && Array.IndexOf(head, (byte)0) >= 0;
        }

        public static StlResult Parse(byte[] data, int maxTriangles = ModelLimits.MaxTriangles)
        {
            if (data == null || data.Length == 0) return Fail("The file is empty.");
            // The header's count is only used to recognise the format, never to size anything.
            if (CountAgrees(data, data.Length)) return ParseBinary(data, maxTriangles);
            if (LooksAscii(data, data.Length)) return ParseAscii(data, maxTriangles);
            if (data.Length > Header && (data.Length - Header) % Record == 0 && Array.IndexOf(data, (byte)0) >= 0)
                return ParseBinary(data, maxTriangles);
            return Fail(data.Length >= Header ? Damaged : "This is not an STL file.");
        }

        private static StlResult Fail(string error) { return new StlResult { Error = error }; }

        private static StlResult ParseBinary(byte[] data, int maxTriangles)
        {
            int count = (data.Length - Header) / Record; // from the length, not from the header
            if (count > maxTriangles) return Fail(ModelLimits.TooManyText(count));
            var vertices = new List<Vector3>(count * 3);
            int dropped = 0;
            for (int t = 0; t < count; t++)
            {
                int p = Header + Record * t + 12; // skip the normal: the corners say which way the face looks
                if (!Add(vertices, Read(data, p), Read(data, p + 12), Read(data, p + 24))) dropped++;
            }
            return Finish(vertices, dropped);
        }

        private static Vector3 Read(byte[] data, int p)
        {
            return new Vector3(BitConverter.ToSingle(data, p), BitConverter.ToSingle(data, p + 4), BitConverter.ToSingle(data, p + 8));
        }

        private static StlResult ParseAscii(byte[] data, int maxTriangles)
        {
            var vertices = new List<Vector3>(1024);
            var corners = new Vector3[3];
            int corner = 0, dropped = 0, seen = 0, p = 0;
            bool ended = false;
            int start, length;
            while (Next(data, ref p, out start, out length))
            {
                if (Is(data, start, length, "vertex"))
                {
                    var v = new float[3];
                    for (int i = 0; i < 3; i++)
                    {
                        if (!Next(data, ref p, out start, out length)) return Fail(Damaged);
                        if (!TryNumber(data, start, length, out v[i])) return Fail(Damaged);
                    }
                    if (corner < 3) corners[corner] = new Vector3(v[0], v[1], v[2]);
                    corner++;
                }
                else if (Is(data, start, length, "endloop"))
                {
                    if (++seen > maxTriangles) return Fail(ModelLimits.TooManyText(seen));
                    if (corner != 3 || !Add(vertices, corners[0], corners[1], corners[2])) dropped++;
                    corner = 0;
                }
                else if (Is(data, start, length, "endsolid")) { ended = true; SkipLine(data, ref p); }
                else if (Is(data, start, length, "solid")) SkipLine(data, ref p); // the rest is a name
                else if (Is(data, start, length, "facet")) { corner = 0; ended = false; }
            }
            if (!ended) return Fail(Damaged);
            return Finish(vertices, dropped);
        }

        private static bool IsSpace(byte b) { return b == ' ' || b == '\t' || b == '\r' || b == '\n'; }

        private static void SkipLine(byte[] data, ref int p)
        {
            while (p < data.Length && data[p] != '\n' && data[p] != '\r') p++;
        }

        private static bool Next(byte[] data, ref int p, out int start, out int length)
        {
            while (p < data.Length && IsSpace(data[p])) p++;
            start = p;
            while (p < data.Length && !IsSpace(data[p])) p++;
            length = p - start;
            return length > 0;
        }

        private static bool Matches(byte[] data, int start, int end, string word)
        {
            if (start + word.Length > end) return false;
            for (int i = 0; i < word.Length; i++)
                if ((data[start + i] | 0x20) != word[i]) return false;
            return true;
        }

        private static bool Is(byte[] data, int start, int length, string word)
        {
            return length == word.Length && Matches(data, start, start + length, word);
        }

        private static bool TryNumber(byte[] data, int start, int length, out float value)
        {
            int used;
            if (Utf8Parser.TryParse(new ReadOnlySpan<byte>(data, start, length), out value, out used) && used == length) return true;
            // "nan", "-inf", "1.#QNAN": broken numbers drop their triangle, they do not stop the file.
            value = float.NaN;
            for (int i = start; i < start + length; i++)
                if (data[i] == 'n' || data[i] == 'N' || data[i] == '#') return true;
            return false;
        }

        private static bool Usable(Vector3 v)
        {
            // Comparisons with NaN are false, so NaN fails here too.
            return Mathf.Abs(v.x) <= MaxCoordinate && Mathf.Abs(v.y) <= MaxCoordinate && Mathf.Abs(v.z) <= MaxCoordinate;
        }

        /// <summary>Adds one STL triangle (STL axes and winding), unless it is broken or has no area.</summary>
        private static bool Add(List<Vector3> vertices, Vector3 a, Vector3 b, Vector3 c)
        {
            if (!Usable(a) || !Usable(b) || !Usable(c)) return false;
            double ux = (double)b.x - a.x, uy = (double)b.y - a.y, uz = (double)b.z - a.z;
            double vx = (double)c.x - a.x, vy = (double)c.y - a.y, vz = (double)c.z - a.z;
            double nx = uy * vz - uz * vy, ny = uz * vx - ux * vz, nz = ux * vy - uy * vx;
            double cross = nx * nx + ny * ny + nz * nz;
            if (!(cross > 1e-12 * (ux * ux + uy * uy + uz * uz) * (vx * vx + vy * vy + vz * vz))) return false;
            vertices.Add(ToUnity(a.x, a.y, a.z));
            vertices.Add(ToUnity(c.x, c.y, c.z)); // swapped: the axis swap turned the triangle round
            vertices.Add(ToUnity(b.x, b.y, b.z));
            return true;
        }

        private static StlResult Finish(List<Vector3> list, int dropped)
        {
            if (list.Count == 0) return Fail("The file has no usable triangles.");
            var vertices = list.ToArray();
            Vector3 min = vertices[0], max = vertices[0];
            for (int i = 1; i < vertices.Length; i++)
            {
                min = Vector3.Min(min, vertices[i]);
                max = Vector3.Max(max, vertices[i]);
            }
            Vector3 centre = (min + max) * 0.5f;
            for (int i = 0; i < vertices.Length; i++) vertices[i] -= centre;
            return new StlResult { Vertices = vertices, Size = max - min, Dropped = dropped };
        }
    }
}
