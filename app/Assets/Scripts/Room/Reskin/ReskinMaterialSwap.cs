using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Puts one themed material on every mesh of the scan and remembers exactly what each renderer had, so
    /// <see cref="Restore"/> puts the very same material objects back. Nothing else about the scan is touched
    /// (not its position, visibility, meshes or the materials themselves). Renderers that were destroyed in the
    /// meantime (scan reloaded) are skipped.
    /// </summary>
    public sealed class ReskinMaterialSwap
    {
        private struct Saved
        {
            public Renderer Renderer;
            public Material[] Original;
        }

        private readonly List<Saved> _saved = new List<Saved>();

        public bool Active { get { return _saved.Count > 0; } }
        public int Count { get { return _saved.Count; } }

        /// <summary>Swaps every mesh renderer under <paramref name="root"/> (also inactive ones). Returns how many.</summary>
        public int Apply(GameObject root, Material themed)
        {
            Restore();
            if (root == null || themed == null) return 0;
            foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            {
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                Material[] original = r.sharedMaterials;
                _saved.Add(new Saved { Renderer = r, Original = original });
                int n = Mathf.Max(1, original.Length);
                var swapped = new Material[n];
                for (int i = 0; i < n; i++) swapped[i] = themed;
                r.sharedMaterials = swapped;
            }
            return _saved.Count;
        }

        public void Restore()
        {
            for (int i = 0; i < _saved.Count; i++)
            {
                Renderer r = _saved[i].Renderer;
                if (r == null) continue; // destroyed
                r.sharedMaterials = _saved[i].Original;
            }
            _saved.Clear();
        }
    }
}
