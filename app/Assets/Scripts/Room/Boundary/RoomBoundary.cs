using System;
using UnityEngine;

namespace DiyVr.Room
{
    /// <summary>
    /// Milestone 3.5, the public face. Colliders and a play boundary built from the loaded room scan.
    /// Everything uses world coordinates (the scan follows the room frame, so these stay right after alignment).
    /// Free-floor and distance questions are horizontal: the height of the point is ignored.
    /// If there is no scan, no floor, or the feature is off, the questions answer "not ready" and nothing breaks.
    /// </summary>
    public static class RoomBoundary
    {
        /// <summary>Physics layer number of the scan colliders.</summary>
        public const int ColliderLayer = ScanColliders.Layer;
        /// <summary>Layer mask for raycasts that should hit only the scan (floor, walls, furniture).</summary>
        public const int ColliderMask = ScanColliders.LayerMask;
        /// <summary>A probe set longer ago than this (seconds) no longer counts.</summary>
        public const float ProbeLifetime = 0.3f;
        public const int ProbeSlots = 4;

        private static PlayAreaView _view;
        private static bool _collidersReady;
        private const string OnKey = "diyvr.boundary.on";
        private static bool _on = true;
        private static bool _onLoaded;
        private static string _status = "Boundary: no scan loaded";
        private static readonly Vector3[] ProbePositions = new Vector3[ProbeSlots];
        private static readonly float[] ProbeTimes = new float[ProbeSlots];

        /// <summary>True once the play area is worked out for the scan now loaded.</summary>
        public static bool IsReady { get { return _view != null; } }
        /// <summary>True once the scan can be hit by raycasts.</summary>
        public static bool CollidersReady { get { return _collidersReady; } }
        /// <summary>Whether the wall display is switched on (it only shows near the boundary anyway).</summary>
        public static bool IsOn
        {
            get
            {
                if (!_onLoaded) LoadOn();
                return _on;
            }
        }
        public static string Status { get { return _status; } }

        /// <summary>Raised when the play area becomes ready, changes (new scan) or goes away. Read <see cref="IsReady"/>.</summary>
        public static event Action ReadyChanged;

        /// <summary>Floor height in the world, metres. 0 if not ready.</summary>
        public static float FloorY { get { return _view != null ? _view.FloorY : 0f; } }
        /// <summary>Area of the walkable floor in square metres. 0 if not ready.</summary>
        public static float AreaSquareMeters { get { return _view != null ? _view.Area.AreaSquareMeters : 0f; } }
        /// <summary>The play area in the world, or null.</summary>
        public static PlayAreaView View { get { return _view; } }

        /// <summary>Switches the wall display on or off. Returns the new state.</summary>
        public static bool Toggle()
        {
            SetOn(!IsOn);
            return _on;
        }

        /// <summary>Switches the wall display and remembers the choice. Default on.</summary>
        public static void SetOn(bool on)
        {
            _onLoaded = true;
            _on = on;
            try
            {
                PlayerPrefs.SetInt(OnKey, on ? 1 : 0);
                PlayerPrefs.Save();
            }
            catch (Exception) { }
        }

        /// <summary>A few words for the home menu tile. Off says plainly that no wall will show.</summary>
        public static string TileStatus
        {
            get { return !IsOn ? "OFF, no wall" : IsReady ? "On" : "On, not ready"; }
        }

        private static void LoadOn()
        {
            _onLoaded = true;
            try { _on = PlayerPrefs.GetInt(OnKey, 1) != 0; }
            catch (Exception) { _on = true; }
        }

        /// <summary>Forgets the cached switch so the next read comes from the saved setting (tests).</summary>
        public static void ReloadSettings() { _onLoaded = false; }

        /// <summary>The outer outline in world coordinates at floor height, counter-clockwise from above. Empty if not ready. Do not change it.</summary>
        public static Vector3[] Outline { get { return _view != null ? _view.Outline : NoPoints; } }

        /// <summary>True if the spot under <paramref name="world"/> is free floor at least <paramref name="margin"/> from anything blocked. False if not ready.</summary>
        public static bool IsFree(Vector3 world, float margin = 0f)
        {
            return _view != null && _view.IsFree(world, margin);
        }

        /// <summary>
        /// Distance in metres from the spot under <paramref name="world"/> to the nearest wall or obstacle, and the
        /// horizontal direction towards it. Returns false if not ready (distance infinity) or if the point is not on free floor.
        /// </summary>
        public static bool NearestBoundary(Vector3 world, out float distance, out Vector3 direction)
        {
            if (_view == null)
            {
                distance = float.PositiveInfinity;
                direction = Vector3.zero;
                return false;
            }
            return _view.Nearest(world, out distance, out direction);
        }

        /// <summary>A random spot on free floor at floor height. False if not ready or no spot has that much room.</summary>
        public static bool RandomFreePoint(out Vector3 world, float margin = 0f)
        {
            if (_view == null)
            {
                world = Vector3.zero;
                return false;
            }
            return _view.RandomFreePoint(out world, margin);
        }

        /// <summary>Raycast against the scan only. False if colliders are not ready or nothing is hit.</summary>
        public static bool Raycast(Ray ray, out RaycastHit hit, float maxDistance = 20f)
        {
            if (!_collidersReady)
            {
                hit = default(RaycastHit);
                return false;
            }
            return Physics.Raycast(ray, out hit, maxDistance, ColliderMask, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Tells the boundary where a tracked hand (or anything else that should light the wall up) is, in world
        /// coordinates. Call it every frame the hand is tracked; a slot not refreshed for <see cref="ProbeLifetime"/>
        /// seconds is ignored. slot is 0..<see cref="ProbeSlots"/>-1.
        /// </summary>
        public static void SetProbe(int slot, Vector3 world)
        {
            if (slot < 0 || slot >= ProbeSlots) return;
            ProbePositions[slot] = world;
            ProbeTimes[slot] = Time.unscaledTime;
        }

        internal static int CollectProbes(Vector3 head, bool hasHead, Vector3[] into)
        {
            int n = 0;
            if (hasHead) into[n++] = head;
            float now = Time.unscaledTime;
            for (int i = 0; i < ProbeSlots; i++)
                if (ProbeTimes[i] > 0f && now - ProbeTimes[i] <= ProbeLifetime) into[n++] = ProbePositions[i];
            return n;
        }

        // ---- set by BoundaryController ----

        internal static void Publish(PlayAreaView view, bool collidersReady, string status)
        {
            _view = view;
            _collidersReady = collidersReady;
            _status = status;
            Raise();
        }

        internal static void SetStatus(string status)
        {
            _status = status;
        }

        internal static void SetCollidersReady(bool ready)
        {
            _collidersReady = ready;
        }

        private static void Raise()
        {
            Action handler = ReadyChanged;
            if (handler != null) handler();
        }

        private static readonly Vector3[] NoPoints = new Vector3[0];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _view = null;
            _collidersReady = false;
            _onLoaded = false;
            _status = "Boundary: no scan loaded";
            Array.Clear(ProbeTimes, 0, ProbeTimes.Length);
            ReadyChanged = null;
        }
    }
}
