using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>One mesh of the scan, with where it sits relative to the scan root.</summary>
    public struct ScanMeshPart
    {
        public Mesh Mesh;
        /// <summary>Mesh space to scan-root space.</summary>
        public Matrix4x4 ToRoot;
    }

    /// <summary>
    /// Reads the scan's triangles and gives them colliders. The colliders live under their own object (not under
    /// the scan, so hiding the scan does not switch them off) on their own physics layer, so later code can
    /// raycast floor, walls and furniture with <see cref="RoomBoundary.Raycast"/>.
    /// The expensive "baking" of the collision data runs on a worker thread (a job), so there is no hitch.
    /// </summary>
    public static class ScanColliders
    {
        /// <summary>Physics layer of the scan colliders. Layers 29-31 are the stereo rig's; no eye camera draws this one (colliders have no renderer).</summary>
        public const int Layer = 28;
        public const int LayerMask = 1 << Layer;
        public const string RootName = "Room Boundary";
        public const string ColliderPrefix = "ScanCollider";

        /// <summary>Every readable triangle mesh under the scan root. Meshes that cannot be read are counted in <paramref name="unreadable"/>.</summary>
        public static List<ScanMeshPart> FindParts(GameObject scanRoot, out int unreadable)
        {
            var parts = new List<ScanMeshPart>();
            unreadable = 0;
            Matrix4x4 worldToRoot = scanRoot.transform.worldToLocalMatrix;
            foreach (MeshFilter filter in scanRoot.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || mesh.vertexCount == 0) continue;
                if (!mesh.isReadable)
                {
                    unreadable++;
                    continue;
                }
                parts.Add(new ScanMeshPart { Mesh = mesh, ToRoot = worldToRoot * filter.transform.localToWorldMatrix });
            }
            return parts;
        }

        /// <summary>All triangles of all parts in scan-root space, in one vertex array and one index array.</summary>
        public static void Flatten(List<ScanMeshPart> parts, out Vector3[] vertices, out int[] indices)
        {
            int vCount = 0;
            long iCount = 0;
            for (int p = 0; p < parts.Count; p++)
            {
                vCount += parts[p].Mesh.vertexCount;
                for (int s = 0; s < parts[p].Mesh.subMeshCount; s++)
                    if (parts[p].Mesh.GetTopology(s) == MeshTopology.Triangles) iCount += parts[p].Mesh.GetIndexCount(s);
            }
            vertices = new Vector3[vCount];
            indices = new int[iCount];
            var vTmp = new List<Vector3>();
            var iTmp = new List<int>();
            int vOffset = 0, iOffset = 0;
            for (int p = 0; p < parts.Count; p++)
            {
                Mesh mesh = parts[p].Mesh;
                Matrix4x4 m = parts[p].ToRoot;
                mesh.GetVertices(vTmp);
                for (int i = 0; i < vTmp.Count; i++) vertices[vOffset + i] = m.MultiplyPoint3x4(vTmp[i]);
                // A mirrored mesh flips triangle winding; the planner does not care which way triangles face.
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    if (mesh.GetTopology(s) != MeshTopology.Triangles) continue;
                    mesh.GetIndices(iTmp, s);
                    for (int i = 0; i < iTmp.Count; i++) indices[iOffset + i] = iTmp[i] + vOffset;
                    iOffset += iTmp.Count;
                }
                vOffset += vTmp.Count;
            }
        }

        private struct BakeJob : IJob
        {
            public NativeArray<int> Ids;

            public void Execute()
            {
                for (int i = 0; i < Ids.Length; i++) Physics.BakeMesh(Ids[i], false);
            }
        }

        /// <summary>A running bake on a worker thread. Poll <see cref="IsDone"/>; call <see cref="Finish"/> once.</summary>
        public sealed class Bake
        {
            private JobHandle _handle;
            private NativeArray<int> _ids;
            private bool _finished;

            internal Bake(List<ScanMeshPart> parts)
            {
                var seen = new HashSet<int>();
                var ids = new List<int>();
                for (int i = 0; i < parts.Count; i++)
                    if (seen.Add(parts[i].Mesh.GetInstanceID())) ids.Add(parts[i].Mesh.GetInstanceID());
                _ids = new NativeArray<int>(ids.ToArray(), Allocator.Persistent);
                _handle = new BakeJob { Ids = _ids }.Schedule();
            }

            public bool IsDone { get { return _finished || _handle.IsCompleted; } }

            /// <summary>Waits for the job (instant once <see cref="IsDone"/>) and frees its memory. Safe to call twice.</summary>
            public void Finish()
            {
                if (_finished) return;
                _finished = true;
                _handle.Complete();
                if (_ids.IsCreated) _ids.Dispose();
            }
        }

        public static Bake StartBake(List<ScanMeshPart> parts)
        {
            return new Bake(parts);
        }

        /// <summary>Makes the object that holds the colliders and the wall. The caller moves it to follow the scan.</summary>
        public static GameObject CreateRoot()
        {
            var go = new GameObject(RootName) { layer = Layer };
            return go;
        }

        /// <summary>Adds one collider object for a part under <paramref name="root"/> (which is placed like the scan root). Returns it.</summary>
        public static MeshCollider AddCollider(GameObject root, ScanMeshPart part)
        {
            var go = new GameObject(ColliderPrefix) { layer = Layer };
            go.transform.SetParent(root.transform, false);
            Matrix4x4 m = part.ToRoot;
            go.transform.localPosition = m.GetColumn(3);
            go.transform.localRotation = m.rotation;
            go.transform.localScale = m.lossyScale;
            var collider = go.AddComponent<MeshCollider>();
            collider.sharedMesh = part.Mesh; // uses the baked data, so this is quick
            return collider;
        }
    }
}
