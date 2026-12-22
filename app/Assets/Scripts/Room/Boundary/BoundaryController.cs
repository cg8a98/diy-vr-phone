using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Milestone 3.5. Follows the loaded scan: gives it colliders (baked on a worker thread), works out the
    /// walkable floor (also off the main thread, cached in the app's private storage) and shows a grid wall along
    /// its edge that fades in as the head or a hand comes within 0.6 m. Nothing here needs the alignment: the
    /// area is worked out in the scan's own frame and moves with the scan.
    /// There is no controller button; <see cref="RoomBoundary.Toggle"/> switches the wall display (the home menu will call it).
    /// If anything is missing (no scan, no floor, unreadable meshes) it turns itself off quietly and says why in
    /// <see cref="RoomBoundary.Status"/>.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BoundaryController : MonoBehaviour
    {
        private const float SearchInterval = 0.5f;

        private ScanLoadController _loader;
        private Transform _head;
        private float _nextSearch;

        private GameObject _scanRoot;
        private GameObject _follower;
        private PlayAreaView _view;
        private BoundaryVisuals _visuals;
        private ScanColliders.Bake _bake;
        private PlayAreaCache _cache;
        private int _token;
        private bool _destroyed;

        private Vector3 _lastPos;
        private Quaternion _lastRot = Quaternion.identity;
        private readonly Vector3[] _probeWorld = new Vector3[RoomBoundary.ProbeSlots + 1];
        private readonly Vector2[] _probeLocal = new Vector2[RoomBoundary.ProbeSlots + 1];

        private void Awake()
        {
            _cache = new PlayAreaCache(Application.persistentDataPath);
        }

        private void Update()
        {
            if (_loader == null || _head == null)
            {
                if (Time.unscaledTime >= _nextSearch)
                {
                    _nextSearch = Time.unscaledTime + SearchInterval;
                    if (_loader == null) _loader = FindFirstObjectByType<ScanLoadController>();
                    if (_head == null)
                    {
                        StereoRig rig = FindFirstObjectByType<StereoRig>();
                        if (rig != null) _head = rig.transform;
                    }
                }
            }
            if (_loader == null) return;
            LoadedScan scan = _loader.Scan;
            GameObject root = scan != null ? scan.Root : null;
            if (root != _scanRoot) Rebind(scan);
        }

        private void LateUpdate()
        {
            if (_scanRoot == null || _follower == null) return;
            Transform r = _scanRoot.transform;
            if (r.position != _lastPos || r.rotation != _lastRot)
            {
                _lastPos = r.position;
                _lastRot = r.rotation;
                _follower.transform.SetPositionAndRotation(_lastPos, _lastRot);
                if (_view != null) _view.SetPlacement(r.localToWorldMatrix);
            }
            if (_visuals == null || _view == null) return;

            if (!RoomBoundary.IsOn) { _visuals.Update(false, _probeLocal, 0); return; } // off: no probes
            Transform head = _head != null ? _head : (Camera.main != null ? Camera.main.transform : null);
            int n = RoomBoundary.CollectProbes(head != null ? head.position : Vector3.zero, head != null, _probeWorld);
            for (int i = 0; i < n; i++)
            {
                Vector3 local = _view.WorldToLocal(_probeWorld[i]);
                _probeLocal[i] = new Vector2(local.x, local.z);
            }
            _visuals.Update(RoomBoundary.IsOn, _probeLocal, n);
        }

        /// <summary>Starts over for a new (or removed) scan.</summary>
        private void Rebind(LoadedScan scan)
        {
            Teardown();
            _token++;
            _scanRoot = scan != null ? scan.Root : null;
            if (_scanRoot == null)
            {
                RoomBoundary.Publish(null, false, "Boundary: no scan loaded");
                return;
            }
            _lastPos = _scanRoot.transform.position;
            _lastRot = _scanRoot.transform.rotation;
            _follower = ScanColliders.CreateRoot();
            _follower.transform.SetPositionAndRotation(_lastPos, _lastRot);
            Build(scan, _token);
        }

        private void Teardown()
        {
            if (_bake != null)
            {
                _bake.Finish();
                _bake = null;
            }
            if (_visuals != null)
            {
                _visuals.Destroy();
                _visuals = null;
            }
            if (_follower != null)
            {
                Destroy(_follower);
                _follower = null;
            }
            _view = null;
            _scanRoot = null;
            if (RoomBoundary.IsReady || RoomBoundary.CollidersReady) RoomBoundary.Publish(null, false, "Boundary: no scan loaded");
        }

        private struct Computed
        {
            public PlayAreaResult Result;
            public bool FromCache;
        }

        private async void Build(LoadedScan scan, int token)
        {
            try
            {
                RoomBoundary.SetStatus("Boundary: reading the scan...");
                int unreadable;
                List<ScanMeshPart> parts = ScanColliders.FindParts(scan.Root, out unreadable);
                if (parts.Count == 0)
                {
                    Fail(token, unreadable > 0 ? "Boundary: off (the scan's meshes cannot be read)" : "Boundary: off (the scan has no meshes)");
                    return;
                }
                Vector3[] verts;
                int[] indices;
                ScanColliders.Flatten(parts, out verts, out indices);

                _bake = ScanColliders.StartBake(parts); // collision data is prepared in the background
                string key = KeyFor(scan);
                PlayAreaCache cache = _cache;
                RoomBoundary.SetStatus("Boundary: working out the floor...");
                Task<Computed> work = Task.Run(() => Compute(cache, key, verts, indices));
                while (!work.IsCompleted) await Task.Yield();
                if (token != _token || _destroyed) return;
                Computed done = await work;
                if (!done.Result.Ok)
                {
                    Fail(token, "Boundary: off (" + done.Result.Error + ")");
                    return;
                }

                // The wall and the questions work as soon as the area is known.
                _view = new PlayAreaView(done.Result.Area, _scanRoot.transform.localToWorldMatrix);
                _visuals = BoundaryVisuals.Create(done.Result.Area, _follower.transform);
                string text = "Boundary: ready, " + done.Result.Area.AreaSquareMeters.ToString("0.0") + " m2 of floor" + (done.FromCache ? " (saved)" : "");
                RoomBoundary.Publish(_view, false, text + ", colliders loading");
                Debug.Log("[Boundary] " + text);

                while (_bake != null && !_bake.IsDone)
                {
                    await Task.Yield();
                    if (token != _token || _destroyed) return;
                }
                if (_bake != null)
                {
                    _bake.Finish();
                    _bake = null;
                }
                for (int i = 0; i < parts.Count; i++)
                {
                    if (token != _token || _destroyed || _follower == null) return;
                    if (parts[i].Mesh == null) continue;
                    ScanColliders.AddCollider(_follower, parts[i]);
                    if (i + 1 < parts.Count) await Task.Yield(); // one mesh per frame
                }
                if (token != _token || _destroyed) return;
                RoomBoundary.Publish(_view, true, text);
            }
            catch (Exception e)
            {
                Fail(token, "Boundary: off (" + e.Message + ")");
            }
        }

        private void Fail(int token, string status)
        {
            if (token != _token) return;
            RoomBoundary.Publish(null, false, status);
            Debug.Log("[Boundary] " + status);
        }

        // Worker thread: saved result if there is one, otherwise work it out and save it.
        private static Computed Compute(PlayAreaCache cache, string key, Vector3[] verts, int[] indices)
        {
            PlayArea saved = cache.TryLoad(key);
            if (saved != null) return new Computed { Result = new PlayAreaResult { Area = saved }, FromCache = true };
            PlayAreaResult result = PlayAreaBuilder.Build(verts, indices);
            if (result.Ok) cache.TrySave(key, result.Area);
            return new Computed { Result = result, FromCache = false };
        }

        private static string KeyFor(LoadedScan scan)
        {
            try
            {
                string path = new ScanStore(Application.persistentDataPath).LastScanPath();
                if (path != null && ScanStore.DisplayName(path) == scan.Name)
                {
                    var info = new FileInfo(path);
                    return PlayAreaCache.KeyFor(scan.Name, info.Length, info.LastWriteTimeUtc.Ticks);
                }
            }
            catch (Exception)
            {
                // fall through to the weaker key
            }
            return PlayAreaCache.KeyFor(scan.Name, scan.Triangles, 0);
        }

        private void OnDestroy()
        {
            _destroyed = true;
            _token++;
            Teardown();
            RoomBoundary.Publish(null, false, "Boundary: no scan loaded");
        }
    }
}
