using UnityEngine;

namespace DiyVr.Interaction
{
    /// <summary>The one rule for what a gaze (head or eyes) points at. No allocations.</summary>
    public static class GazeRay
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[64];

        /// <summary>
        /// The nearest <see cref="GazeUi"/> hit if the ray goes through any, otherwise the nearest hit of all. A thing
        /// that is being kept out of sight (Renderer.forceRenderingOff) is not there for the gaze either.
        /// </summary>
        public static bool Cast(Vector3 origin, Vector3 direction, float maxDistance, int mask, out RaycastHit hit)
        {
            hit = default(RaycastHit);
            int n = Physics.RaycastNonAlloc(origin, direction, Hits, maxDistance, mask, QueryTriggerInteraction.Ignore);
            bool found = false, foundUi = false;
            for (int i = 0; i < n; i++)
            {
                Collider c = Hits[i].collider;
                Renderer r;
                if (c.TryGetComponent(out r) && r.forceRenderingOff) continue;
                bool ui = c.GetComponentInParent<GazeUi>() != null;
                if (found && (foundUi && !ui || foundUi == ui && Hits[i].distance >= hit.distance)) continue;
                hit = Hits[i];
                found = true;
                foundUi = ui;
            }
            return found;
        }
    }
}
