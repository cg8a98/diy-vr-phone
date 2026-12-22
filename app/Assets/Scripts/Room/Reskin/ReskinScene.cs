using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>The floating glowing collectibles: small spinning gems with a "pop" when collected. Built in code, no assets.</summary>
    public sealed class ReskinScene
    {
        public const float GemSize = 0.16f;
        public const float PopSeconds = 0.35f;

        private readonly GameObject _root;
        private readonly Transform[] _items;
        private readonly Material[] _materials;
        private readonly float[] _popStart;
        private readonly Vector3[] _basePos;
        private readonly Mesh _mesh;

        public GameObject Root { get { return _root; } }
        public int Count { get { return _items.Length; } }
        public Transform Item(int i) { return _items[i]; }

        private ReskinScene(GameObject root, Transform[] items, Material[] mats, Vector3[] basePos, Mesh mesh)
        {
            _root = root;
            _items = items;
            _materials = mats;
            _basePos = basePos;
            _mesh = mesh;
            _popStart = new float[items.Length];
            for (int i = 0; i < _popStart.Length; i++) _popStart[i] = -1f;
        }

        /// <summary>Builds one gem per position. <paramref name="shader"/> must be an unlit shader with a _Color property (DiyVr/StereoUnlit).</summary>
        public static ReskinScene Build(IList<Vector3> positions, Shader shader, Color colour)
        {
            var root = new GameObject("Reskin Collectibles");
            var mesh = BuildGemMesh();
            int n = positions.Count;
            var items = new Transform[n];
            var mats = new Material[n];
            var basePos = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                var go = new GameObject("Gem " + i);
                go.transform.SetParent(root.transform, false);
                go.transform.position = positions[i];
                go.transform.localScale = Vector3.one * GemSize;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                var mat = shader != null ? new Material(shader) : new Material(Shader.Find("Sprites/Default"));
                if (mat.HasProperty("_Color")) mat.color = colour;
                mr.sharedMaterial = mat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
                items[i] = go.transform;
                mats[i] = mat;
                basePos[i] = positions[i];
            }
            return new ReskinScene(root, items, mats, basePos, mesh);
        }

        public void SetColour(Color c)
        {
            for (int i = 0; i < _materials.Length; i++) if (_materials[i] != null && _materials[i].HasProperty("_Color")) _materials[i].color = c;
        }

        /// <summary>Starts the pop of item i at time <paramref name="now"/>.</summary>
        public void Pop(int i, float now)
        {
            if (i >= 0 && i < _popStart.Length && _popStart[i] < 0f) _popStart[i] = now;
        }

        public void SetVisible(bool visible)
        {
            if (_root != null && _root.activeSelf != visible) _root.SetActive(visible);
        }

        /// <summary>Spin, bob and pop. Call every frame.</summary>
        public void Animate(float now)
        {
            for (int i = 0; i < _items.Length; i++)
            {
                Transform t = _items[i];
                if (t == null || !t.gameObject.activeSelf) continue;
                float scale = GemSize;
                if (_popStart[i] >= 0f)
                {
                    float u = (now - _popStart[i]) / PopSeconds;
                    if (u >= 1f) { t.gameObject.SetActive(false); continue; }
                    scale *= PopScale(u);
                }
                t.localScale = new Vector3(scale, scale, scale);
                t.position = _basePos[i] + new Vector3(0f, 0.04f * Mathf.Sin(now * 2f + i), 0f);
                t.rotation = Quaternion.Euler(0f, now * 70f + i * 40f, 0f);
            }
        }

        /// <summary>Size factor of the pop: grows to 1.8 at 30 percent, then shrinks to 0 at u = 1.</summary>
        public static float PopScale(float u)
        {
            if (u <= 0f) return 1f;
            if (u >= 1f) return 0f;
            if (u < 0.3f) return 1f + 0.8f * (u / 0.3f);
            return 1.8f * (1f - (u - 0.3f) / 0.7f);
        }

        public void Dispose()
        {
            for (int i = 0; i < _materials.Length; i++) ReskinUtil.Kill(_materials[i]);
            ReskinUtil.Kill(_mesh);
            ReskinUtil.Kill(_root);
        }

        private static Mesh BuildGemMesh()
        {
            var m = new Mesh { name = "ReskinGem" };
            m.vertices = new[]
            {
                new Vector3(1, 0, 0), new Vector3(-1, 0, 0), new Vector3(0, 1.4f, 0),
                new Vector3(0, -1.4f, 0), new Vector3(0, 0, 1), new Vector3(0, 0, -1)
            };
            m.triangles = new[]
            {
                2, 4, 0, 2, 1, 4, 2, 5, 1, 2, 0, 5,
                3, 0, 4, 3, 4, 1, 3, 1, 5, 3, 5, 0
            };
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }

    internal static class ReskinUtil
    {
        public static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
