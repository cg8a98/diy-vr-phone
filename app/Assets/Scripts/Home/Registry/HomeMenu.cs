using System;
using System.Collections.Generic;

namespace DiyVr.Home
{
    /// <summary>One tile of the home menu. Made by <see cref="HomeMenu.Register"/>.</summary>
    public sealed class HomeEntry
    {
        public readonly string Id;
        public readonly string Title;
        public readonly string Group;
        public readonly int Order;
        /// <summary>When true the menu closes right after <see cref="Select"/> (the feature draws something in front of you).</summary>
        public readonly bool CloseMenuOnSelect;

        private readonly Func<string> _status;
        private readonly Action _select;

        internal HomeEntry(string id, string title, string group, int order, Func<string> status, Action select, bool closeMenuOnSelect)
        {
            Id = id;
            Title = title;
            Group = group;
            Order = order;
            _status = status;
            _select = select;
            CloseMenuOnSelect = closeMenuOnSelect;
        }

        /// <summary>The short state text shown on the tile ("On", "Off", "3 cubes"...). Never throws, never null.</summary>
        public string StatusText()
        {
            if (_status == null) return string.Empty;
            try { return _status() ?? string.Empty; }
            catch (Exception e) { HomeMenu.Report(Id, e); return "error"; }
        }

        /// <summary>Runs the feature's action. Never throws.</summary>
        public void Select()
        {
            if (_select == null) return;
            try { _select(); }
            catch (Exception e) { HomeMenu.Report(Id, e); }
        }
    }

    /// <summary>
    /// The home menu's tile registry. Dependency-free (no Unity, no other assembly) so every feature can call it from
    /// its own bootstrap without creating an assembly cycle:
    /// <code>HomeMenu.Register("jellyfin", "Jellyfin", HomeMenu.GroupApps, 10, () => Client.Status, () => Browser.Open());</code>
    /// Registering an id that already exists replaces that tile (so a bootstrap that runs twice is harmless).
    /// </summary>
    public static class HomeMenu
    {
        public const string GroupView = "View";
        public const string GroupApps = "Apps";
        public const string GroupScan = "Scan";
        public const string GroupRoom = "Room";
        public const string GroupTools = "Tools";

        /// <summary>Order of the well-known groups. Any other group comes after them, alphabetically.</summary>
        public static readonly string[] GroupOrder = { GroupView, GroupApps, GroupScan, GroupRoom, GroupTools };

        private static readonly List<HomeEntry> Sorted = new List<HomeEntry>();
        private static bool _toggleRequested;

        /// <summary>Increases on every change to the registry; the menu rebuilds its list when it differs from what it showed.</summary>
        public static int Version { get; private set; }

        /// <summary>True while the menu is open. Set by the menu itself; read by input code that must leave A/B alone.</summary>
        public static bool IsOpen { get; set; }

        /// <summary>Where unexpected errors from tiles go (the menu sets it to a log call). Null = ignore.</summary>
        public static Action<string, Exception> ErrorHandler { get; set; }

        /// <summary>Entries in display order: group, then Order, then Title, then Id. Do not modify.</summary>
        public static IReadOnlyList<HomeEntry> Entries { get { return Sorted; } }

        /// <summary>
        /// Adds a tile, or replaces the tile with the same id. Returns true when the id was new, false when it replaced one
        /// (or when the arguments were unusable: empty id or title, in which case nothing is added).
        /// <paramref name="status"/> and <paramref name="select"/> may be null.
        /// </summary>
        public static bool Register(string id, string title, string group, int order, Func<string> status, Action select, bool closeMenuOnSelect = false)
        {
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(title)) return false;
            var entry = new HomeEntry(id, title, string.IsNullOrEmpty(group) ? GroupTools : group, order, status, select, closeMenuOnSelect);
            bool isNew = true;
            for (int i = 0; i < Sorted.Count; i++)
            {
                if (Sorted[i].Id != id) continue;
                Sorted.RemoveAt(i);
                isNew = false;
                break;
            }
            Sorted.Add(entry);
            Sorted.Sort(Compare);
            Version++;
            return isNew;
        }

        /// <summary>Removes a tile. Returns false when there was none with that id.</summary>
        public static bool Unregister(string id)
        {
            for (int i = 0; i < Sorted.Count; i++)
            {
                if (Sorted[i].Id != id) continue;
                Sorted.RemoveAt(i);
                Version++;
                return true;
            }
            return false;
        }

        /// <summary>The tile with this id, or null.</summary>
        public static HomeEntry Find(string id)
        {
            for (int i = 0; i < Sorted.Count; i++) if (Sorted[i].Id == id) return Sorted[i];
            return null;
        }

        /// <summary>Asks the menu to open (if closed) or close (if open) on its next update. Called by the controller START handler.</summary>
        public static void RequestToggle() { _toggleRequested = true; }

        /// <summary>Returns true once per <see cref="RequestToggle"/>.</summary>
        public static bool ConsumeToggleRequest()
        {
            bool r = _toggleRequested;
            _toggleRequested = false;
            return r;
        }

        /// <summary>Removes every tile and resets the flags. Used by tests and by the menu's static reset.</summary>
        public static void Clear()
        {
            Sorted.Clear();
            _toggleRequested = false;
            IsOpen = false;
            Version++;
        }

        /// <summary>Rank of a group: its index in <see cref="GroupOrder"/>, or the number of known groups for any other group.</summary>
        public static int GroupRank(string group)
        {
            for (int i = 0; i < GroupOrder.Length; i++) if (GroupOrder[i] == group) return i;
            return GroupOrder.Length;
        }

        /// <summary>Ordering used for the tiles: group rank, group name (unknown groups), Order, Title, Id.</summary>
        public static int Compare(HomeEntry a, HomeEntry b)
        {
            int c = GroupRank(a.Group).CompareTo(GroupRank(b.Group));
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Group, b.Group);
            if (c != 0) return c;
            c = a.Order.CompareTo(b.Order);
            if (c != 0) return c;
            c = string.CompareOrdinal(a.Title, b.Title);
            if (c != 0) return c;
            return string.CompareOrdinal(a.Id, b.Id);
        }

        internal static void Report(string id, Exception e)
        {
            var h = ErrorHandler;
            if (h != null) h(id, e);
        }
    }
}
