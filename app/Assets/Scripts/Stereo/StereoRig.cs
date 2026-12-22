using UnityEngine;

namespace DiyVr.Stereo
{
    /// <summary>
    /// Two-eye camera rig for a phone in a VR viewer.
    /// Each eye camera renders into its own RenderTexture with an asymmetric frustum; a third (orthographic)
    /// camera draws two distortion meshes that show those textures on the left and right halves of the
    /// landscape screen. Mesh-based correction is what the Cardboard SDK does, and needs no URP renderer feature.
    /// Place this component on the "head" object; the head pose (1.5) will later drive its transform.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StereoRig : MonoBehaviour
    {
        public const int CompositeLayer = 31;

        [Tooltip("Lens profile. Leave empty to use the built-in defaults (Cardboard v1 lens, S23 Ultra screen).")]
        public LensProfile profile;
        [Tooltip("Shader DiyVr/StereoUnlit. Assigned in the scene so it is included in the build.")]
        public Shader unlitShader;
        [Range(8, 64)] public int meshGrid = 32;

        private Camera _left, _right, _composite;
        private RenderTexture _leftRt, _rightRt;
        private Material _leftMat, _rightMat;
        private Mesh _leftMesh, _rightMesh;
        private int _builtW, _builtH;
        private LensProfile _runtimeDefault;
        private float _resolutionScale = 1f, _builtSharp = 1f;
        private bool _saving;

        public const float MinResolutionScale = 0.5f;
        /// <summary>
        /// Extra pixels for the corrected lens direction, whose wider view would otherwise leave the middle too soft
        /// (0.68 texture pixels per screen pixel). Dropped as soon as the phone has to save power.
        /// </summary>
        public const float CorrectedLensScale = 1.3f;

        public Camera LeftEye { get { return _left; } }
        public Camera RightEye { get { return _right; } }

        private LensProfile Active
        {
            get
            {
                if (profile != null) return profile;
                if (_runtimeDefault == null) _runtimeDefault = LensProfile.CreateDefault();
                return _runtimeDefault;
            }
        }

        /// <summary>The profile currently in use (the assigned one, or the built-in default).</summary>
        public LensProfile ActiveProfile { get { return Active; } }

        /// <summary>
        /// Extra eye-picture scale on top of the lens profile's render scale (thermal governor hook), 0.5 to 1.
        /// Setting it swaps only the two eye textures: the cameras, the distortion meshes and the lens profile stay.
        /// </summary>
        public float ResolutionScale
        {
            get { return _resolutionScale; }
            set { SetResolutionScale(value); }
        }

        /// <summary>Eye texture size (pixels) that is built right now; 0 x 0 before the first build.</summary>
        public Vector2Int EyeTextureSize
        {
            get { return _leftRt != null ? new Vector2Int(_leftRt.width, _leftRt.height) : Vector2Int.zero; }
        }

        /// <summary>The extra scale the current textures were built with: 1.3, or 1 (old lens direction, heat, eco).</summary>
        public float SharpScale { get { return _builtSharp; } }

        private float WantedSharp(LensProfile lens)
        {
            return _saving || lens.lensDirection == LensProfile.OldDirection ? 1f : CorrectedLensScale;
        }

        /// <summary>Eye picture size without <see cref="SharpScale"/>: what a PC should stream.</summary>
        public Vector2Int UnsharpenedEyeSize
        {
            get
            {
                var s = EyeTextureSize;
                return new Vector2Int(Mathf.RoundToInt(s.x / _builtSharp), Mathf.RoundToInt(s.y / _builtSharp));
            }
        }

        /// <summary>The two eye render textures, or null before the first build.</summary>
        public RenderTexture LeftTexture { get { return _leftRt; } }
        public RenderTexture RightTexture { get { return _rightRt; } }

        public void SetResolutionScale(float scale)
        {
            SetScales(scale, _saving);
        }

        /// <summary>
        /// The heat scale, and whether to save power (heat or eco: no extra lens pixels). At most one new pair of
        /// textures; true when new ones were made.
        /// </summary>
        public bool SetScales(float resolution, bool savePower)
        {
            if (float.IsNaN(resolution)) return false;
            resolution = Mathf.Clamp(resolution, MinResolutionScale, 1f);
            float before = WantedSharp(Active);
            _saving = savePower;
            if (Mathf.Approximately(resolution, _resolutionScale) && Mathf.Approximately(before, WantedSharp(Active))) return false;
            _resolutionScale = resolution;
            if (_leftRt == null || _rightRt == null) return false;
            RecreateEyeTextures();
            return true;
        }

        /// <summary>Gives both eyes new textures of the current size (heat steps, foveation switched off).</summary>
        public void RecreateEyeTextures()
        {
            if (_leftRt == null || _rightRt == null || _left == null || _right == null) return;

            // Swap the textures in place: new ones first, then the old ones are released.
            ComputeEyeSize(Active, out int w, out int h);
            var oldL = _leftRt;
            var oldR = _rightRt;
            _leftRt = NewRt(w, h, "LeftEyeRT");
            _rightRt = NewRt(w, h, "RightEyeRT");
            _left.targetTexture = _leftRt;
            _right.targetTexture = _rightRt;
            if (_leftMat != null) _leftMat.mainTexture = _leftRt;
            if (_rightMat != null) _rightMat.mainTexture = _rightRt;
            DestroyObj(oldL);
            DestroyObj(oldR);
        }

        private void ComputeEyeSize(LensProfile lens, out int eyeW, out int eyeH)
        {
            float longSide = Mathf.Max(_builtW, _builtH), shortSide = Mathf.Max(1, Mathf.Min(_builtW, _builtH));
            _builtSharp = WantedSharp(lens);
            float s = lens.renderScale * _resolutionScale * _builtSharp;
            eyeW = Mathf.Max(16, Mathf.RoundToInt(longSide * 0.5f * s));
            eyeH = Mathf.Max(16, Mathf.RoundToInt(shortSide * s));
        }

        /// <summary>Switches to another profile object and rebuilds the distortion immediately (used by the lens tool).</summary>
        public void ApplyProfile(LensProfile newProfile)
        {
            profile = newProfile;
            if (isActiveAndEnabled) Rebuild();
        }

        /// <summary>Changes eye spacing (metres) and rebuilds the rig.</summary>
        public void SetIpd(float metres)
        {
            Active.ipd = metres;
            Rebuild();
        }

        /// <summary>Changes the distance between the lens centres on the screen (metres) and rebuilds the rig.</summary>
        public void SetLensSpacing(float metres)
        {
            Active.lensSpacing = metres;
            Rebuild();
        }

        private void OnEnable()
        {
            Screen.orientation = ScreenOrientation.LandscapeLeft;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Rebuild();
        }

        private void OnDisable()
        {
            Release();
        }

        private void Update()
        {
            if (Screen.width != _builtW || Screen.height != _builtH) Rebuild();
        }

        [ContextMenu("Rebuild")]
        public void Rebuild()
        {
            Release();
            var lens = Active;
            var p = lens.ToParams();
            _builtW = Screen.width;
            _builtH = Screen.height;
            float longSide = Mathf.Max(_builtW, _builtH), shortSide = Mathf.Max(1, Mathf.Min(_builtW, _builtH));
            float aspect = longSide / shortSide;
            ComputeEyeSize(lens, out int eyeW, out int eyeH);

            var shader = unlitShader != null ? unlitShader : Shader.Find("DiyVr/StereoUnlit");
            var gl = StereoGeometry.ComputeEye(p, EyeSide.Left);
            var gr = StereoGeometry.ComputeEye(p, EyeSide.Right);

            _leftRt = NewRt(eyeW, eyeH, "LeftEyeRT");
            _rightRt = NewRt(eyeW, eyeH, "RightEyeRT");
            _left = NewEye("LeftEye", -p.Ipd / 2.0, gl, lens, _leftRt, -2);
            _right = NewEye("RightEye", p.Ipd / 2.0, gr, lens, _rightRt, -1);

            var compGo = new GameObject("Compositor");
            compGo.transform.SetParent(transform, false);
            compGo.transform.localPosition = new Vector3(0f, 0f, -5f);
            _composite = compGo.AddComponent<Camera>();
            _composite.orthographic = true;
            _composite.orthographicSize = 1f;
            _composite.aspect = aspect;
            _composite.nearClipPlane = 0.1f;
            _composite.farClipPlane = 20f;
            _composite.clearFlags = CameraClearFlags.SolidColor;
            _composite.backgroundColor = Color.black;
            _composite.cullingMask = 1 << CompositeLayer;
            _composite.depth = 0;
            _composite.allowMSAA = false;

            _leftMesh = StereoGeometry.BuildDistortionMesh(gl, aspect, meshGrid);
            _rightMesh = StereoGeometry.BuildDistortionMesh(gr, aspect, meshGrid);
            _leftMat = NewMat(shader, _leftRt);
            _rightMat = NewMat(shader, _rightRt);
            NewMeshObject("LeftDistortion", compGo.transform, _leftMesh, _leftMat);
            NewMeshObject("RightDistortion", compGo.transform, _rightMesh, _rightMat);
        }

        private static RenderTexture NewRt(int w, int h, string name)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.Default) { name = name };
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.filterMode = FilterMode.Bilinear;
            rt.Create();
            return rt;
        }

        private static Material NewMat(Shader shader, RenderTexture rt)
        {
            var m = new Material(shader);
            m.mainTexture = rt;
            m.SetFloat("_BlackOutside", 1f);
            return m;
        }

        private Camera NewEye(string name, double x, EyeGeometry g, LensProfile lens, RenderTexture rt, float depth)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3((float)x, 0f, 0f);
            var cam = go.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = ~(1 << CompositeLayer);
            cam.nearClipPlane = lens.nearClip;
            cam.farClipPlane = lens.farClip;
            cam.depth = depth;
            cam.targetTexture = rt;
            cam.allowMSAA = false;
            cam.projectionMatrix = StereoGeometry.Projection(g, lens.nearClip, lens.farClip);
            return cam;
        }

        private static void NewMeshObject(string name, Transform parent, Mesh mesh, Material mat)
        {
            var go = new GameObject(name) { layer = CompositeLayer };
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, 5f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
        }

        private void Release()
        {
            DestroyChild(_left); DestroyChild(_right); DestroyChild(_composite);
            _left = _right = _composite = null;
            DestroyObj(_leftRt); DestroyObj(_rightRt);
            DestroyObj(_leftMat); DestroyObj(_rightMat);
            DestroyObj(_leftMesh); DestroyObj(_rightMesh);
            _leftRt = _rightRt = null; _leftMat = _rightMat = null; _leftMesh = _rightMesh = null;
        }

        private static void DestroyChild(Camera c)
        {
            if (c != null) DestroyObj(c.gameObject);
        }

        private static void DestroyObj(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
