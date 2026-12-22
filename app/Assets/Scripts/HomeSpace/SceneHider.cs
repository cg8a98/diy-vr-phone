using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>Switches off the renderers and colliders of some objects and later switches back on exactly those.</summary>
    public sealed class SceneHider
    {
        private readonly List<Renderer> _renderers = new List<Renderer>();
        private readonly List<Collider> _colliders = new List<Collider>();

        private readonly List<Renderer> _found = new List<Renderer>();

        /// <summary>
        /// Safe to call again and again: only what is on now is switched off and remembered. Inactive children are
        /// included, so something the owner hides and shows again meanwhile stays out of sight until the restore, and
        /// the restore never changes whether an object is active (the owner's own show/hide).
        /// </summary>
        public void Hide(GameObject root, bool collidersToo = false)
        {
            if (root == null) return;
            root.GetComponentsInChildren(true, _found);
            for (int i = 0; i < _found.Count; i++)
                if (_found[i].enabled) { _found[i].enabled = false; _renderers.Add(_found[i]); }
            if (!collidersToo) return;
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
