namespace DiyVr.Movies
{
    /// <summary>What the cinema is doing, in plain terms.</summary>
    public enum CinemaState
    {
        /// <summary>Nothing open.</summary>
        Idle = 0,
        /// <summary>Opening or waiting for data (also after a seek).</summary>
        Buffering = 1,
        /// <summary>Ready but paused.</summary>
        Paused = 2,
        Playing = 3,
        /// <summary>Reached the end.</summary>
        Ended = 4,
        /// <summary>Something went wrong; see Status.</summary>
        Error = 5
    }

    /// <summary>
    /// Turns the player's raw readings (ExoPlayer state 1 idle, 2 buffering, 3 ready, 4 ended, plus play-when-ready and
    /// an error flag) into <see cref="CinemaState"/> and reports changes once. An error stays until a new open or stop.
    /// </summary>
    public sealed class PlaybackStateMachine
    {
        public const int ExoIdle = 1, ExoBuffering = 2, ExoReady = 3, ExoEnded = 4;

        public CinemaState State { get; private set; }
        public bool Opened { get; private set; }
        public bool EndedSignalled { get; private set; }

        /// <summary>A new item is being opened: Buffering until the player says otherwise.</summary>
        public CinemaState Open()
        {
            Opened = true;
            EndedSignalled = false;
            State = CinemaState.Buffering;
            return State;
        }

        public CinemaState Stop()
        {
            Opened = false;
            EndedSignalled = false;
            State = CinemaState.Idle;
            return State;
        }

        /// <summary>
        /// Feed the latest readings. Returns true when the state changed. <paramref name="endedNow"/> turns true
        /// exactly once per end of playback.
        /// </summary>
        public bool Update(int exoState, bool playWhenReady, bool hasError, out bool endedNow)
        {
            endedNow = false;
            if (!Opened) return false;
            CinemaState next;
            if (hasError) next = CinemaState.Error;
            else if (State == CinemaState.Error) return false; // sticky
            else
            {
                switch (exoState)
                {
                    case ExoBuffering: next = CinemaState.Buffering; break;
                    case ExoReady: next = playWhenReady ? CinemaState.Playing : CinemaState.Paused; break;
                    case ExoEnded: next = CinemaState.Ended; break;
                    default: next = State == CinemaState.Buffering ? CinemaState.Buffering : State; break; // idle right after open
                }
            }
            if (next == CinemaState.Ended && !EndedSignalled) { EndedSignalled = true; endedNow = true; }
            if (next != CinemaState.Ended) EndedSignalled = false;
            if (next == State) return false;
            State = next;
            return true;
        }

        /// <summary>True while a video is on the screen and should keep the phone busy (playing or buffering).</summary>
        public static bool IsActive(CinemaState state)
        {
            return state == CinemaState.Playing || state == CinemaState.Buffering;
        }
    }
}
