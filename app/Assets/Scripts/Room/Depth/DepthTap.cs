using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// A read-only copy of the newest coarse depth grid, for tools that want to look at the room (the scan accuracy check).
    /// DepthController publishes it after every depth sample; nothing here asks ARCore for anything.
    /// </summary>
    public static class DepthTap
    {
        public const int Cols = DepthController.GridCols;
        public const int Rows = DepthController.GridRows;

        public static readonly float[] Grid = new float[Cols * Rows];
        public static readonly float[] Confidence = new float[Cols * Rows];
        public static bool HasConfidence { get; private set; }
        public static DepthCameraModel Model { get; private set; }
        public static Vector3 CameraPosition { get; private set; }
        public static Quaternion CameraRotation { get; private set; }
        /// <summary>Goes up by one with every new grid. 0 = none yet.</summary>
        public static int Version { get; private set; }

        public static void Publish(float[] grid, float[] confidence, DepthCameraModel model, Vector3 position, Quaternion rotation)
        {
            System.Array.Copy(grid, Grid, Grid.Length);
            HasConfidence = confidence != null;
            if (confidence != null) System.Array.Copy(confidence, Confidence, Confidence.Length);
            Model = model;
            CameraPosition = position;
            CameraRotation = rotation;
            Version++;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Version = 0; HasConfidence = false; }
    }
}
