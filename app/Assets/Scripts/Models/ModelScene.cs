using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using DiyVr.Ui;
using GLTFast;
using GLTFast.Logging;
using GLTFast.Materials;
using UnityEngine;
using UnityEngine.Rendering;
using MaterialBase = GLTFast.Schema.MaterialBase;
using Object = UnityEngine.Object;

namespace DiyVr.Models
{
    /// <summary>The one look of every part: a matte colour, lit from a fixed direction, or see-through.</summary>
    public static class ModelLook
    {
        public const string ShaderName = "DiyVr/ModelMatte";
        public const float SeeThroughAlpha = 0.35f;
        public static readonly string[] ColourNames = { "Grey", "Blue", "Orange", "Green" };
        private static readonly Color[] Colours =
        {
            new Color(0.75f, 0.77f, 0.80f), new Color(0.30f, 0.55f, 0.95f),
            new Color(0.95f, 0.58f, 0.18f), new Color(0.35f, 0.78f, 0.45f)
        };

        public static Material NewMaterial()
        {
            Shader shader = Resources.Load<Shader>("ModelMatte");
            if (shader == null) shader = Shader.Find(ShaderName);
            if (shader == null) throw new InvalidOperationException("The model shader is missing from the app.");
            var material = new Material(shader) { name = "ModelMatte" };
            Apply(material, 0, false);
            return material;
        }

        public static void Apply(Material m, int colour, bool seeThrough)
        {
            Color c = Colours[colour % Colours.Length];
            c.a = seeThrough ? SeeThroughAlpha : 1f;
            m.color = c;
            m.SetFloat("_SrcBlend", (float)(seeThrough ? BlendMode.SrcAlpha : BlendMode.One));
            m.SetFloat("_DstBlend", (float)(seeThrough ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            m.SetFloat("_ZWrite", seeThrough ? 0f : 1f);
            m.renderQueue = (int)(seeThrough ? RenderQueue.Transparent : RenderQueue.Geometry);
        }
    }

    /// <summary>A loaded part (or why there is none). <see cref="Content"/> holds the mesh in the file's own units.</summary>
    public sealed class LoadedModel
    {
        public GameObject Content;
        public Vector3 Centre;
        public Vector3 Size;
        public int Triangles;
        public bool IsGlb;
        public string Error;
        public Material Material;

        internal GltfImport Import;
        internal readonly List<Object> Owned = new List<Object>();

        public bool Ok { get { return Error == null && Content != null; } }

        public void Unload()
        {
            if (Content != null) ModelScene.Kill(Content);
            Content = null;
            if (Import != null)
            {
                try { Import.Dispose(); }
                catch (Exception) { /* freeing is best effort */ }
                Import = null;
            }
            for (int i = 0; i < Owned.Count; i++) ModelScene.Kill(Owned[i]);
            Owned.Clear();
        }
    }

    public static class ModelScene
    {
        public const float RulerLength = 0.1f;

        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        public static LoadedModel BuildStl(StlResult stl)
        {
            var model = new LoadedModel { Error = stl.Error };
            if (stl.Error != null) return model;
            try
            {
                var triangles = new int[stl.Vertices.Length];
                for (int i = 0; i < triangles.Length; i++) triangles[i] = i;
                var mesh = new Mesh { name = "Part", indexFormat = IndexFormat.UInt32 };
                mesh.vertices = stl.Vertices;
                mesh.triangles = triangles;
                mesh.RecalculateBounds();
                model.Owned.Add(mesh);
                model.Material = ModelLook.NewMaterial();
                model.Owned.Add(model.Material);
                model.Content = MeshObject("Part", null, mesh, model.Material);
                model.Size = stl.Size;
                model.Triangles = stl.Triangles;
            }
            catch (Exception e)
            {
                model.Unload();
                model.Error = e.Message;
            }
            return model;
        }

        public static async Task<LoadedModel> BuildGlbAsync(byte[] glb, IDeferAgent deferAgent = null)
        {
            var model = new LoadedModel { IsGlb = true, Error = GlbCheck.Problem(glb) };
            if (model.Error != null) return model;
            try
            {
                model.Material = ModelLook.NewMaterial();
                model.Owned.Add(model.Material);
                model.Import = new GltfImport(null, deferAgent, new OneMaterial(model.Material), new QuietLog());
                bool ok = await model.Import.Load(glb, null, new ImportSettings { GenerateMipMaps = false });
                if (ok)
                {
                    model.Content = new GameObject("Part");
                    if (model.Import.DefaultSceneIndex.HasValue)
                        ok = await model.Import.InstantiateMainSceneAsync(model.Content.transform);
                    else
                        ok = model.Import.SceneCount > 0 && await model.Import.InstantiateSceneAsync(model.Content.transform, 0);
                }
                if (ok) Measure(model);
                else model.Error = "Could not read this .glb file.";
                if (model.Error == null && model.Triangles == 0) model.Error = "The file has no triangles.";
                if (model.Error == null && model.Triangles > ModelLimits.MaxTriangles) model.Error = ModelLimits.TooManyText(model.Triangles);
            }
            catch (Exception e)
            {
                model.Error = "Could not read this .glb file (" + e.GetType().Name + ").";
            }
            if (model.Error != null) model.Unload();
            return model;
        }

        // Strips cameras and lights the file may carry, gives every mesh the matte material, finds the box around it.
        private static void Measure(LoadedModel model)
        {
            GameObject root = model.Content;
            foreach (Camera c in root.GetComponentsInChildren<Camera>(true)) { c.enabled = false; Kill(c); }
            foreach (Light l in root.GetComponentsInChildren<Light>(true)) { l.enabled = false; Kill(l); }
            Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
            long triangles = 0;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            {
                var skinned = r as SkinnedMeshRenderer;
                var filter = r.GetComponent<MeshFilter>();
                Mesh mesh = skinned != null ? skinned.sharedMesh : filter != null ? filter.sharedMesh : null;
                if (mesh == null) continue;
                var materials = new Material[mesh.subMeshCount];
                for (int s = 0; s < materials.Length; s++)
                {
                    materials[s] = model.Material;
                    if (mesh.GetTopology(s) == MeshTopology.Triangles) triangles += mesh.GetIndexCount(s) / 3;
                }
                r.sharedMaterials = materials;
                Plain(r);
                Matrix4x4 toRoot = root.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                Bounds b = mesh.bounds;
                for (int k = 0; k < 8; k++)
                {
                    Vector3 corner = b.center + Vector3.Scale(b.extents,
                        new Vector3((k & 1) == 0 ? -1 : 1, (k & 2) == 0 ? -1 : 1, (k & 4) == 0 ? -1 : 1));
                    Vector3 p = toRoot.MultiplyPoint3x4(corner);
                    min = Vector3.Min(min, p);
                    max = Vector3.Max(max, p);
                }
            }
            model.Triangles = (int)Math.Min(triangles, int.MaxValue);
            if (triangles == 0) return;
            model.Centre = (min + max) * 0.5f;
            model.Size = max - min;
        }

        private static void Plain(Renderer r)
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            Plain(r);
            return go;
        }

        /// <summary>A real 100 mm bar with a tick every 10 mm, from x = 0 to x = 0.1. Never scaled with the part.</summary>
        public static GameObject BuildRuler(Transform parent, List<Object> owned)
        {
            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            Box(vertices, triangles, new Vector3(0f, 0f, -0.001f), new Vector3(RulerLength, 0.003f, 0.001f));
            for (int i = 0; i <= 10; i++)
            {
                float x = i * 0.01f, height = i % 5 == 0 ? 0.014f : 0.008f;
                Box(vertices, triangles, new Vector3(x - 0.0004f, 0f, -0.001f), new Vector3(x + 0.0004f, height, 0.001f));
            }
            var mesh = new Mesh { name = "Ruler" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            Material material = ModelLook.NewMaterial();
            material.color = new Color(1f, 0.9f, 0.3f);
            owned.Add(mesh);
            owned.Add(material);
            GameObject ruler = MeshObject("Ruler", parent, mesh, material);
            UiVisuals.MakeText("Text", ruler.transform, new Vector3(RulerLength * 0.5f, 0.028f, 0f), 0.018f,
                TextAnchor.MiddleCenter, Color.white).text = "100 mm";
            return ruler;
        }

        private static void Box(List<Vector3> v, List<int> t, Vector3 min, Vector3 max)
        {
            int n = v.Count;
            for (int k = 0; k < 8; k++)
                v.Add(new Vector3((k & 1) == 0 ? min.x : max.x, (k & 2) == 0 ? min.y : max.y, (k & 4) == 0 ? min.z : max.z));
            int[] faces = { 0, 2, 3, 0, 3, 1, 1, 3, 7, 1, 7, 5, 5, 7, 6, 5, 6, 4, 4, 6, 2, 4, 2, 0, 2, 6, 7, 2, 7, 3, 4, 0, 1, 4, 1, 5 };
            foreach (int i in faces) t.Add(n + i);
        }

        /// <summary>glTFast asks for materials: every part of the file gets our one matte material.</summary>
        private sealed class OneMaterial : IMaterialGenerator
        {
            private readonly Material _material;
            public OneMaterial(Material material) { _material = material; }
            public Material GetDefaultMaterial(bool pointsSupport = false) { return _material; }
            public Material GenerateMaterial(MaterialBase gltfMaterial, IGltfReadable gltf, bool pointsSupport = false) { return _material; }
            public void SetLogger(ICodeLogger logger) { }
        }

        /// <summary>glTFast's messages can hold names from the file: none of them reach the log.</summary>
        private sealed class QuietLog : ICodeLogger
        {
            public void Error(LogCode code, params string[] messages) { }
            public void Warning(LogCode code, params string[] messages) { }
            public void Info(LogCode code, params string[] messages) { }
            public void Error(string message) { }
            public void Warning(string message) { }
            public void Info(string message) { }
        }
    }
}
