namespace DiyVr.PcVr
{
    /// <summary>
    /// Public switch for streaming PC VR games to the headset. Off by default. While on, camera view, hand tracking and plane
    /// detection are switched off and restored exactly afterwards. If the app was built without the ALVR library, State is
    /// Unavailable and Status says so; nothing else changes.
    /// </summary>
    public static class PcVrMode
    {
        public static PcVrState State { get { return PcVrHost.Instance != null ? PcVrHost.Instance.State : PcVrState.Off; } }

        public static string Status
        {
            get { return PcVrHost.Instance != null ? PcVrHost.Instance.Status : PcVrStateMachine.StatusFor(PcVrState.Off); }
        }

        /// <summary>Codec, size, frames per second, decode time and delay (or why there is no picture). Empty when not streaming.</summary>
        public static string VideoLine { get { return PcVrHost.Instance != null ? PcVrHost.Instance.VideoLine : ""; } }

        /// <summary>Short text for the Home menu.</summary>
        public static string ShortStatus
        {
            get { return ShortFor(State, PcVrHost.Instance != null && PcVrHost.Instance.HasPicture); }
        }

        public static string ShortFor(PcVrState s, bool hasPicture = false)
        {
            switch (s)
            {
                case PcVrState.Off: return "Off (trial)";
                case PcVrState.Searching: return "Looking for your PC";
                case PcVrState.WaitingForApproval: return "Press Trust in ALVR on the PC";
                case PcVrState.Connecting: return "Connecting";
                case PcVrState.Streaming: return hasPicture ? "Playing" : "Connected, waiting for picture";
                case PcVrState.Lost: return "Connection lost, retrying";
                default: return "Not available in this build";
            }
        }

        /// <summary>True while the mode is switched on (searching, connecting, streaming or lost).</summary>
        public static bool IsOn { get { return State != PcVrState.Off && State != PcVrState.Unavailable; } }

        public static event System.Action<PcVrState> StateChanged
        {
            add { PcVrHost.Ensure().StateChanged += value; }
            remove { if (PcVrHost.Instance != null) PcVrHost.Instance.StateChanged -= value; }
        }

        public static void Start() { PcVrHost.Ensure().StartMode(); }

        public static void Stop() { if (PcVrHost.Instance != null) PcVrHost.Instance.StopMode(); }

        public static void Toggle() { if (IsOn) Stop(); else Start(); }
    }
}
