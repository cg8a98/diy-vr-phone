using System;
using System.Collections.Generic;
using DiyVr.AppWindows;
using DiyVr.Home;
using DiyVr.Movies;
using DiyVr.Notifications;
using DiyVr.Passthrough;
using DiyVr.PcVr;
using DiyVr.Room;
using DiyVr.Stereo;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>
    /// Runs home space. "On" is the owner's choice; "active" means it is on and nothing more important (film, PC game,
    /// re-skin, scan alignment) holds the scene. Active: backdrop (virtual view only), two panels, saved window places.
    /// Everything it hides it puts back. App windows are only touched to place them or reopen saved ones; they stay
    /// open when home space closes.
    /// </summary>
    public sealed class HomeSpaceController : MonoBehaviour
    {
        public const float PollSeconds = 0.2f;
        public const float SaveDelay = 1.5f;
        /// <summary>No window or panel moved for this long counts as "not being dragged".</summary>
        public const float StillSeconds = 0.7f;
        private const float LookupSeconds = 1f;

        private struct Seen
        {
            public Vector3 Position;
            public float Yaw, Width;
        }

        private readonly Dictionary<string, Seen> _tracked = new Dictionary<string, Seen>();
        private readonly HashSet<string> _touched = new HashSet<string>(); // placed or moved since opening
        private readonly HashSet<string> _present = new HashSet<string>();
        private readonly List<string> _gone = new List<string>();
        private readonly List<UnityEngine.Object> _owned = new List<UnityEngine.Object>();
        private readonly SceneHider _hider = new SceneHider();
        private readonly RestoreQueue _restore = new RestoreQueue();

        private string _path;
        private HomeLayout _layout;
        private bool _anchored, _roomApplied, _backdropShown, _dirty, _notificationsDirty, _infoTouched, _notesTouched;
        private RoomPose _anchor;
        private float _dirtyAt, _movedAt, _nextPoll, _nextText, _nextLookup;
        private int _minute = -1, _batteryPercent = -2, _batteryState = -1;
        private bool _hideTextShown, _availableShown, _enabledShown;
        private UiButtonMove _moving;
        private Transform _head;
        private PassthroughController _passthrough;
        private StereoTestContent _content;
        private ScanLoadController _scan;
        private ScanAlignController _align;
        private GameObject _backdrop;
        private Transform _sky, _floor;

        private enum UiButtonMove { None, Info, Notifications }

        public bool IsOn { get; private set; }
        public bool IsActive { get; private set; }
        public bool Failed { get; private set; }
        public HomeLayout Layout { get { return _layout; } }
        public RestoreQueue Restore { get { return _restore; } }
        public InfoPanel Info { get; private set; }
        public NotificationPanel Notes { get; private set; }
        public GameObject Backdrop { get { return _backdrop; } }
        public bool NotificationsWanted { get; private set; }

        /// <summary>Test hooks: whether another feature holds the scene, and the room frame.</summary>
        public Func<bool> Blocker;
        public Func<RoomPose?> RoomSource;
        /// <summary>The loaded scan's root, or null. A test hook too.</summary>
        public Func<GameObject> ScanRoot;

        public static HomeSpaceController Create(string storagePath, Transform head)
        {
            var go = new GameObject("HomeSpace");
            var c = go.AddComponent<HomeSpaceController>();
            c._path = storagePath;
            c._head = head;
            c._layout = new HomeLayout();
            c.NotificationsWanted = true;
            c.Blocker = c.SceneIsTaken;
            c.RoomSource = CurrentRoom;
            c.ScanRoot = () => c._scan != null && c._scan.Scan != null ? c._scan.Scan.Root : null;
            VrNotifications.Changed += c.OnNotifications;
            return c;
        }

        // ---- on and off -----------------------------------------------------------------------------------------
        public void SetOn(bool on)
        {
            if (on == IsOn) return;
            IsOn = on;
            Failed = false;
            if (on)
            {
                _layout = HomeLayout.Load(_path);
                _anchored = false;
                _roomApplied = false;
                _touched.Clear();
                _infoTouched = _notesTouched = false;
                NotificationsWanted = true;
            }
            else
            {
                Deactivate();
                _restore.Clear();
                Save();
            }
        }

        private void Update() { RunUpdate(Time.unscaledTime); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate(float now)
        {
            if (Failed) return;
            try { Step(now); }
            catch (Exception e)
            {
                // Never leave the scene half changed. Only the error's type is logged: no names or text.
                Failed = true;
                Debug.LogWarning("Home space stopped: " + e.GetType().Name);
                Deactivate();
                _restore.Clear();
            }
        }

        private void Step(float now)
        {
            Lookup(now);
            bool want = IsOn && !Blocker();
            if (want && !IsActive) Activate(now);
            else if (!want && IsActive) Deactivate();

            if (now >= _nextPoll)
            {
                _nextPoll = now + PollSeconds;
                TrackWindows(now);
                if (IsActive) RunRestore(now);
            }
            if (IsActive)
            {
                ShowView();
                ShowPanels();
                DragPanel(now);
                ApplyRoom(now);
                if (now >= _nextText || _notificationsDirty)
                {
                    _nextText = now + 1f;
                    RefreshText();
                }
            }
            if (_dirty && now - _dirtyAt >= SaveDelay) Save();
        }

        private void Activate(float now)
        {
            if (!_anchored)
            {
                Vector3 position, forward;
                HeadPose(out position, out forward);
                _anchor = new RoomPose(position, WindowMath.Yaw(forward));
                _anchored = true;
                _tracked.Clear();
                BuildPanels();
                PlacePanels();
                // Windows already open go back to their saved places; the rest of the saved ones are reopened.
                var missing = new List<string>();
                foreach (LayoutItem item in _layout.windows) if (FindView(item.package) == null) missing.Add(item.package);
                var views = Views();
                if (views != null)
                    foreach (AppWindowView v in views) Adopt(v, now);
                _restore.Start(missing, now);
            }
            IsActive = true;
            _nextText = 0f;
            _minute = -1;
            _batteryPercent = -2;
            _notificationsDirty = true;
        }

        private void Deactivate()
        {
            IsActive = false;
            _moving = UiButtonMove.None;
            SetBackdrop(false);
            if (Info != null) { Info.Panel.Hide(); Info.Move.Text = "Move"; }
            if (Notes != null) { Notes.Panel.Hide(); Notes.Move.Text = "Move"; }
        }

        // ---- the view -------------------------------------------------------------------------------------------
        private bool CameraOn { get { return _passthrough != null && _passthrough.IsVisible; } }

        private void ShowView()
        {
            SetBackdrop(!CameraOn);
            if (!_backdropShown) return;
            // Other code shows the test grid again when the camera view changes.
            if (_content != null) _content.SetGridVisible(false);
            Vector3 head, forward;
            HeadPose(out head, out forward);
            _sky.position = head;
            RoomFrame frame = RoomFrame.Current;
            float floorY = frame != null && frame.IsLocked && frame.HasFloor ? frame.FloorY : _anchor.Origin.y - 1.5f;
            _floor.position = new Vector3(_anchor.Origin.x, floorY, _anchor.Origin.z);
        }

        private void SetBackdrop(bool shown)
        {
            if (shown == _backdropShown) return;
            _backdropShown = shown;
            if (shown)
            {
                if (_backdrop == null)
                {
                    _backdrop = HomeSpaceBackdrop.Build(_owned);
                    _backdrop.transform.SetParent(transform, false);
                    _sky = _backdrop.transform.Find("Sky");
                    _floor = _backdrop.transform.Find("Floor");
                }
                _backdrop.SetActive(true);
                _hider.Hide(ScanRoot());
                if (_content != null)
                {
                    _hider.Hide(GameObject.Find("TestCube"), true);
                }
            }
            else
            {
                if (_backdrop != null) _backdrop.SetActive(false);
                _hider.Restore();
                // While a film runs its dark room owns the grid; it restores it itself.
                if (_content != null && !FilmRunning()) _content.SetGridVisible(SceneVisibility.TestGridVisible(CameraOn));
            }
        }

        // ---- panels ---------------------------------------------------------------------------------------------
        private void BuildPanels()
        {
            if (Info != null) return;
            Info = new InfoPanel(HomeSpace.OpenAtStart,
                () => AppWindows.AppWindows.OpenLauncher(),
                () => NotificationsWanted = !NotificationsWanted,
                ResetLayout,
                () => ToggleMove(UiButtonMove.Info),
                v => HomeSpace.OpenAtStart = v,
                BringBack);
            Notes = new NotificationPanel(() => ToggleMove(UiButtonMove.Notifications));
            Info.Panel.transform.SetParent(transform, true);
            Notes.Panel.transform.SetParent(transform, true);
        }

        private void PlacePanels()
        {
            PlacePanel(Info.Panel, _layout.info, HomeSpacePlacement.InfoYaw);
            PlacePanel(Notes.Panel, _layout.notifications, HomeSpacePlacement.NotificationYaw);
        }

        private void PlacePanel(Ui.UiPanel panel, LayoutItem item, float defaultYaw)
        {
            Vector3 position;
            float yaw, pitch;
            if (item.TryResolve(_anchor, RoomSource(), out position, out yaw)) pitch = item.pitch;
            else HomeSpacePlacement.Default(_anchor, defaultYaw, panel.Height * HomeSpacePlacement.Scale, out position, out yaw, out pitch);
            panel.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0f));
        }

        private void ShowPanels()
        {
            // The home menu opens in front of the head: stay out of its way.
            bool menu = HomeMenu.IsOpen;
            Show(Info.Panel, !menu);
            Show(Notes.Panel, !menu && NotificationsWanted);
        }

        private static void Show(Ui.UiPanel panel, bool shown)
        {
            if (panel.IsShown == shown) return;
            if (shown) panel.Show(); else panel.Hide();
        }

        private void ToggleMove(UiButtonMove which)
        {
            _moving = _moving == which ? UiButtonMove.None : which;
            Info.Move.Text = _moving == UiButtonMove.Info ? "Place here" : "Move";
            Notes.Move.Text = _moving == UiButtonMove.Notifications ? "Place here" : "Move";
        }

        private void DragPanel(float now)
        {
            if (_moving == UiButtonMove.None) return;
            bool info = _moving == UiButtonMove.Info;
            Ui.UiPanel panel = info ? Info.Panel : Notes.Panel;
            if (!panel.IsShown) { ToggleMove(_moving); return; }
            Transform grip = (info ? Info.Move : Notes.Move).transform;
            Vector3 head, forward, position;
            float yaw, pitch;
            HeadPose(out head, out forward);
            HomeSpacePlacement.Follow(head, forward, HomeSpacePlacement.Distance, grip.localPosition * HomeSpacePlacement.Scale, out position, out yaw, out pitch);
            panel.transform.SetPositionAndRotation(position, Quaternion.Euler(pitch, yaw, 0f));
            LayoutItem item = info ? _layout.info : _layout.notifications;
            item.Capture(position, yaw, _anchor, RoomSource());
            item.pitch = pitch;
            if (info) _infoTouched = true; else _notesTouched = true;
            _movedAt = now;
            MarkDirty(now);
        }

        private void ResetLayout()
        {
            Vector3 head, forward;
            HeadPose(out head, out forward);
            _anchor = new RoomPose(head, WindowMath.Yaw(forward));
            _moving = UiButtonMove.None;
            Info.Move.Text = Notes.Move.Text = "Move";
            NotificationsWanted = true;
            _layout.info.ForgetPose();
            _layout.notifications.ForgetPose();
            foreach (LayoutItem item in _layout.windows) item.ForgetPose();
            PlacePanels();
            var views = Views();
            if (views != null)
                for (int i = 0; i < views.Count; i++)
                {
                    Vector3 p; Quaternion r;
                    WindowMath.SlotPose(i, head, forward, out p, out r);
                    AppWindows.AppWindows.SetPose(views[i].Id, p, r, WindowMath.Width(WindowMath.DefaultSize));
                    Capture(views[i]);
                }
            MarkDirty(Time.unscaledTime);
        }

        // ---- the windows ----------------------------------------------------------------------------------------
        private static IReadOnlyList<AppWindowView> Views()
        {
            WindowManager m = AppWindows.AppWindows.Manager;
            return m != null ? m.Views : null;
        }

        private static AppWindowView FindView(string package)
        {
            var views = Views();
            if (views != null)
                for (int i = 0; i < views.Count; i++) if (views[i].Package == package) return views[i];
            return null;
        }

        private static Seen Look(AppWindowView v)
        {
            return new Seen { Position = v.transform.position, Yaw = v.transform.eulerAngles.y, Width = v.WindowWidth };
        }

        /// <summary>A window that is open when home space opens, or that was just reopened: put it in its saved place.</summary>
        private void Adopt(AppWindowView v, float now)
        {
            LayoutItem item = _layout.Find(v.Package);
            Vector3 position;
            float yaw;
            if (item != null && item.TryResolve(_anchor, RoomSource(), out position, out yaw))
            {
                AppWindows.AppWindows.SetPose(v.Id, position, Quaternion.Euler(0f, yaw, 0f), item.width > 0f ? item.width : v.WindowWidth);
                // The saved place is kept as it is, even if the window had to be pulled closer to be usable.
                _tracked[v.Package] = Look(v);
            }
            else
            {
                Capture(v);
                MarkDirty(now);
            }
        }

        private void Capture(AppWindowView v)
        {
            LayoutItem item = _layout.GetOrAdd(v.Package);
            item.Capture(v.transform.position, v.transform.eulerAngles.y, _anchor, RoomSource());
            item.width = v.WindowWidth;
            _tracked[v.Package] = Look(v);
        }

        private void TrackWindows(float now)
        {
            WindowManager manager = AppWindows.AppWindows.Manager;
            if (manager == null) return; // never opened, or being torn down: nothing was "closed by the owner"
            var views = manager.Views;
            _present.Clear();
            for (int i = 0; i < views.Count; i++) _present.Add(views[i].Package);

            _gone.Clear();
            foreach (var pair in _tracked) if (!_present.Contains(pair.Key)) _gone.Add(pair.Key);
            if (_gone.Count > 0)
            {
                bool closeAll = views.Count == 0 && (_gone.Count > 1 || LauncherShown());
                foreach (string package in _gone)
                {
                    _tracked.Remove(package);
                    _touched.Remove(package);
                    _layout.Remove(package);
                    _restore.Remove(package);
                }
                if (closeAll) { _layout.windows.Clear(); _restore.Clear(); }
                MarkDirty(now);
            }

            if (!IsActive) return;
            for (int i = 0; i < views.Count; i++)
            {
                AppWindowView v = views[i];
                Seen seen;
                bool known = _tracked.TryGetValue(v.Package, out seen);
                if (known && (seen.Position - v.transform.position).sqrMagnitude < 1e-5f
                          && Mathf.Abs(Mathf.DeltaAngle(seen.Yaw, v.transform.eulerAngles.y)) < 0.5f
                          && Mathf.Abs(seen.Width - v.WindowWidth) < 0.001f) continue;
                Capture(v);
                _touched.Add(v.Package);
                _restore.Remove(v.Package);
                if (known) _movedAt = now;
                MarkDirty(now);
            }
        }

        private static bool LauncherShown()
        {
            WindowManager m = AppWindows.AppWindows.Manager;
            return m != null && m.Launcher != null && m.Launcher.Panel.IsShown;
        }

        /// <summary>When the wall markers are found after opening, everything not moved since goes to its real place, once.</summary>
        private void ApplyRoom(float now)
        {
            if (_roomApplied || _moving != UiButtonMove.None || now - _movedAt < StillSeconds) return;
            RoomPose? room = RoomSource();
            if (!room.HasValue) return;
            _roomApplied = true;
            if (!_infoTouched && _layout.info.hasRoom) PlacePanel(Info.Panel, _layout.info, HomeSpacePlacement.InfoYaw);
            else FillRoom(_layout.info, Info.Panel.transform, room.Value);
            if (!_notesTouched && _layout.notifications.hasRoom) PlacePanel(Notes.Panel, _layout.notifications, HomeSpacePlacement.NotificationYaw);
            else FillRoom(_layout.notifications, Notes.Panel.transform, room.Value);

            var views = Views();
            if (views != null)
                for (int i = 0; i < views.Count; i++)
                {
                    LayoutItem item = _layout.Find(views[i].Package);
                    if (item == null) continue;
                    if (item.hasRoom && !_touched.Contains(item.package)) Adopt(views[i], now);
                    else item.CaptureRoom(views[i].transform.position, views[i].transform.eulerAngles.y, room.Value);
                }
            MarkDirty(now);
        }

        // Only a place the owner chose is worth remembering; a default place stays a default.
        private static void FillRoom(LayoutItem item, Transform t, RoomPose room)
        {
            if (item.IsSet) item.CaptureRoom(t.position, t.eulerAngles.y, room);
        }

        // ---- restoring ------------------------------------------------------------------------------------------
        private static bool ShizukuReady()
        {
            string status = AppWindows.AppWindows.Status;
            if (status == "ready") return true;
            // With windows open the status only counts them. Shizuku is fine unless one of them says otherwise.
            var views = Views();
            if (views == null || views.Count == 0) return false;
            for (int i = 0; i < views.Count; i++)
            {
                WindowSession s = views[i].Session;
                if (s.State != WindowState.Failed) continue;
                string message = s.Message;
                if (message == WindowSession.LostText || message.StartsWith("Cannot open:", StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private RestorePhase CurrentPhase()
        {
            if (_restore.Current == null) return RestorePhase.Missing;
            AppWindowView v = FindView(_restore.Current);
            if (v == null) return RestorePhase.Missing;
            WindowState s = v.Session.State;
            return s == WindowState.Live || s == WindowState.Failed ? RestorePhase.Settled : RestorePhase.Pending;
        }

        private void RunRestore(float now)
        {
            if (_restore.IsActive)
            {
                var views = Views();
                // Opening a fourth window would replace one of the owner's.
                if (views != null && views.Count >= WindowMath.MaxWindows && _restore.Current == null) _restore.Clear();
                else
                {
                    bool hold = HomeMenu.IsOpen || LauncherShown();
                    string package = _restore.Tick(now, ShizukuReady(), hold, CurrentPhase());
                    if (package != null) Reopen(package, now);
                }
            }
            string line = string.Empty;
            if (_restore.IsBlocked)
                line = AppWindows.AppWindows.Status == "needs permission" ? HomeSpaceText.PermissionLine : HomeSpaceText.StartShizukuLine;
            Info.SetLine(line, _restore.IsBlocked);
        }

        private void Reopen(string package, float now)
        {
            // The app list gives windows their names; showing the list once and hiding it loads them. Only when Shizuku
            // is ready, so this can never bring up the permission question.
            WindowManager m = AppWindows.AppWindows.Manager;
            if ((m == null || m.Launcher == null) && AppWindows.AppWindows.Status == "ready")
            {
                AppWindows.AppWindows.OpenLauncher();
                AppWindows.AppWindows.Manager.Launcher.Panel.Hide();
            }
            if (!AppWindows.AppWindows.Open(package)) return;
            AppWindowView v = FindView(package);
            if (v != null) Adopt(v, now);
        }

        private void BringBack()
        {
            // Windows that failed (Shizuku stopped) are closed and tried again; their places stay saved.
            var views = Views();
            if (views != null)
                for (int i = views.Count - 1; i >= 0; i--)
                {
                    AppWindowView v = views[i];
                    if (v.Session.State != WindowState.Failed) continue;
                    _tracked.Remove(v.Package);
                    _restore.Add(v.Package);
                    AppWindows.AppWindows.Manager.Close(v);
                }
            _restore.BringBack(ShizukuReady(), Time.unscaledTime);
        }

        // ---- panel texts ----------------------------------------------------------------------------------------
        private void OnNotifications() { _notificationsDirty = true; }

        private void RefreshText()
        {
            DateTime now = DateTime.Now;
            if (now.Minute != _minute)
            {
                _minute = now.Minute;
                Info.Clock = HomeSpaceText.Clock(now);
                Info.Date = HomeSpaceText.Date(now);
            }
            float level = SystemInfo.batteryLevel;
            BatteryStatus status = SystemInfo.batteryStatus;
            int percent = level < 0f ? -1 : Mathf.RoundToInt(level * 100f);
            if (percent != _batteryPercent || (int)status != _batteryState)
            {
                _batteryPercent = percent;
                _batteryState = (int)status;
                Info.Battery = HomeSpaceText.Battery(level, status);
            }
            bool hide = VrNotifications.HideText, enabled = VrNotifications.Enabled, available = VrNotifications.IsAvailable;
            if (!_notificationsDirty && hide == _hideTextShown && available == _availableShown && enabled == _enabledShown) return;
            _notificationsDirty = false;
            _hideTextShown = hide;
            _availableShown = available;
            _enabledShown = enabled;
            Notes.Show(HomeSpaceText.Rows(VrNotifications.History, hide, NotificationPanel.Rows, TimeZoneInfo.Local),
                HomeSpaceText.Problem(NotificationBridge.Supported, enabled, available));
        }

        // ---- the rest of the app --------------------------------------------------------------------------------
        private static bool FilmRunning()
        {
            return CinemaController.Instance != null && CinemaController.Instance.DarkRoomActive;
        }

        private bool SceneIsTaken()
        {
            return FilmRunning() || PcVrMode.IsOn || RoomReskin.IsOn || (_align != null && _align.IsAligning);
        }

        private static RoomPose? CurrentRoom()
        {
            RoomFrame frame = RoomFrame.Current;
            if (frame == null || !frame.IsLocked) return null;
            return frame.Pose;
        }

        private void Lookup(float now)
        {
            if (now < _nextLookup) return;
            _nextLookup = now + LookupSeconds;
            if (_head == null)
            {
                var rig = FindFirstObjectByType<StereoRig>();
                if (rig != null) _head = rig.transform;
            }
            if (_passthrough == null) _passthrough = FindFirstObjectByType<PassthroughController>();
            if (_content == null) _content = FindFirstObjectByType<StereoTestContent>();
            if (_scan == null) _scan = FindFirstObjectByType<ScanLoadController>();
            if (_align == null) _align = FindFirstObjectByType<ScanAlignController>();
            // A scan can finish loading (or be replaced) while the backdrop is already up.
            if (_backdropShown) _hider.Hide(ScanRoot());
        }

        private void HeadPose(out Vector3 position, out Vector3 forward)
        {
            Transform head = _head != null ? _head : Camera.main != null ? Camera.main.transform : null;
            position = head != null ? head.position : Vector3.zero;
            forward = head != null ? head.forward : Vector3.forward;
        }

        // ---- saving ---------------------------------------------------------------------------------------------
        private void MarkDirty(float now)
        {
            if (!_dirty) _dirtyAt = now;
            _dirty = true;
        }

        public void Save()
        {
            if (!_dirty || _layout == null || string.IsNullOrEmpty(_path)) return;
            _dirty = false;
            _layout.Save(_path);
        }

        private void OnApplicationPause(bool paused)
        {
            if (!paused) return;
            _moving = UiButtonMove.None;
            if (Info != null) Info.Move.Text = Notes.Move.Text = "Move";
            Save();
        }

        private void OnApplicationQuit() { Save(); }

        private void OnDestroy() { Teardown(); }

        /// <summary>Restores the scene, saves and removes what it made. Safe to call twice (tests call it).</summary>
        public void Teardown()
        {
            VrNotifications.Changed -= OnNotifications;
            Save();
            Deactivate();
            foreach (var o in _owned) if (o != null) Kill(o);
            _owned.Clear();
        }

        private static void Kill(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
