using System.Collections.Generic;
using DiyVr.Core;
using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.Home
{
    /// <summary>
    /// The home menu: a world-fixed panel with one list row per registered tile (grouped), plus "Recentre" and "Close" buttons.
    /// Opens in front of you and stays where it was put; "Recentre" (or opening it again) moves it in front of you again.
    /// Open and close: controller START (routed here by GamepadControls through <see cref="HomeMenu.RequestToggle"/>), a pinch held for
    /// about a second while looking at nothing interactive, or from code. B and the Close button close it.
    /// While it is open, controller A and B belong to it (see <see cref="HomeMenu.IsOpen"/>); the head tracking and the world keep running.
    /// Runs after GamepadControls and UiInput in a frame, so those still see the menu as open on the frame it closes.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class HomeMenuController : MonoBehaviour
    {
        public const int VisibleRows = 5;
        public const float PanelWidth = 1.9f;
        private const float StatusRefreshSeconds = 0.25f;

        public static HomeMenuController Instance { get; private set; }

        /// <summary>The head to place the menu in front of. When null the gaze pointer's object, then the main camera, is used.</summary>
        public Transform head;

        public bool IsOpen { get { return _logic.IsOpen; } }
        public UiPanel Panel { get { return _panel; } }
        public UiList List { get { return _list; } }
        public int RowItemCount { get { return _rows.Count; } }

        private readonly HomeMenuLogic _logic = new HomeMenuLogic();
        private readonly PinchHoldOpen _hold = new PinchHoldOpen();
        private readonly List<HomeRow> _rows = new List<HomeRow>();
        private UiPanel _panel;
        private UiList _list;
        private int _shownVersion = -1;
        private float _nextRefresh;
        private GazePointer _gaze;
        private float _nextLookup;

        private void Awake() { Instance = this; }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (_logic.IsOpen) HomeMenu.IsOpen = false;
            if (_panel != null) Destroy(_panel.gameObject);
        }

        /// <summary>Builds the panel (once, hidden). Public so an EditMode test can run it.</summary>
        public void Build()
        {
            if (_panel != null) return;
            _panel = UiPanel.Create("Home", PanelWidth);
            _panel.AddTitle("Home");
            _list = _panel.AddList(VisibleRows, BindRow, OnSelected);
            _panel.AddLabel("A or pinch: select    B: close    stick or drag: scroll", true);
            _panel.AddButton("Recentre", Recentre, 2, 0);
            _panel.AddButton("Close", Close, 2, 1);
            _panel.Finish();
            _panel.Hide();
            RebuildRows();
        }

        /// <summary>Opens the menu in front of the head (no effect if already open).</summary>
        public void Open()
        {
            Build();
            if (!_logic.Open()) return;
            HomeMenu.IsOpen = true;
            RebuildRows();
            _list.ScrollBy(-_list.Model.Offset);
            _panel.Show();
            PlaceInFront();
            _nextRefresh = 0f;
        }

        public void Close()
        {
            if (!_logic.Close()) return;
            HomeMenu.IsOpen = false;
            if (_panel != null) _panel.Hide();
        }

        public void Toggle()
        {
            if (_logic.IsOpen) Close(); else Open();
        }

        /// <summary>Moves the open menu in front of the head again.</summary>
        public void Recentre()
        {
            if (_panel != null && _logic.IsOpen) PlaceInFront();
        }

        private void PlaceInFront()
        {
            Transform h = Head();
            if (h == null) return;
            _panel.PlaceInFront(h.position, h.forward);
        }

        private Transform Head()
        {
            if (head != null) return head;
            if (_gaze == null && Time.unscaledTime >= _nextLookup)
            {
                _nextLookup = Time.unscaledTime + 1f;
                _gaze = FindFirstObjectByType<GazePointer>();
            }
            if (_gaze != null) return _gaze.transform;
            return Camera.main != null ? Camera.main.transform : null;
        }

        private void Update() { RunUpdate(); }

        /// <summary>One frame of menu logic (what Update does). Public so an EditMode test can drive it.</summary>
        public void RunUpdate()
        {
            var pad = Gamepad.current;
            bool padFree = pad != null && !ControllerModal.IsOpen;

            if (HomeMenu.ConsumeToggleRequest()) Toggle();

            if (_logic.IsOpen)
            {
                // A pinch that is still held when the menu closes must not open it again.
                _hold.Update(UiInput.Instance != null && UiInput.Instance.PinchHeld, false, 0f, true);
                if (padFree && pad.buttonEast.wasPressedThisFrame) { Close(); return; } // B = back
                if (HomeMenu.Version != _shownVersion) RebuildRows();
                if (Time.unscaledTime >= _nextRefresh)
                {
                    _nextRefresh = Time.unscaledTime + StatusRefreshSeconds;
                    RefreshStatuses();
                }
                return;
            }

            // Closed: a pinch held for about a second while looking at nothing interactive opens it.
            // Made here, not only by the first panel: otherwise the pinch would not work until START had opened the menu once.
            var input = UiInput.EnsureExists();
            if (_gaze == null) Head();
            bool onInteractive = _gaze != null && _gaze.CurrentTarget != null;
            if (_hold.Update(input.PinchHeld, onInteractive, Time.unscaledDeltaTime, ControllerModal.IsOpen)) Open();
        }

        private void RebuildRows()
        {
            _shownVersion = HomeMenu.Version;
            HomeRows.Build(HomeMenu.Entries, _rows);
            if (_list != null) _list.SetCount(_rows.Count);
        }

        private void BindRow(int index, UiListRow row)
        {
            if (index < 0 || index >= _rows.Count) return;
            HomeRow r = _rows[index];
            if (r.Entry == null) row.SetContent(r.Header, string.Empty, true, false);
            else row.SetContent(r.Entry.Title, r.Entry.StatusText(), false, true);
        }

        private void RefreshStatuses()
        {
            if (_list == null) return;
            for (int slot = 0; slot < _list.RowCount; slot++)
            {
                UiListRow row = _list.GetRow(slot);
                int i = row.BoundIndex;
                if (i < 0 || i >= _rows.Count || _rows[i].Entry == null) continue;
                row.SetSecondary(_rows[i].Entry.StatusText());
            }
        }

        private void OnSelected(int index)
        {
            if (index < 0 || index >= _rows.Count) return;
            HomeEntry e = _rows[index].Entry;
            if (e == null) return;
            e.Select();
            if (e.CloseMenuOnSelect) Close();
            _nextRefresh = 0f; // show the new state on the next frame
        }
    }
}
