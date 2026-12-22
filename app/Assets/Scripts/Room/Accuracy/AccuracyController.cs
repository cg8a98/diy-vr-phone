using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace DiyVr.Room
{
    /// <summary>
    /// Milestone 3, ticket 3.4: the scan accuracy check, opened from the home menu tile "Scan accuracy check".
    /// Three tabs: A = is the scan the right size (two points + tape), B = does the scan sit where the walls are
    /// (two walls + floor, optional correction with undo), C = the last five app starts.
    /// While the panel is closed it does nothing and uses no buttons. While open: controller A or a pinch (when the gaze is not on
    /// a button) picks a point or starts a measurement, B closes the panel. Measurements are private room data: they are only
    /// saved in the app's private folder and never written to the log.
    /// </summary>
    [DefaultExecutionOrder(60)]
    public sealed class AccuracyController : MonoBehaviour
    {
        public const float PanelWidth = 2.0f;
        public const float MeasureSeconds = 2f;
        private const float RefreshSeconds = 0.25f;
        private const float MessageSeconds = 5f;
        private const float SampleSpacing = 0.4f;

        public static AccuracyController Instance { get; private set; }
        public static bool IsOpen { get { return Instance != null && Instance._open; } }
        public static string Status { get { return Instance == null ? "n/a" : Instance._open ? "Open" : "Closed"; } }
        public static void Toggle() { if (Instance != null) { if (Instance._open) Instance.Close(); else Instance.Open(); } }

        public enum Tab { Size = 0, Position = 1, Starts = 2 }

        private readonly SizeCheckLogic _size = new SizeCheckLogic();
        private readonly GazeAverager _averager = new GazeAverager();
        private readonly SurfaceAccumulator _acc = new SurfaceAccumulator();
        private readonly SurfaceResult[] _res = new SurfaceResult[3];
        private readonly CorrectionHistory _history = new CorrectionHistory();
        private readonly List<AccuracyLog.Line> _lines = new List<AccuracyLog.Line>();
        private readonly Vector3[] _pts = new Vector3[DepthTap.Cols * DepthTap.Rows];
        private readonly float[] _offsets = new float[9];
        private readonly List<SurfaceResult> _solveList = new List<SurfaceResult>(3);

        private UiPanel _pa, _pb, _pc;
        private UiLabel _aStatus, _aSummary, _bStep, _bProgress, _bResult, _bNote, _bMessage, _cSummary;
        private readonly UiLabel[] _aPairs = new UiLabel[SizeCheckLogic.MaxPairs];
        private readonly UiLabel[] _cLines = new UiLabel[AccuracyLog.ShownStarts];
        private UiSlider _aSlider;
        private readonly GameObject[] _markers = new GameObject[2];

        private bool _open;
        private Tab _tab;
        private GazePointer _gaze;
        private ScanAlignController _align;
        private ScanLoadController _loader;
        private ARPlaneManager _planes;
        private float _nextLookup, _nextRefresh, _messageUntil, _nextFloorTick;
        private string _message = string.Empty;
        private readonly ShortPinch _pinch = new ShortPinch();
        private Vector3 _placePos, _placeFwd;
        private AccuracyLog _log;
        private string _logPath;
        private long _sessionId;

        // Check B state
        private int _step;
        private bool _measuring;
        private float _measureStart;
        private int _lastDepthVersion;
        private int _rejected;
        private OffsetSolution _solution;
        private bool _floorFromPlane;
        private string _bLine = string.Empty;
        private readonly AlignTarget _target = new AlignTarget();

        public UiPanel SizePanel { get { return _pa; } }
        public UiPanel PositionPanel { get { return _pb; } }
        public UiPanel StartsPanel { get { return _pc; } }
        public SizeCheckLogic Size { get { return _size; } }
        public OffsetSolution Solution { get { return _solution; } }
        public Tab CurrentTab { get { return _tab; } }

        private void Awake()
        {
            Instance = this;
            _sessionId = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        private void Start()
        {
            // Only once the tool has been used before: remember that the app was started.
            string path = LogPath();
            if (File.Exists(path)) Log().RegisterStart(Today());
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
            DestroyAll();
        }

        /// <summary>Test hook: use this file and this app-start id instead of the phone's.</summary>
        public void Init(string logPath, long sessionId)
        {
            _logPath = logPath;
            _sessionId = sessionId;
            _log = null;
        }

        private string LogPath()
        {
            if (_logPath == null) _logPath = Path.Combine(Application.persistentDataPath, AccuracyLog.FileName);
            return _logPath;
        }

        private AccuracyLog Log()
        {
            if (_log == null) _log = new AccuracyLog(LogPath(), _sessionId);
            return _log;
        }

        private static string Today() { return DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); }

        // ---------------- building ----------------

        /// <summary>Builds the three panels (once, hidden). Public so an EditMode test can run it.</summary>
        public void Build()
        {
            if (_pa != null) return;
            BuildSize();
            BuildPosition();
            BuildStarts();
            _pa.Hide(); _pb.Hide(); _pc.Hide();
        }

        private void AddTabs(UiPanel p)
        {
            p.AddButton("Size", () => ShowTab(Tab.Size), 4, 0);
            p.AddButton("Position", () => ShowTab(Tab.Position), 4, 1);
            p.AddButton("5 starts", () => ShowTab(Tab.Starts), 4, 2);
            p.AddButton("Close", Close, 4, 3);
            p.Finish();
        }

        private void BuildSize()
        {
            _pa = UiPanel.Create("Scan size check", PanelWidth);
            _pa.AddTitle("Scan size check");
            _pa.AddLabel("Pick large, clear edges, at least 1.5 m apart", true);
            _aStatus = _pa.AddLabel(string.Empty);
            _pa.AddButton("New pair", SizeNew, 3, 0);
            _pa.AddButton("Save pair", SizeSave, 3, 1);
            _pa.AddButton("Clear all", SizeClear, 3, 2);
            _aSlider = _pa.AddSlider("Tape-scan cm", -50f, 50f, 0.1f, 0f, v => { _size.SetTapeOffset(v * 0.01f); Dirty(); });
            _pa.AddButton("-1 cm", () => Tape(-0.01f), 4, 0);
            _pa.AddButton("+1 cm", () => Tape(0.01f), 4, 1);
            _pa.AddButton("-1 mm", () => Tape(-0.001f), 4, 2);
            _pa.AddButton("+1 mm", () => Tape(0.001f), 4, 3);
            for (int i = 0; i < _aPairs.Length; i++) _aPairs[i] = _pa.AddLabel(string.Empty, true);
            _aSummary = _pa.AddLabel(string.Empty, true);
            AddTabs(_pa);
        }

        private void BuildPosition()
        {
            _pb = UiPanel.Create("Scan position check", PanelWidth);
            _pb.AddTitle("Scan position check");
            _pb.AddLabel("Stand still 1 to 2 m away, look at a big bare surface", true);
            _pb.AddLabel("ARCore planes and depth carry 1 to 2 cm of error", true);
            _bStep = _pb.AddLabel(string.Empty);
            _bProgress = _pb.AddLabel(string.Empty, true);
            _pb.AddButton("Redo step", RedoStep, 3, 0);
            _pb.AddButton("Compute now", ComputeNow, 3, 1);
            _pb.AddButton("Start over", StartOver, 3, 2);
            _bResult = _pb.AddLabel(string.Empty);
            _bNote = _pb.AddLabel(string.Empty, true);
            _pb.AddButton("Apply this correction", ApplyCorrection, 2, 0);
            _pb.AddButton("Undo", UndoCorrection, 2, 1);
            _bMessage = _pb.AddLabel(string.Empty, true);
            AddTabs(_pb);
        }

        private void BuildStarts()
        {
            _pc = UiPanel.Create("Five starts check", PanelWidth);
            _pc.AddTitle("Last 5 app starts");
            _pc.AddLabel("Green = within 3 cm and 1 degree", true);
            for (int i = 0; i < _cLines.Length; i++) _cLines[i] = _pc.AddLabel(string.Empty);
            _cSummary = _pc.AddLabel(string.Empty);
            _pc.AddLabel("Run the Position check once per app start", true);
            AddTabs(_pc);
        }

        private void DestroyAll()
        {
            for (int i = 0; i < _markers.Length; i++)
                if (_markers[i] != null) DestroyObj(_markers[i]);
            if (_pa != null) DestroyObj(_pa.gameObject);
            if (_pb != null) DestroyObj(_pb.gameObject);
            if (_pc != null) DestroyObj(_pc.gameObject);
            _pa = _pb = _pc = null;
        }

        private static void DestroyObj(UnityEngine.Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>Removes everything this controller made. OnDestroy does not run in EditMode, so tests call it.</summary>
        public void Teardown()
        {
            if (_open) Close();
            DestroyAll();
        }

        // ---------------- open / close ----------------

        public void Open()
        {
            Build();
            if (_open) return;
            _open = true;
            Lookup(true);
            Log().RegisterStart(Today());
            Transform h = Head();
            if (h != null) { _placePos = h.position; _placeFwd = h.forward; }
            else { _placePos = Vector3.zero; _placeFwd = Vector3.forward; }
            _size.Begin();
            _averager.Clear();
            _pinch.Spend(); // the pinch that may have opened the menu tile is not a pick
            ActionClaim.Claim(this);
            ShowTab(_tab);
            Dirty();
        }

        public void Close()
        {
            if (!_open) return;
            _open = false;
            ActionClaim.Release(this);
            _measuring = false;
            if (_pa != null) { _pa.Hide(); _pb.Hide(); _pc.Hide(); }
            for (int i = 0; i < _markers.Length; i++) if (_markers[i] != null) _markers[i].SetActive(false);
        }

        public void ShowTab(Tab tab)
        {
            Build();
            _tab = tab;
            _measuring = false;
            UiPanel p = tab == Tab.Size ? _pa : tab == Tab.Position ? _pb : _pc;
            _pa.Hide(); _pb.Hide(); _pc.Hide();
            if (_open)
            {
                p.Show();
                p.PlaceInFront(_placePos, _placeFwd);
            }
            Dirty();
        }

        private Transform Head()
        {
            if (_gaze != null) return _gaze.transform;
            return Camera.main != null ? Camera.main.transform : null;
        }

        private void Lookup(bool force)
        {
            if (!force && Time.unscaledTime < _nextLookup) return;
            _nextLookup = Time.unscaledTime + 1f;
            if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
            if (_align == null) _align = FindFirstObjectByType<ScanAlignController>();
            if (_loader == null) _loader = FindFirstObjectByType<ScanLoadController>();
            if (_planes == null) _planes = FindFirstObjectByType<ARPlaneManager>();
        }

        // ---------------- per frame ----------------

        private void Update()
        {
            if (!_open) return;
            RunUpdate(Time.unscaledTime, Gamepad.current);
        }

        /// <summary>One frame (what Update does while open). Public so a test can drive it.</summary>
        public void RunUpdate(float now, Gamepad pad)
        {
            Lookup(false);
            // Behind the home menu (or the keyboard, an app window...) A, B and the pinch are not ours.
            bool taken = ControllerModal.IsOpen || HomeMenu.IsOpen;
            bool padFree = pad != null && !taken;
            if (padFree && pad.buttonEast.wasPressedThisFrame) { Close(); return; }

            bool pick = false;
            if (padFree && pad.buttonSouth.wasPressedThisFrame && !UiInput.GazeOnUi) pick = true;
            bool pinch = UiInput.Instance != null && UiInput.Instance.PinchHeld;
            // A short pinch picks when let go; holding it opens the home menu.
            if (_pinch.Update(pinch, taken || UiInput.GazeOnUi, Time.unscaledDeltaTime)) pick = true;

            if (_tab == Tab.Size) TickSize(now, pick);
            else if (_tab == Tab.Position) TickPosition(now, pick);

            if (now >= _nextRefresh) { _nextRefresh = now + RefreshSeconds; RefreshTexts(now); }
        }

        private void Dirty() { _nextRefresh = 0f; }

        private void Say(string text)
        {
            _message = text ?? string.Empty;
            _messageUntil = Time.unscaledTime + MessageSeconds;
            Dirty();
        }

        // ---------------- check A ----------------

        private bool GazeHit(out RaycastHit hit)
        {
            hit = default(RaycastHit);
            Transform h = Head();
            if (h == null || !RoomBoundary.CollidersReady) return false;
            return RoomBoundary.Raycast(new Ray(h.position, h.forward), out hit, 15f);
        }

        private void TickSize(float now, bool pick)
        {
            RaycastHit hit;
            if (GazeHit(out hit)) _averager.Add(now, hit.point);
            if (!pick) return;
            if (!RoomBoundary.CollidersReady) { Say("Load a scan first (home menu: Choose scan file)."); return; }
            Vector3 p;
            if (!_averager.TryAverage(now, out p)) { Say("Hold your gaze steady on the point for half a second, then press."); return; }
            if (_size.Phase == SizePhase.Adjust) { SetMarker(0, false, p); SetMarker(1, false, p); }
            string refusal = _size.SetPoint(p);
            if (refusal != null) { Say(refusal); return; }
            if (_size.Phase == SizePhase.NeedSecond) SetMarker(0, true, p);
            else if (_size.Phase == SizePhase.Adjust) { SetMarker(1, true, p); SyncSlider(); }
            _averager.Clear();
            Dirty();
        }

        private void SetMarker(int i, bool on, Vector3 p)
        {
            if (_markers[i] == null)
            {
                if (!on) return;
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "Accuracy marker " + (i + 1);
                var col = go.GetComponent<Collider>();
                if (col != null) DestroyObj(col);
                go.transform.localScale = Vector3.one * 0.03f;
                Shader s = Shader.Find("Sprites/Default");
                var mat = new Material(s != null ? s : Shader.Find("Unlit/Color")) { name = "AccuracyMarker" };
                mat.color = i == 0 ? new Color(1f, 0.85f, 0.1f, 1f) : new Color(0.2f, 0.9f, 1f, 1f);
                var mr = go.GetComponent<MeshRenderer>();
                if (mr != null) mr.sharedMaterial = mat;
                _markers[i] = go;
            }
            _markers[i].SetActive(on);
            if (on) _markers[i].transform.position = p;
        }

        private void SyncSlider()
        {
            if (_aSlider != null) _aSlider.Value = _size.TapeOffset * 100f;
        }

        private void SizeNew()
        {
            _size.Begin();
            SetMarker(0, false, Vector3.zero); SetMarker(1, false, Vector3.zero);
            SyncSlider();
            Dirty();
        }

        private void SizeSave()
        {
            if (_size.Pairs.Count >= SizeCheckLogic.MaxPairs) { Say("Five pairs saved. Press Clear all to start again."); return; }
            if (!_size.Save()) { Say("Pick two points first."); return; }
            SetMarker(0, false, Vector3.zero); SetMarker(1, false, Vector3.zero);
            SyncSlider();
            Dirty();
        }

        private void SizeClear()
        {
            _size.ClearPairs();
            SetMarker(0, false, Vector3.zero); SetMarker(1, false, Vector3.zero);
            SyncSlider();
            Dirty();
        }

        private void Tape(float delta)
        {
            if (_size.Phase != SizePhase.Adjust) { Say("Pick two points first."); return; }
            _size.AdjustTape(delta);
            SyncSlider();
            Dirty();
        }

        // ---------------- check B ----------------

        private static readonly string[] StepNames =
        {
            "1: look straight at a wall",
            "2: look at another wall, at an angle",
            "3: look at the floor",
        };

        private bool ScanReady()
        {
            return RoomBoundary.CollidersReady && _align != null && _align.ScanRoot != null;
        }

        private void TickPosition(float now, bool pick)
        {
            if (!_measuring)
            {
                if (pick && _step < 3) BeginMeasure(now);
                return;
            }
            float elapsed = now - _measureStart;
            bool floor = _step == 2;
            if (floor)
            {
                if (now >= _nextFloorTick) { _nextFloorTick = now + 0.1f; SampleFloor(); }
            }
            else if (DepthTap.Version != _lastDepthVersion)
            {
                _lastDepthVersion = DepthTap.Version;
                SampleWall();
            }
            if (elapsed >= MeasureSeconds) FinishMeasure();
        }

        private void BeginMeasure(float now)
        {
            if (!ScanReady()) { Say("Load a scan first (home menu: Choose scan file)."); return; }
            _acc.Reset();
            _rejected = 0;
            _measuring = true;
            _measureStart = now;
            _lastDepthVersion = DepthTap.Version;
            _solution = null;
            Dirty();
        }

        private void SampleWall()
        {
            int n = DepthPoints.Build(DepthTap.Grid, DepthTap.HasConfidence ? DepthTap.Confidence : null, DepthTap.Cols, DepthTap.Rows,
                DepthTap.Model, DepthTap.CameraPosition, DepthTap.CameraRotation, _pts);
            Vector3 nrm, p;
            if (!PlaneFit.FindSurface(_pts, n, SurfaceKind.Wall, out nrm, out p)) { _rejected++; return; }
            Vector3 cam = DepthTap.CameraPosition;
            Vector3 fwd = DepthTap.CameraRotation * Vector3.forward;
            if (Vector3.Dot(nrm, cam - p) < 0f) nrm = -nrm;
            float dist = Vector3.Dot(nrm, cam - p);
            float facing = -Vector3.Dot(nrm, fwd);
            if (dist < 0.5f || dist > 3f || facing < 0.2f) { _rejected++; return; }
            if (_step == 0 && facing < 0.87f) { _rejected++; return; } // "straight on" = within about 30 degrees
            Vector3 pc = cam + fwd * (dist / facing);
            AddScanSample(nrm, pc);
        }

        private void SampleFloor()
        {
            Transform h = Head();
            if (h == null) return;
            Vector3 fwd = h.forward;
            Vector3 nrm, pc;
            if (fwd.y < -0.3f && TryArFloor(h.position, fwd, out pc))
            {
                _floorFromPlane = true;
                AddScanSample(Vector3.up, pc);
                return;
            }
            if (DepthTap.Version == _lastDepthVersion) return;
            _lastDepthVersion = DepthTap.Version;
            int n = DepthPoints.Build(DepthTap.Grid, DepthTap.HasConfidence ? DepthTap.Confidence : null, DepthTap.Cols, DepthTap.Rows,
                DepthTap.Model, DepthTap.CameraPosition, DepthTap.CameraRotation, _pts);
            Vector3 p;
            if (!PlaneFit.FindSurface(_pts, n, SurfaceKind.Floor, out nrm, out p)) { _rejected++; return; }
            Vector3 cam = DepthTap.CameraPosition;
            if (nrm.y < 0f) nrm = -nrm;
            Vector3 f = DepthTap.CameraRotation * Vector3.forward;
            if (cam.y - p.y < 0.8f || f.y > -0.3f) { _rejected++; return; }
            _floorFromPlane = false;
            float t = (p.y - cam.y) / f.y;
            AddScanSample(nrm, cam + f * t);
        }

        // The lowest big horizontal ARCore plane at least 0.8 m below the head, where the gaze meets it.
        private bool TryArFloor(Vector3 head, Vector3 fwd, out Vector3 hitPoint)
        {
            hitPoint = Vector3.zero;
            if (_planes == null) return false;
            bool found = false;
            float lowest = float.MaxValue;
            foreach (ARPlane plane in _planes.trackables)
            {
                if (plane.alignment != PlaneAlignment.HorizontalUp) continue;
                if (plane.trackingState != TrackingState.Tracking || plane.subsumedBy != null) continue;
                if (plane.size.x * plane.size.y < 0.5f) continue;
                float y = plane.transform.position.y;
                if (head.y - y < 0.8f || y >= lowest) continue;
                lowest = y;
                found = true;
            }
            if (!found) return false;
            hitPoint = head + fwd * ((lowest - head.y) / fwd.y);
            return true;
        }

        // Casts nine rays at the scan from 40 cm in front of the real plane and compares.
        private void AddScanSample(Vector3 nrm, Vector3 pc)
        {
            Vector3 u = Vector3.Cross(nrm, Mathf.Abs(nrm.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(nrm, u);
            int k = 0;
            Vector3 normals = Vector3.zero;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    Vector3 pj = pc + u * (a * SampleSpacing) + v * (b * SampleSpacing);
                    RaycastHit hit;
                    if (!RoomBoundary.Raycast(new Ray(pj + nrm * 0.4f, -nrm), out hit, 0.8f)) continue;
                    if (Vector3.Dot(hit.normal, nrm) < 0.9f) continue; // a different kind of surface (furniture, door)
                    _offsets[k++] = Vector3.Dot(hit.point - pj, nrm);
                    normals += hit.normal;
                }
            if (k < 4) { _rejected++; return; }
            Array.Sort(_offsets, 0, k);
            float med = (k & 1) == 1 ? _offsets[k / 2] : 0.5f * (_offsets[k / 2 - 1] + _offsets[k / 2]);
            _acc.Add(new SurfaceSample { RealNormal = nrm, RealPoint = pc, ScanOffset = med, ScanNormal = normals.normalized });
        }

        private void FinishMeasure()
        {
            _measuring = false;
            SurfaceKind kind = _step == 2 ? SurfaceKind.Floor : SurfaceKind.Wall;
            SurfaceResult r;
            if (!_acc.TryFinish(kind, out r))
            {
                Say(_acc.Count == 0 && !DepthRunning()
                    ? "No depth data. Turn on Depth warnings in the home menu."
                    : "Not enough good readings. Move 1 to 2 m from a bare surface and try again.");
                return;
            }
            if (_step == 1 && _res[0] != null)
            {
                float flat = Vector3.Dot(Flat(_res[0].Normal), Flat(r.Normal));
                if (flat > 0.9f) { Say("That looks like the same wall. Look at another wall."); return; }
            }
            _res[_step] = r;
            _step++;
            Say("Step done.");
            if (_step >= 3) ComputeNow();
            Dirty();
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude < 1e-6f ? v : v.normalized; }
        private static bool DepthRunning() { return DepthTap.Version > 0; }

        private void RedoStep()
        {
            if (_step > 0 && !_measuring) { _step--; _res[_step] = null; }
            _measuring = false;
            _solution = null;
            Dirty();
        }

        private void StartOver()
        {
            _measuring = false;
            _step = 0;
            for (int i = 0; i < _res.Length; i++) _res[i] = null;
            _solution = null;
            Dirty();
        }

        private void ComputeNow()
        {
            _measuring = false;
            _solveList.Clear();
            for (int i = 0; i < _res.Length; i++) if (_res[i] != null) _solveList.Add(_res[i]);
            if (_solveList.Count == 0) { Say("Measure at least one surface first."); return; }
            _solution = OffsetSolver.Solve(_solveList);
            if (_solution.IsComplete)
            {
                Vector3 err = Correction.ScanError(_solution);
                Log().Record(ScanKey(), Today(), err, Correction.ScanTurnError(_solution));
            }
            Dirty();
        }

        private string ScanKey()
        {
            LoadedScan scan = _loader != null ? _loader.Scan : null;
            return ScanAlignStore.SafeKey(scan != null ? scan.Name : null);
        }

        private void ApplyCorrection()
        {
            if (_solution == null) { SayB("Measure first."); return; }
            _target.Align = _align;
            string error = _history.Apply(_target, _solution);
            if (error != null) { SayB(error); return; }
            _solution = null;
            StartOver();
            SayB("Applied and saved. Press Undo to take it back, or measure again.");
        }

        private void UndoCorrection()
        {
            _target.Align = _align;
            string error = _history.Undo(_target);
            SayB(error ?? "Undone: the scan is back where it was.");
        }

        private string _bSay = string.Empty;
        private float _bSayUntil;
        private void SayB(string text) { _bSay = text; _bSayUntil = Time.unscaledTime + 8f; Dirty(); }

        // ---------------- texts ----------------

        private static string C(float v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }

        private void RefreshTexts(float now)
        {
            bool msg = now < _messageUntil && _message.Length > 0;
            if (_tab == Tab.Size) RefreshSize(msg);
            else if (_tab == Tab.Position) RefreshPosition(now, msg);
            else RefreshStarts();
        }

        private void RefreshSize(bool msg)
        {
            string status;
            if (msg) status = _message;
            else if (!RoomBoundary.CollidersReady) status = "Load a scan first (home menu: Choose scan file)";
            else if (_size.Phase == SizePhase.NeedFirst) status = "Look at point 1 and press A or pinch";
            else if (_size.Phase == SizePhase.NeedSecond) status = "Point 1 set. Look at point 2, press A or pinch";
            else status = SizeCheckLogic.PairText(new SizeCheckLogic.Pair { Scan = _size.ScanMeters, Tape = _size.TapeMeters });
            _aStatus.Text = status;
            for (int i = 0; i < _aPairs.Length; i++)
            {
                if (i < _size.Pairs.Count)
                {
                    SizeCheckLogic.Pair p = _size.Pairs[i];
                    _aPairs[i].Text = (i + 1) + ". " + SizeCheckLogic.PairText(p);
                    _aPairs[i].Color = p.Passes ? UiTheme.OnColor : UiTheme.TextColor;
                }
                else _aPairs[i].Text = string.Empty;
            }
            _aSummary.Text = _size.SummaryText();
        }

        private void RefreshPosition(float now, bool msg)
        {
            if (_step >= 3 && !_measuring) _bStep.Text = "All three surfaces measured";
            else _bStep.Text = "Step " + StepNames[Mathf.Min(_step, 2)];
            string progress;
            if (_measuring)
            {
                float left = Mathf.Max(0f, MeasureSeconds - (now - _measureStart));
                progress = "Measuring, keep still: " + C(left, "0.0") + " s  (" + _acc.Count + " readings)";
            }
            else if (msg) progress = _message;
            else if (!ScanReady()) progress = "Load a scan first (home menu: Choose scan file)";
            else if (RoomFrame.Current == null || !RoomFrame.Current.IsLocked) progress = "Tip: look at both wall markers so the room frame locks";
            else progress = _step < 3 ? "Press A or pinch to measure" : "Press Start over to measure again";
            _bProgress.Text = progress;

            if (_solution != null)
            {
                _bResult.Text = Correction.Describe(_solution);
                string note = Correction.MissingText(_solution);
                if (note.Length == 0 && _solution.HasTurn && _solution.TurnSpread > 2f) note = "Walls disagree on the turn by " + C(_solution.TurnSpread, "0.0") + " degrees";
                if (note.Length == 0) note = _floorFromPlane ? "Floor from an ARCore plane" : "Floor from the depth image";
                _bNote.Text = note;
            }
            else
            {
                _bResult.Text = "No result yet";
                _bNote.Text = string.Empty;
            }
            _bMessage.Text = now < _bSayUntil ? _bSay : (_history.CanUndo ? "A correction was applied: Undo is possible" : string.Empty);
        }

        private void RefreshStarts()
        {
            Log().LastStarts(ScanKey(), _lines);
            for (int i = 0; i < _cLines.Length; i++)
            {
                if (i < _lines.Count)
                {
                    AccuracyLog.Line l = _lines[i];
                    _cLines[i].Text = AccuracyLog.LineText(i + 1, l);
                    _cLines[i].Color = !l.HasResult ? UiTheme.TextDim : l.Passed ? UiTheme.OnColor : new Color(1f, 0.4f, 0.35f, 1f);
                }
                else _cLines[i].Text = string.Empty;
            }
            _cSummary.Text = AccuracyLog.SummaryText(_lines);
        }

        // ---------------- adapter to the align code ----------------

        private sealed class AlignTarget : IScanPoseTarget
        {
            public ScanAlignController Align;

            public bool Available
            {
                get
                {
                    RoomFrame f = RoomFrame.Current;
                    return Align != null && Align.ScanRoot != null && !Align.IsAligning && f != null && f.IsLocked;
                }
            }
            public ScanPose World { get { return Align.WorldPose; } }
            public ScanPose ToRoom(ScanPose world) { return ScanAlignMath.WorldToRoom(RoomFrame.Current.Pose, world); }
            public bool HasSaved { get { return Align.HasSaved; } }
            public ScanPose Saved { get { return Align.SavedPose; } }
            public bool SetSaved(ScanPose inRoom) { return Align.SetSavedPose(inRoom); }
        }
    }
}
