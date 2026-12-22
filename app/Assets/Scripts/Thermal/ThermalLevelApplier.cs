using DiyVr.Hands;
using DiyVr.Power;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>Pushes a governor level onto the things it controls. Safe to call often; each setter ignores repeats.</summary>
    public static class ThermalLevelApplier
    {
        private static int _savedFrameCap = -2; // -2 = nothing saved

        /// <summary>Hand tracking and picture size. Either argument may be null (feature not there).</summary>
        public static void Apply(int level, HandTrackingService hands, StereoRig rig, bool halfRate = false)
        {
            DiyVr.Foveation.Foveation.HeatStep = level; // coarser picture edges before a smaller picture
            if (hands != null) hands.MaxRate = PowerLimits.CombineRate(ThermalLevels.HandLimiterRate(level), PowerLimits.HandRateCap);
            if (rig != null) rig.SetScales(Mathf.Min(ThermalLevels.ResolutionScale(level), PowerLimits.ResolutionCap),
                level > 0 || PowerLimits.ResolutionCap < 1f); // step 1 already drops the extra lens pixels
            ApplyFrameCap(level, halfRate);
        }

        /// <summary>Frame cap: only the last level lowers it, and the original cap comes back afterwards. Display mode is untouched.</summary>
        public static void ApplyFrameCap(int level, bool halfRate = false)
        {
            int cap = halfRate ? HalfRateLogic.FrameCap : ThermalLevels.FrameCap(level);
            if (cap > 0)
            {
                if (_savedFrameCap == -2) _savedFrameCap = Application.targetFrameRate;
                int original = _savedFrameCap;
                // -1 means "platform default" (no cap); anything at or below our cap is already low enough.
                if (original <= 0 || original > cap) Application.targetFrameRate = cap;
            }
            else if (_savedFrameCap != -2)
            {
                Application.targetFrameRate = _savedFrameCap;
                _savedFrameCap = -2;
            }
        }

        /// <summary>Forgets saved state (tests).</summary>
        public static void ForgetSavedFrameCap()
        {
            _savedFrameCap = -2;
        }
    }
}
