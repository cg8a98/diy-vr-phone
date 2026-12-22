using System.Collections;
using DiyVr.Eyes.App;
using DiyVr.Eyes.Cameras;
using DiyVr.Home;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Foveation.Eyes
{
    using Sharp = DiyVr.Foveation.Foveation;

    /// <summary>
    /// Lets "Sharp centre" follow the eyes (ticket 8.3's <see cref="EyeGaze"/>). The tile exists only while eye tracking
    /// runs on real cameras, never with the drawn test eyes. Off until the owner switches it on.
    /// </summary>
    public sealed class SharpCentreEyes : MonoBehaviour
    {
        public const string TileId = "tools.sharpfollow";
        private const float MaxAgeSeconds = 0.25f;

        private static StereoRig _rig;
        private bool _offered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("SharpCentreEyes");
            DontDestroyOnLoad(go);
            go.AddComponent<SharpCentreEyes>();
        }

        /// <summary>Real cameras only.</summary>
        public static bool Offered(EyeSourceKind? tracking, bool camerasOn)
        {
            return tracking == EyeSourceKind.Cameras && camerasOn;
        }

        private static bool OfferedNow
        {
            get { var s = EyeService.Current; return Offered(s != null ? s.Kind : (EyeSourceKind?)null, EyeCameras.IsOn); }
        }

        private IEnumerator Start()
        {
            var wait = new WaitForSecondsRealtime(1f);
            while (true)
            {
                Offer(OfferedNow);
                if (_offered && _rig == null) _rig = FindFirstObjectByType<StereoRig>();
                yield return wait;
            }
        }

        /// <summary>Adds or removes the tile (public for the tests).</summary>
        public void Offer(bool offered)
        {
            if (offered == _offered) return;
            _offered = offered;
            if (offered)
            {
                Sharp.Gaze = TryGaze;
                HomeMenu.Register(TileId, "Sharp follows eyes", HomeMenu.GroupTools, 51,
                    () => Sharp.FollowEyes ? "On" : "Off", () => Sharp.FollowEyes = !Sharp.FollowEyes);
            }
            else
            {
                Sharp.Gaze = null;
                HomeMenu.Unregister(TileId);
            }
        }

        private static bool TryGaze(out Vector3 headDirection)
        {
            headDirection = Vector3.forward;
            if (_rig == null || !OfferedNow) return false;
            if (!EyeGaze.TryGet(out var world, out var confidence, out var age)) return false;
            if (confidence < GazeAssist.MinConfidence || age > MaxAgeSeconds) return false;
            headDirection = _rig.transform.InverseTransformDirection(world);
            return true;
        }
    }
}
