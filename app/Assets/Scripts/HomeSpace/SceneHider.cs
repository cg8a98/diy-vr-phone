using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>Switches off the renderers and colliders of some objects and later switches back on exactly those.</summary>
    public sealed class SceneHider
    {
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Collider> _colliders = new List<Collider>();

        public void Hide(GameObject root)
        {
            if (root == null) return;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
                if (r.enabled) { r.enabled = false; _renderers.Add(r); }
            foreach (Collider c in root.GetComponentsInChildren<Collider>())
                if (c.enabled) { c.enabled = false; _colliders.Add(c); }
        }

        public void Restore()
        {
            foreach (Renderer r in _renderers) if (r != null) r.enabled = true;
            foreach (Collider c in _colliders) if (c != null) c.enabled = true;
            _renderers.Clear();
            _colliders.Clear();
        }
    }
}
