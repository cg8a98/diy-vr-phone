using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>
    /// The quiet backdrop: a gradient sky dome and a soft floor disc, vertex colours on Sprites/Default, fully opaque.
    /// Both are drawn before everything else and write no depth, so they can never cover a panel, grid, warning or window.
    /// </summary>
    public static class HomeSpaceBackdrop
    {
        public const float SkyRadius = 30f;
        public const float FloorRadius = 4f;
        public const int SkySegments = 20, SkyRings = 8, FloorSegments = 24;
        public const int SkyQueue = 1000, FloorQueue = 1001;

        private static readonly Color Zenith = new Color(0.03f, 0.04f, 0.10f, 1f);
        private static readonly Color Horizon = new Color(0.16f, 0.20f, 0.32f, 1f);
        private static readonly Color Nadir = new Color(0.05f, 0.05f, 0.08f, 1f);
        private static readonly Color FloorCentre = new Color(0.20f, 0.22f, 0.30f, 1f);
        private static readonly Color FloorMid = new Color(0.14f, 0.16f, 0.24f, 1f);

        /// <summary>The object has two children, "Sky" (move it with the head) and "Floor".</summary>
        public static GameObject Build(List<Object> owned)
        {
            Shader shader = Shader.Find("Sprites/Default");
            var root = new GameObject("HomeSpaceBackdrop");
            Part(root.transform, "Sky", SkyMesh(), shader, SkyQueue, owned);
            Part(root.transform, "Floor", FloorMesh(), shader, FloorQueue, owned);
            return root;
        }

        private static void Part(Transform parent, string name, Mesh mesh, Shader shader, int queue, List<Object> owned)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var material = new Material(shader) { renderQueue = queue };
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            owned.Add(mesh);
            owned.Add(material);
        }

        public static Mesh SkyMesh()
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (int ring = 0; ring <= SkyRings; ring++)
            {
                float latitude = Mathf.PI * ((float)ring / SkyRings - 0.5f);
                float up = Mathf.Sin(latitude);
                Color c = up >= 0f ? Color.Lerp(Horizon, Zenith, Mathf.Sqrt(up)) : Color.Lerp(Horizon, Nadir, Mathf.Sqrt(-up));
                for (int s = 0; s <= SkySegments; s++)
                {
                    float a = 2f * Mathf.PI * s / SkySegments;
                    vertices.Add(new Vector3(Mathf.Cos(latitude) * Mathf.Sin(a), up, Mathf.Cos(latitude) * Mathf.Cos(a)) * SkyRadius);
                    colors.Add(c);
                }
            }
            int row = SkySegments + 1;
            for (int ring = 0; ring < SkyRings; ring++)
                for (int s = 0; s < SkySegments; s++)
                {
                    int i = ring * row + s;
                    triangles.AddRange(new[] { i, i + row, i + 1, i + 1, i + row, i + row + 1 });
                }
            return Make("HomeSpaceSky", vertices, colors, triangles);
        }

        public static Mesh FloorMesh()
        {
            var vertices = new List<Vector3> { Vector3.zero };
            var colors = new List<Color> { FloorCentre };
            var triangles = new List<int>();
            for (int s = 0; s < FloorSegments; s++)
            {
                float a = 2f * Mathf.PI * s / FloorSegments;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                vertices.Add(dir * FloorRadius * 0.55f);
                colors.Add(FloorMid);
                vertices.Add(dir * FloorRadius);
                colors.Add(Color.Lerp(Horizon, Nadir, 0.5f)); // fades into the sky below the horizon
            }
            for (int s = 0; s < FloorSegments; s++)
            {
                int inner = 1 + s * 2, outer = inner + 1;
                int nextInner = 1 + (s + 1) % FloorSegments * 2, nextOuter = nextInner + 1;
                triangles.AddRange(new[] { 0, inner, nextInner, inner, outer, nextOuter, inner, nextOuter, nextInner });
            }
            return Make("HomeSpaceFloor", vertices, colors, triangles);
        }

        private static Mesh Make(string name, List<Vector3> vertices, List<Color> colors, List<int> triangles)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, new List<Vector2>(new Vector2[vertices.Count]));
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
