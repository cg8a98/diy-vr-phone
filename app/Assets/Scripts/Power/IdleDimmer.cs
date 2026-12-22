using UnityEngine;

namespace DiyVr.Power
{
    /// <summary>A see-through black sheet just in front of the eyes while nobody is wearing the headset.</summary>
    public sealed class IdleDimmer
    {
        public const float Darkness = 0.85f;
        private GameObject _quad;
        private Material _material;

        public bool Shown { get { return _quad != null && _quad.activeSelf; } }

        public void Set(bool dim, Transform head)
        {
            if (dim && _quad == null && head != null) Build(head);
            if (_quad != null && _quad.activeSelf != dim) _quad.SetActive(dim);
        }

        private void Build(Transform head)
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            _quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _quad.name = "Idle dim";
            Destroy(_quad.GetComponent<Collider>());
            _quad.transform.SetParent(head, false);
            _quad.transform.localPosition = new Vector3(0f, 0f, 0.3f);
            _quad.transform.localScale = new Vector3(3f, 3f, 1f);
            _material = new Material(shader) { color = new Color(0f, 0f, 0f, Darkness), renderQueue = 5000 };
            var renderer = _quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 32767;
            _quad.SetActive(false);
        }

        public void Dispose()
        {
            if (_quad != null) Destroy(_quad);
            if (_material != null) Destroy(_material);
        }

        private static void Destroy(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }
    }
}
