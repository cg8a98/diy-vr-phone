using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>Pinhole camera of the camera image, in image pixels (x right, y DOWN from the top-left, like PassthroughLayout).</summary>
    public struct DepthCameraModel
    {
        public float Fx, Fy, Cx, Cy, Width, Height;

        public DepthCameraModel(float fx, float fy, float cx, float cy, float width, float height)
        {
            Fx = fx; Fy = fy; Cx = cx; Cy = cy; Width = width; Height = height;
        }

        public bool IsValid { get { return Fx > 0f && Fy > 0f && Width > 0f && Height > 0f; } }

        /// <summary>Ray through pixel (u, v) in camera local space (x right, y UP, z forward) with z = 1.</summary>
        public Vector3 Ray(float u, float v)
        {
            return new Vector3((u - Cx) / Fx, (Cy - v) / Fy, 1f);
        }
    }

    /// <summary>
    /// The camera intrinsics belong to the camera image (for example 4:3), the depth image is often 16:9. The depth
    /// image covers a centred crop of the camera image; this returns a model for exactly that crop.
    /// </summary>
    public static class DepthCameraCrop
    {
        public static DepthCameraModel ForDepthImage(DepthCameraModel k, int depthWidth, int depthHeight)
        {
            if (!k.IsValid || depthWidth <= 0 || depthHeight <= 0) return k;
            float depthAspect = (float)depthWidth / depthHeight;
            float camAspect = k.Width / k.Height;
            if (Mathf.Abs(depthAspect / camAspect - 1f) < 0.01f) return k;
            DepthCameraModel r = k;
            if (depthAspect > camAspect)
            {
                // Depth is wider: full width, the top and bottom of the camera image are cut off.
                float h = k.Width * depthHeight / depthWidth;
                r.Height = h;
                r.Cy = k.Cy - (k.Height - h) * 0.5f;
            }
            else
            {
                float w = k.Height * depthWidth / depthHeight;
                r.Width = w;
                r.Cx = k.Cx - (k.Width - w) * 0.5f;
            }
            return r;
        }
    }

    /// <summary>Read access to one depth image. Depth is metres ALONG the camera's z axis; 0 or less means "no value".</summary>
    public interface IDepthSource
    {
        int Width { get; }
        int Height { get; }
        float GetMetres(int x, int y);
        /// <summary>True if <see cref="GetConfidence"/> means something.</summary>
        bool HasConfidence { get; }
        /// <summary>0 (unsure) to 1 (sure).</summary>
        float GetConfidence(int x, int y);
    }

    /// <summary>What the logic needs to know about the room scan. Implemented over RoomBoundary at runtime, faked in tests.</summary>
    public interface IScanProbe
    {
        /// <summary>True once rays can hit the scan.</summary>
        bool HasScan { get; }
        bool HasFloor { get; }
        float FloorY { get; }
        /// <summary>First scan surface along the ray within <paramref name="maxDistance"/>.</summary>
        bool Raycast(Vector3 origin, Vector3 direction, float maxDistance, out float distance);
    }

    /// <summary>Tracked hand points and wrists in world space, refilled by the controller. Allocation free.</summary>
    public sealed class DepthHandSet
    {
        public const int Capacity = 32;
        public readonly Vector3[] Points = new Vector3[Capacity];
        public readonly Vector3[] Wrists = new Vector3[4];
        public int PointCount;
        public int WristCount;

        public void Clear() { PointCount = 0; WristCount = 0; }
        public void AddPoint(Vector3 p) { if (PointCount < Capacity) Points[PointCount++] = p; }
        public void AddWrist(Vector3 p) { if (WristCount < Wrists.Length) Wrists[WristCount++] = p; }
    }

    /// <summary>All the numbers that tune the hazard detection.</summary>
    public sealed class DepthHazardSettings
    {
        /// <summary>With a scan: things nearer than this (metres, straight-line from the camera) can be hazards.</summary>
        public float HazardDistance = 1.0f;
        /// <summary>Without a scan: only things nearer than this.</summary>
        public float NoScanDistance = 0.6f;
        /// <summary>An active hazard stays active until it is this much farther than the limit.</summary>
        public float ExitMargin = 0.15f;
        /// <summary>Depth nearer than this is ignored (sensor noise, the phone itself).</summary>
        public float MinRange = 0.15f;
        public float MinConfidence = 0.3f;
        public float FloorTolerance = 0.15f;
        /// <summary>Points higher than the camera by this much are "ceiling or overhead".</summary>
        public float OverheadAboveCamera = 0.6f;
        /// <summary>With a floor known, points higher than floor + this are ceiling.</summary>
        public float CeilingHeight = 2.2f;
        /// <summary>A depth point this close to a tracked hand point is the hand.</summary>
        public float HandRadius = 0.20f;
        /// <summary>Half angle (degrees) of the cone from the camera to a wrist that counts as that arm.</summary>
        public float ArmConeDegrees = 18f;
        /// <summary>Depth points in the arm cone up to this far beyond the wrist are the arm or the hand.</summary>
        public float ArmReach = 0.35f;
        public float ScanToleranceBase = 0.25f;
        public float ScanTolerancePerMetre = 0.10f;
        /// <summary>A hazard needs this many candidate cells in one 3 x 3 neighbourhood (itself included).</summary>
        public int MinNeighbourCells = 3;
        /// <summary>Samples in a row (5 per second) before a hazard shows: 3 samples is about 0.4 s.</summary>
        public int ConfirmSamples = 3;
        /// <summary>Samples in a row without a hazard before it clears.</summary>
        public int ClearSamples = 3;
        /// <summary>A hazard whose place left the view stays this many samples (15 at 5 per second = 3 s).</summary>
        public int RememberSamples = 15;
        /// <summary>How fast the shown direction and distance follow a new sample (0..1).</summary>
        public float Smoothing = 0.5f;
    }
}
