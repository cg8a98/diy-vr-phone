namespace DiyVr.Home
{
    /// <summary>Pure open / close rules of the home menu.</summary>
    public sealed class HomeMenuLogic
    {
        public bool IsOpen { get; private set; }

        /// <summary>How many times the menu has been opened (a fresh open recentres it).</summary>
        public int OpenCount { get; private set; }

        /// <summary>Opens the menu. Returns true if it was closed.</summary>
        public bool Open()
        {
            if (IsOpen) return false;
            IsOpen = true;
            OpenCount++;
            return true;
        }

        /// <summary>Closes the menu. Returns true if it was open.</summary>
        public bool Close()
        {
            if (!IsOpen) return false;
            IsOpen = false;
            return true;
        }

        /// <summary>START: opens a closed menu, closes an open one. Returns the new state.</summary>
        public bool Toggle()
        {
            if (IsOpen) Close(); else Open();
            return IsOpen;
        }

        /// <summary>B: closes the menu. Returns true when the press was used (the menu was open), so nothing else should react to it.</summary>
        public bool Back()
        {
            return Close();
        }
    }

    /// <summary>
    /// Opens the menu with a hand: pinch and keep pinching for <see cref="HoldSeconds"/> while looking at nothing interactive.
    /// Looking at an interactive object (a button, a cube) or letting go restarts the count. After it fires, the pinch must be
    /// released before it can fire again.
    /// </summary>
    public sealed class PinchHoldOpen
    {
        public const float HoldSeconds = 1f;

        private float _held;
        private bool _fired;

        /// <summary>Seconds the current qualifying pinch has lasted.</summary>
        public float Held { get { return _held; } }

        /// <summary>Call every frame. Returns true once, on the frame the hold completes.</summary>
        /// <param name="taken">Somebody else is using input (or the menu is open): this pinch is used up and cannot
        /// open the menu, also after they let go.</param>
        public bool Update(bool pinching, bool lookingAtInteractive, float deltaTime, bool taken = false)
        {
            if (!pinching) { _held = 0f; _fired = false; return false; }
            if (taken) { _held = 0f; _fired = true; return false; }
            if (_fired) return false;
            if (lookingAtInteractive) { _held = 0f; return false; }
            _held += deltaTime;
            if (_held < HoldSeconds) return false;
            _fired = true;
            _held = 0f;
            return true;
        }

        public void Reset() { _held = 0f; _fired = false; }
    }

    /// <summary>One line of the menu list: a group title or a tile.</summary>
    public struct HomeRow
    {
        public string Header;      // non-null = a group title row
        public HomeEntry Entry;    // non-null = a tile
    }

    /// <summary>Pure: turns the registry's sorted entries into list rows (a header row before each new group).</summary>
    public static class HomeRows
    {
        public static void Build(System.Collections.Generic.IReadOnlyList<HomeEntry> entries, System.Collections.Generic.List<HomeRow> rows)
        {
            rows.Clear();
            string group = null;
            for (int i = 0; i < entries.Count; i++)
            {
                if (entries[i].Group != group)
                {
                    group = entries[i].Group;
                    rows.Add(new HomeRow { Header = group });
                }
                rows.Add(new HomeRow { Entry = entries[i] });
            }
        }
    }
}
