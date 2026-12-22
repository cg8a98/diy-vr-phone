using System;

namespace DiyVr.PcVr
{
    /// <summary>Where the PC streaming connection is. Shown to the owner through <see cref="PcVrMode.Status"/>.</summary>
    public enum PcVrState
    {
        Off,
        Searching,
        WaitingForApproval,
        Connecting,
        Streaming,
        Lost,
        Unavailable
    }

    /// <summary>What the ALVR client says on its status screen, reduced to the cases we care about.</summary>
    public enum PcVrHud { Other, Searching, Connecting, NetworkError, Disconnected, Restarting, Timeout }

    /// <summary>Reads the client's status text. The text may contain the PC's name and address, so it is classified and then dropped: never stored or logged.</summary>
    public static class PcVrHudClassifier
    {
        public static PcVrHud Classify(string text)
        {
            if (string.IsNullOrEmpty(text)) return PcVrHud.Other;
            string t = text.ToLowerInvariant();
            if (t.Contains("network error") || t.Contains("cannot connect")) return PcVrHud.NetworkError;
            if (t.Contains("restarting")) return PcVrHud.Restarting;
            if (t.Contains("timeout")) return PcVrHud.Timeout;
            if (t.Contains("disconnected")) return PcVrHud.Disconnected;
            if (t.Contains("successful connection") || t.Contains("stream will begin") || t.Contains("trying to connect"))
                return PcVrHud.Connecting;
            if (t.Contains("searching for streamer")) return PcVrHud.Searching;
            return PcVrHud.Other;
        }
    }

    /// <summary>
    /// The connection state machine. Pure logic, no Unity calls: the host feeds it events and the time.
    /// ALVR 20.x gives no separate "waiting for approval" signal, so that state is inferred: still searching after
    /// <see cref="ApprovalHintSeconds"/> means the PC probably has not trusted this phone yet.
    /// </summary>
    public sealed class PcVrStateMachine
    {
        public const float ApprovalHintSeconds = 10f;

        private float _searchingSince;

        public PcVrState State { get; private set; } = PcVrState.Off;
        public string Status { get; private set; } = StatusFor(PcVrState.Off);
        public event Action<PcVrState> Changed;

        public bool IsActive { get { return State != PcVrState.Off && State != PcVrState.Unavailable; } }

        public static string StatusFor(PcVrState s)
        {
            switch (s)
            {
                case PcVrState.Off: return "PC games: off";
                case PcVrState.Searching: return "PC games: looking for your PC on the Wi-Fi";
                case PcVrState.WaitingForApproval: return "PC games: waiting for approval on the PC. Open the ALVR window on the PC and press Trust next to this phone";
                case PcVrState.Connecting: return "PC games: connecting";
                case PcVrState.Streaming: return "PC games: connected, sending your head movement";
                case PcVrState.Lost: return "PC games: connection lost, trying again";
                case PcVrState.Unavailable: return "PC games: not available in this app version";
                default: return "PC games";
            }
        }

        private void Set(PcVrState s, float now)
        {
            if (s == PcVrState.Searching) _searchingSince = now;
            if (s == State) return;
            State = s;
            Status = StatusFor(s);
            var handler = Changed;
            if (handler != null) handler(s);
        }

        /// <summary>Switches on. Without the native library the state is Unavailable and nothing else happens.</summary>
        public void Start(bool libraryAvailable, float now)
        {
            if (IsActive) return;
            Set(libraryAvailable ? PcVrState.Searching : PcVrState.Unavailable, now);
            if (libraryAvailable) _searchingSince = now;
        }

        public void Stop()
        {
            Set(PcVrState.Off, 0f);
        }

        public void OnHud(PcVrHud hud, float now)
        {
            if (!IsActive) return;
            switch (hud)
            {
                case PcVrHud.Searching:
                    if (State == PcVrState.Lost || State == PcVrState.Connecting) Set(PcVrState.Searching, now);
                    break;
                case PcVrHud.Connecting:
                    if (State != PcVrState.Streaming) Set(PcVrState.Connecting, now);
                    break;
                case PcVrHud.NetworkError:
                case PcVrHud.Disconnected:
                case PcVrHud.Restarting:
                case PcVrHud.Timeout:
                    Set(PcVrState.Lost, now);
                    break;
            }
        }

        public void OnStreamingStarted(float now)
        {
            if (IsActive) Set(PcVrState.Streaming, now);
        }

        public void OnStreamingStopped(float now)
        {
            if (State == PcVrState.Streaming || State == PcVrState.Connecting) Set(PcVrState.Lost, now);
        }

        public void Tick(float now)
        {
            if (State == PcVrState.Searching && now - _searchingSince >= ApprovalHintSeconds)
                Set(PcVrState.WaitingForApproval, now);
        }
    }
}
