using System.Collections;
using DiyVr.Core;
using DiyVr.Diagnostics;
using DiyVr.Home;
using DiyVr.Movies;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Foveation
{
    /// <summary>
    /// Keeps the two eye textures of the StereoRig set up for the wanted level: again after every new texture
    /// (heat steps, rebuild) and after a pause. Turning off gets fresh textures, so Off is exactly as before.
    /// </summary>
    public sealed class FoveationRunner : MonoBehaviour
    {
        public const string TileId = "tools.sharpcentre";

        private StereoRig _rig;
        private float _nextRigLookup, _nextText, _overlayWantedUntil;
        private RenderTexture _left, _right;
        private int _leftName, _rightName;
        private FoveationLevel _applied = FoveationLevel.Off;
        private FoveationParams _sentLeft, _sentRight;
        private bool _enabledOnTextures, _resend, _timing, _working;
        private float _mediaEnded = -100f;
        private bool _wasMedia;

        /// <summary>The bigger picture comes back this long after a film or game, so a flickering stream does not flap it.</summary>
        public const float BoostAgainSeconds = 2f;
        private GazeBlend _gaze;
        private string _line = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            var go = new GameObject("Foveation");
            DontDestroyOnLoad(go);
            go.AddComponent<FoveationRunner>().Register();
        }

        /// <summary>The home menu tile and the overlay line (also used by the tests).</summary>
        public void Register()
        {
            HomeMenu.Register(TileId, "Sharp centre", HomeMenu.GroupTools, 50,
                () => Foveation.Status, Foveation.Toggle);
            OverlayExtraLines.SecondProvider = OverlayLine;
        }

        private string OverlayLine()
        {
            _overlayWantedUntil = Time.unscaledTime + 1f; // only measure while somebody reads it
            return _line;
        }

        private IEnumerator Start()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (true)
            {
                yield return endOfFrame;
                if (!FoveationNative.Available) continue;
                if (Time.unscaledTime < _overlayWantedUntil)
                {
                    FoveationNative.TimerTick();
                    _timing = true;
                }
                else if (_timing)
                {
                    FoveationNative.TimerStop();
                    _timing = false;
                }
            }
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) Reapply();
        }

        private void OnApplicationFocus(bool focus)
        {
            if (focus) Reapply();
        }

        /// <summary>Set the textures up again (their GL names may have changed).</summary>
        private void Reapply()
        {
            _left = _right = null;
            _resend = true;
        }

        private void LateUpdate()
        {
            if (_rig == null)
            {
                if (Time.unscaledTime < _nextRigLookup) return;
                _nextRigLookup = Time.unscaledTime + 1f;
                _rig = FindFirstObjectByType<StereoRig>();
                if (_rig == null) return;
            }

            bool film = Cinema.PlaybackActive, game = PcPicture.Shown;
            bool media = film || game;
            if (_wasMedia && !media) _mediaEnded = Time.unscaledTime;
            _wasMedia = media;
            Foveation.Effective = FoveationMath.Effective(Foveation.Level, Foveation.HeatStep, media);
            CheckNative();

            var profile = _rig.ActiveProfile;
            Foveation.RenderScale = FoveationMath.RenderScale(_working && Foveation.Supported, Foveation.Level,
                media || Time.unscaledTime - _mediaEnded < BoostAgainSeconds, profile.ToParams().ReversedLens);
            bool fresh = _rig.SetScales(_rig.ResolutionScale, Foveation.RenderScale);
            Drive(Foveation.Supported ? Foveation.Effective : FoveationLevel.Off, fresh);
            Foveation.UpdateStatus(film, game);

            if (Time.unscaledTime >= _nextText && Time.unscaledTime < _overlayWantedUntil)
            {
                _nextText = Time.unscaledTime + 0.5f;
                int us = FoveationNative.GpuMicros;
                _line = "Sharp centre " + Foveation.Status + (us > 0 ? ", GPU " + (us / 1000f).ToString("0.0") + " ms" : ", GPU n/a");
            }
        }

        private void CheckNative()
        {
            if (!Foveation.Supported || !_enabledOnTextures) return;
            int status = FoveationNative.Status;
            if (status == FoveationNative.StatusOk) _working = true;
            if (status == FoveationNative.StatusUnsupported) Foveation.Failure = "Not supported";
            else if (status == FoveationNative.StatusError)
            {
                Foveation.Failure = "Off after error";
                Debug.LogWarning("Foveation off: GL error 0x" + FoveationNative.Error.ToString("x"));
            }
        }

        private void Drive(FoveationLevel level, bool freshTextures)
        {
            if (level == FoveationLevel.Off)
            {
                if (_enabledOnTextures)
                {
                    // The extension cannot be switched off on a texture, so the eyes get new ones (once per change).
                    if (!freshTextures) _rig.RecreateEyeTextures();
                    _enabledOnTextures = false;
                    _left = _right = null;
                }
                _applied = level;
                return;
            }
            if (!FoveationNative.Available)
            {
                if (!Application.isEditor) Foveation.Failure = "Not supported";
                return;
            }

            RenderTexture left = _rig.LeftTexture, right = _rig.RightTexture;
            if (left == null || right == null || !left.IsCreated() || !right.IsCreated()) return;
            bool newTextures = !ReferenceEquals(left, _left) || !ReferenceEquals(right, _right);
            if (newTextures)
            {
                _left = left;
                _right = right;
                // Waits for the render thread, so only for new textures.
                _leftName = (int)left.GetNativeTexturePtr();
                _rightName = (int)right.GetNativeTexturePtr();
            }

            Vector2 gazeTan = Vector2.zero;
            bool hasGaze = false;
            var source = Foveation.Gaze;
            if (Foveation.FollowEyes && source != null)
            {
                Vector3 dir;
                if (source(out dir) && dir.z > 0.2f)
                {
                    hasGaze = true;
                    gazeTan = new Vector2(dir.x / dir.z, dir.y / dir.z);
                }
            }
            _gaze.Step(Time.unscaledDeltaTime, hasGaze, gazeTan);

            var p = _rig.ActiveProfile.ToParams();
            var l = FoveationMath.Params(StereoGeometry.ComputeEye(p, EyeSide.Left), level, _gaze.Tan, _gaze.AngleScale);
            var r = FoveationMath.Params(StereoGeometry.ComputeEye(p, EyeSide.Right), level, _gaze.Tan, _gaze.AngleScale);
            if (!newTextures && !_resend && level == _applied && !Moved(l, _sentLeft) && !Moved(r, _sentRight)) return;

            FoveationNative.SetEye(0, _leftName, l);
            FoveationNative.SetEye(1, _rightName, r);
            FoveationNative.Apply();
            _sentLeft = l;
            _sentRight = r;
            _applied = level;
            _enabledOnTextures = true;
            _resend = false;
        }

        private static bool Moved(FoveationParams a, FoveationParams b)
        {
            return Mathf.Abs(a.FocalX - b.FocalX) > 0.005f || Mathf.Abs(a.FocalY - b.FocalY) > 0.005f
                || Mathf.Abs(a.GainX - b.GainX) > 0.01f || Mathf.Abs(a.GainY - b.GainY) > 0.01f;
        }
    }
}
