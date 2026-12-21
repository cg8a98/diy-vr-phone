using DiyVr.Hands;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.Thermal
{
    /// <summary>Pushes a governor level onto the things it controls. Safe to call often; each setter ignores repeats.</summary>
    public static class ThermalLevelApplier
    {
        private static int _savedFrameCap = -2; // -2 = nothing saved

        /// <summary>Hand tracking and picture size. Either argument may be null (feature not there).</summary>
        public static void Apply(int level, HandTrackingService hands, StereoRig rig)
        {
            if (hands != null) hands.MaxRate = ThermalLevels.HandLimiterRate(level);
            if (rig != null) rig.ResolutionScale = ThermalLevels.ResolutionScale(level);
            ApplyFrameCap(level);
        }

        /// <summary>Frame cap: only the last level lowers it, and the original cap comes back afterwards. Display mode is untouched.</summary>
        public static void ApplyFrameCap(int level)
        {
            int cap = ThermalLevels.FrameCap(level);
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
