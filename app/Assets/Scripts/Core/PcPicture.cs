using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// True while the PC game's picture fills the view (set by PC mode). Panels that would draw over the game and catch
    /// the gaze hide while it is true and come back afterwards. The home menu and notifications stay.
    /// </summary>
    public static class PcPicture
    {
        public static bool Shown { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Shown = false; }
    }
}
