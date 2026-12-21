using System;
using DiyVr.Room;
using UnityEngine;

namespace DiyVr.Tests
{
    /// <summary>Synthetic depth grids, a fake scan and a fake camera view for the depth tests.</summary>
    internal static class DepthTestSupport
    {
        public const int Cols = 16, Rows = 9;
        // 640 x 360 image, about 65 x 39 degrees.
        public static readonly DepthCameraModel Model = new DepthCameraModel(500f, 500f, 320f, 180f, 640f, 360f);

        /// <summary>Depth grid (metres along z) from "straight-line range for the cell's camera-space direction" (0 = none).</summary>
        public static float[] Grid(DepthHazardLogic logic, Func<Vector3, int, int, float> rangeOf)
        {
            var g = new float[Cols * Rows];
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    Vector3 u = logic.CellLocalDirection(c, r, Model);
                    float range = rangeOf(u, c, r);
                    g[r * Cols + c] = range > 0f ? range * u.z : 0f; // z depth = range * cos
                }
            return g;
        }

        public static float[] Flat(DepthHazardLogic logic, float zDepth)
        {
            var g = new float[Cols * Rows];
            for (int i = 0; i < g.Length; i++) g[i] = zDepth;
            return g;
        }

        public static void Run(DepthHazardLogic logic, float[] grid, int samples, Vector3 pos, Quaternion rot, IScanProbe scan = null, DepthHandSet hands = null)
        {
            for (int i = 0; i < samples; i++) logic.Process(grid, null, Model, pos, rot, scan, hands);
        }
    }

    /// <summary>A scan made of one wall (a plane z = WallZ, in world space) and an optional floor.</summary>
    internal sealed class FakeScan : IScanProbe
    {
        public bool Scan = true;
        public bool Floor;
        public float FloorHeight;
        public float WallZ = float.NaN;
        public bool HasScan { get { return Scan; } }
        public bool HasFloor { get { return Floor; } }
        public float FloorY { get { return FloorHeight; } }

        public bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out float distance)
        {
            distance = 0f;
            if (float.IsNaN(WallZ) || direction.z <= 1e-4f) return false;
            float t = (WallZ - origin.z) / direction.z;
            if (t < 0f || t > maxDistance) return false;
            distance = t;
            return true;
        }
    }

    internal sealed class FlatDepthSource : IDepthSource
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public float Value = 1f;
        public Func<int, int, float> Override;
        public bool HasConfidence { get; set; }
        public Func<int, int, float> ConfidenceOf;
        public FlatDepthSource(int w, int h) { Width = w; Height = h; }
        public float GetMetres(int x, int y) { return Override != null ? Override(x, y) : Value; }
        public float GetConfidence(int x, int y) { return ConfidenceOf != null ? ConfidenceOf(x, y) : 1f; }
    }

    internal sealed class FakePeekTarget : IPeekTarget
    {
        public bool Manual;
        public bool ManualOn { get { return Manual; } }
        public void SetManual(bool on) { Manual = on; }
    }
}
