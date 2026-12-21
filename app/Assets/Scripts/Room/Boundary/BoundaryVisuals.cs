using UnityEngine;
using UnityEngine.Rendering;

namespace DiyVr.Room
{
    /// <summary>
    /// The see-through grid wall along the play area outline. Drawn with Unity's built-in "Sprites/Default"
    /// shader (unlit, alpha blended, always in the Android build, and the camera image does not write depth, so it
    /// shows over both the virtual view and the camera view). The wall is white * a generated grid texture; each
    /// vertex's alpha comes from <see cref="BoundaryFade"/>, so only the part near the head or a hand shows.
    /// </summary>
    public sealed class BoundaryVisuals
    {
        public const string ShaderName = "Sprites/Default";
        public const string ObjectName = "Boundary Wall";
        private const int TexturePx = 64;
        private const int LinePx = 3;

        private readonly BoundaryWallMesh _wall;
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly Texture2D _texture;
        private readonly GameObject _object;
        private readonly MeshRenderer _renderer;
        private readonly Color32[] _colors;

        public GameObject WallObject { get { return _object; } }
        public int VertexCount { get { return _wall.Vertices.Length; } }
        /// <summary>True while any part of the wall is drawn.</summary>
        public bool AnyVisible { get; private set; }

        /// <summary>Builds the wall under <paramref name="parent"/> (the parent is in the area's own frame). Null if the shader is missing.</summary>
        public static BoundaryVisuals Create(PlayArea area, Transform parent)
        {
            Shader shader = Shader.Find(ShaderName);
            if (shader == null) return null;
            BoundaryWallMesh wall = BoundaryWallMesh.Build(area);
            if (wall.Vertices.Length == 0) return null;
            return new BoundaryVisuals(wall, shader, parent);
        }

        private BoundaryVisuals(BoundaryWallMesh wall, Shader shader, Transform parent)
        {
            _wall = wall;
            _colors = new Color32[wall.Vertices.Length];
            _texture = MakeGridTexture();
            _material = new Material(shader) { name = "BoundaryWall", mainTexture = _texture };
            _material.renderQueue = (int)RenderQueue.Transparent + 10;

            _mesh = new Mesh { name = "BoundaryWall" };
            if (wall.Vertices.Length > 65000) _mesh.indexFormat = IndexFormat.UInt32;
            _mesh.vertices = wall.Vertices;
            _mesh.uv = wall.Uvs;
            _mesh.triangles = wall.Triangles;
            _mesh.colors32 = _colors;
            _mesh.RecalculateBounds();
            _mesh.MarkDynamic();

            _object = new GameObject(ObjectName) { layer = 0 }; // default layer: both eye cameras draw it
            _object.transform.SetParent(parent, false);
            _object.AddComponent<MeshFilter>().sharedMesh = _mesh;
            _renderer = _object.AddComponent<MeshRenderer>();
            _renderer.sharedMaterial = _material;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            _renderer.enabled = false;
        }

        /// <summary>
        /// Fades the wall for the given probes (head, hands) in the area's frame (x/z of each). Does nothing while
        /// <paramref name="on"/> is false. Allocation free.
        /// </summary>
        public void Update(bool on, Vector2[] probes, int probeCount)
        {
            if (!on)
            {
                SetVisible(false);
                return;
            }
            bool any = _wall.FillColors(_colors, probes, probeCount);
            if (any) _mesh.colors32 = _colors;
            SetVisible(any);
        }

        private void SetVisible(bool visible)
        {
            AnyVisible = visible;
            if (_renderer != null && _renderer.enabled != visible) _renderer.enabled = visible;
        }

        public void Destroy()
        {
            Kill(_object);
            Kill(_mesh);
            Kill(_material);
            Kill(_texture);
        }

        private static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        /// <summary>A tile with a bright line along two edges and a faint fill, repeating.</summary>
        public static Texture2D MakeGridTexture()
        {
            var tex = new Texture2D(TexturePx, TexturePx, TextureFormat.RGBA32, true)
            {
                name = "BoundaryGrid",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[TexturePx * TexturePx];
            for (int y = 0; y < TexturePx; y++)
            {
                for (int x = 0; x < TexturePx; x++)
                {
                    bool line = x < LinePx || y < LinePx;
                    pixels[y * TexturePx + x] = line ? new Color32(90, 230, 255, 255) : new Color32(90, 230, 255, 40);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(true);
            return tex;
        }
    }
}
