using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

namespace DiyVr.Tests.ModelViewing
{
    /// <summary>Test parts made in code (no CAD files in git).</summary>
    internal static class TestShapes
    {
        private static readonly Vector3 O = Vector3.zero;
        private static readonly Vector3 X = new Vector3(10, 0, 0), Y = new Vector3(0, 20, 0), Z = new Vector3(0, 0, 30);

        /// <summary>A lopsided corner piece in STL axes: legs 10 (x), 20 (y), 30 (z). Faces wound outwards, right-handed.</summary>
        public static readonly Vector3[] Corner = { O, Y, X, O, X, Z, O, Z, Y, X, Y, Z };

        public static byte[] Binary(Vector3[] v, string header = "made in a test", int? claimedCount = null)
        {
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            var head = new byte[80];
            Encoding.ASCII.GetBytes(header).CopyTo(head, 0);
            w.Write(head);
            w.Write((uint)(claimedCount ?? v.Length / 3));
            for (int i = 0; i < v.Length; i += 3)
            {
                for (int k = 0; k < 3; k++) w.Write(0f); // normal, ignored
                for (int c = 0; c < 3; c++) { w.Write(v[i + c].x); w.Write(v[i + c].y); w.Write(v[i + c].z); }
                w.Write((ushort)0);
            }
            w.Flush();
            return stream.ToArray();
        }

        public static string Ascii(Vector3[] v)
        {
            var s = new StringBuilder("solid my vertex part\n");
            for (int i = 0; i < v.Length; i += 3)
            {
                s.Append(" facet normal 0 0 0\r\n  outer loop\n");
                for (int c = 0; c < 3; c++)
                    s.AppendFormat(CultureInfo.InvariantCulture, "   vertex {0:0.000000e+00} {1} {2}\n", v[i + c].x, v[i + c].y, v[i + c].z);
                s.Append("  endloop\n endfacet\n");
            }
            return s.Append("endsolid my vertex part\n").ToString();
        }

        public static byte[] Bytes(string text) { return Encoding.ASCII.GetBytes(text); }

        /// <summary>A .glb with one triangle: 2 m along x, 1 m up.</summary>
        public static byte[] Glb(string extraJson = "")
        {
            float[] positions = { 0, 0, 0, 2, 0, 0, 0, 1, 0 };
            string json = "{\"asset\":{\"version\":\"2.0\"}," + extraJson + "\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}]," +
                          "\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],\"buffers\":[{\"byteLength\":36}]," +
                          "\"bufferViews\":[{\"buffer\":0,\"byteOffset\":0,\"byteLength\":36}]," +
                          "\"accessors\":[{\"bufferView\":0,\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[0,0,0],\"max\":[2,1,0]}]}";
            while (json.Length % 4 != 0) json += " ";
            var stream = new MemoryStream();
            var w = new BinaryWriter(stream);
            w.Write(0x46546C67u);
            w.Write(2u);
            w.Write((uint)(12 + 8 + json.Length + 8 + 36));
            w.Write((uint)json.Length);
            w.Write(0x4E4F534Au);
            w.Write(Encoding.ASCII.GetBytes(json));
            w.Write(36u);
            w.Write(0x004E4942u);
            foreach (float f in positions) w.Write(f);
            w.Flush();
            return stream.ToArray();
        }

        public static string TempDir()
        {
            string dir = Path.Combine(Path.GetTempPath(), "diyvr-models-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            return dir;
        }
    }
}
