using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Builds the little pieces every widget is made of: a flat coloured quad and a crisp TextMesh. Everything is made in code
    /// (no assets). Quads share one mesh; each has its own material instance, so changing a colour makes no garbage.
    /// </summary>
    public static class UiVisuals
    {
        private static Mesh _quad;
        private static Material _material;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        /// <summary>The shared unit quad (1 x 1, facing -Z so a viewer at -Z sees it).</summary>
        public static Mesh QuadMesh
        {
            get
            {
                if (_quad != null) return _quad;
                _quad = new Mesh { name = "UiQuad" };
                _quad.vertices = new[]
                {
                    new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                    new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f),
                };
                _quad.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
                _quad.normals = new[] { -Vector3.forward, -Vector3.forward, -Vector3.forward, -Vector3.forward };
                _quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                _quad.bounds = new Bounds(Vector3.zero, new Vector3(1f, 1f, 0.01f));
                return _quad;
            }
        }

        /// <summary>The shared material every quad copies: an unlit tint (DiyVr/StereoUnlit survives shader stripping, Sprites/Default is the fallback).</summary>
        public static Material QuadMaterial
        {
            get
            {
                if (_material != null) return _material;
                Shader s = Shader.Find("DiyVr/StereoUnlit");
                if (s == null) s = Shader.Find("Sprites/Default");
                if (s == null) s = Shader.Find("Unlit/Color");
                _material = new Material(s) { name = "UiQuadMat" };
                return _material;
            }
        }

        /// <summary>A coloured quad of the given size, centred at <paramref name="localPos"/> under <paramref name="parent"/>.</summary>
        public static MeshRenderer MakeQuad(string name, Transform parent, Vector2 size, Vector3 localPos, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = QuadMesh;
            var mr = go.AddComponent<MeshRenderer>();
            var own = new Material(QuadMaterial) { name = "UiQuadMat" };
            go.AddComponent<UiQuadMaterial>().Instance = own;
            mr.sharedMaterial = own;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            SetColor(mr, color);
            return mr;
        }

        /// <summary>Tints a quad made by <see cref="MakeQuad"/>.</summary>
        public static void SetColor(Renderer r, Color color)
        {
            if (r == null) return;
            Material m = r.sharedMaterial;
            if (m == null) return;
            m.color = color;
            if (m.HasProperty(BaseColorId)) m.SetColor(BaseColorId, color);
        }

        /// <summary>
        /// A TextMesh whose letters are <paramref name="emMetres"/> tall (at the panel), anchored by <paramref name="anchor"/> at
        /// <paramref name="localPos"/>. TextMesh adds its own MeshRenderer, which is fetched, never added.
        /// </summary>
        public static TextMesh MakeText(string name, Transform parent, Vector3 localPos, float emMetres, TextAnchor anchor, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var tm = go.AddComponent<TextMesh>();
            var mr = go.GetComponent<MeshRenderer>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font;
            tm.fontSize = UiTheme.FontSize;
            tm.characterSize = UiTheme.CharacterSize(emMetres);
            tm.anchor = anchor;
            tm.alignment = AlignmentFor(anchor);
            tm.color = color;
            tm.text = string.Empty;
            if (mr != null)
            {
                mr.sharedMaterial = font.material;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }
            return tm;
        }

        /// <summary>
        /// Sets text only when it differs from <paramref name="shown"/> (the caller's copy of what the TextMesh holds; reading
        /// TextMesh.text allocates, and assigning it rebuilds the mesh). Returns true when it changed.
        /// </summary>
        public static bool SetText(TextMesh tm, ref string shown, string text)
        {
            if (tm == null) return false;
            if (text == null) text = string.Empty;
            if (shown == text) return false;
            shown = text;
            tm.text = text;
            return true;
        }

        public static TextAlignment AlignmentFor(TextAnchor anchor)
        {
            switch (anchor)
            {
                case TextAnchor.UpperLeft: case TextAnchor.MiddleLeft: case TextAnchor.LowerLeft: return TextAlignment.Left;
                case TextAnchor.UpperRight: case TextAnchor.MiddleRight: case TextAnchor.LowerRight: return TextAlignment.Right;
                default: return TextAlignment.Center;
            }
        }
    }
}
