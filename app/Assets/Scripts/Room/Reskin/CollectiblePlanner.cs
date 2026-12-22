using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Gives a random free floor point (at floor height), or false if there is none. <c>RoomBoundary.RandomFreePoint</c> fits.</summary>
    public delegate bool FloorPointSource(out Vector3 floorPoint);

    /// <summary>
    /// Picks where the collectibles float. Pure and seeded: the same source and seed give the same answer.
    /// Candidates are taken from the source; they are kept if they are at least <c>spacing</c> from every kept one
    /// (horizontally). If the room is too small for the count at the first spacing, the spacing is relaxed in steps
    /// (0.8, 0.6, 0.45 m) before settling for fewer collectibles. Height is 1.0 to 1.4 m above the floor point.
    /// </summary>
    public static class CollectiblePlanner
    {
        public const int DefaultCount = 8;
        public const float DefaultSpacing = 0.8f;
        public const float MinHeight = 1.0f;
        public const float MaxHeight = 1.4f;
        public const int Candidates = 300;
        private static readonly float[] Relax = { 1f, 0.75f, 0.56f };

        public static List<Vector3> Plan(FloorPointSource source, int seed, int count = DefaultCount, float spacing = DefaultSpacing)
        {
            var result = new List<Vector3>();
            if (source == null || count <= 0) return result;
            var pool = new List<Vector3>(Candidates);
            for (int i = 0; i < Candidates; i++)
            {
                Vector3 p;
                if (!source(out p)) break;
                pool.Add(p);
            }
            var rng = new System.Random(seed);
            var chosenFloor = new List<Vector3>(count);
            for (int pass = 0; pass < Relax.Length && chosenFloor.Count < count; pass++)
            {
                float s = spacing * Relax[pass];
                float s2 = s * s;
                for (int i = 0; i < pool.Count && chosenFloor.Count < count; i++)
                {
                    Vector3 p = pool[i];
                    bool ok = true;
                    for (int k = 0; k < chosenFloor.Count; k++)
                    {
                        float dx = chosenFloor[k].x - p.x, dz = chosenFloor[k].z - p.z;
                        if (dx * dx + dz * dz < s2) { ok = false; break; }
                    }
                    if (ok) chosenFloor.Add(p);
                }
            }
            for (int i = 0; i < chosenFloor.Count; i++)
            {
                Vector3 p = chosenFloor[i];
                p.y += MinHeight + (float)rng.NextDouble() * (MaxHeight - MinHeight);
                result.Add(p);
            }
            return result;
        }
    }
}
