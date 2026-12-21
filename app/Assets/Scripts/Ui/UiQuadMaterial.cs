using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>
    /// Owns the private material of one UI quad and destroys it with the quad. Every quad has its own material instance (a copy of
    /// the shared one) because Gazeable clears material property blocks on every renderer below it when the gaze leaves, which
    /// would wipe a block-based colour.
    /// </summary>
    public sealed class UiQuadMaterial : MonoBehaviour
    {
        public Material Instance;

        private void OnDestroy()
        {
            if (Instance == null) return;
            if (Application.isPlaying) Destroy(Instance); else DestroyImmediate(Instance);
            Instance = null;
        }
    }
}
