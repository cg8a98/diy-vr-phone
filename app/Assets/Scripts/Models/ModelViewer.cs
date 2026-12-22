using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using DiyVr.Core;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Power;
using DiyVr.Ui;
using GLTFast;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace DiyVr.Models
{
    /// <summary>Shows one of the owner's parts at true size, with its panels. Made by <see cref="Models"/>.</summary>
    public sealed class ModelViewer : MonoBehaviour, IKeepsHomeMenuReachable
    {
        private const string BusyKey = "models";
        /// <summary>The panel stands this far left of the part, so the part never hides its buttons.</summary>
        public const float PanelYawOffset = -38f;
        private const float MoveSpeed = 1f;

        public LibraryPanel Library { get; private set; }
        public PartPanel Part { get; private set; }
        public LoadedModel Model { get; private set; }
        /// <summary>The part's place: the middle of its underside, turned about vertical.</summary>
        public Transform Root { get; private set; }
        public bool PanelOpen { get; private set; }
        public bool Loading { get { return _read != null || _build != null; } }
        public bool Hidden { get; private set; }
        public int Unit { get; private set; }
        public int Ratio { get; private set; }
        public int TipSteps { get; private set; }
        public bool RulerOn { get; private set; }
        public bool Moving { get; private set; }

        /// <summary>Test hooks.</summary>
        public Func<Transform> Head;
        public Func<bool> Blocked = () => PcVr.PcVrMode.IsOn || global::DiyVr.BigScreen.BigScreen.IsOn ||
                                          Movies.Cinema.SessionActive || PcPicture.Shown;
        public IDeferAgent DeferAgent;
        public Func<byte[], Task<LoadedModel>> BuildGlb;

        private ModelStore _store;
        private IModelPicker _picker;
        private List<ModelEntry> _entries = new List<ModelEntry>();
        private int _selected = -1, _deleteArmed = -1, _colour;
        private bool _seeThrough, _picking, _showLibrary = true, _destroyed;
        private Task<Read> _read;
        private Task<LoadedModel> _build;
        private string _loadingName, _loadingPath, _name, _path, _message = string.Empty;
        private GameObject _ruler;
        private TextMesh _scaleTag;
        private readonly List<UnityEngine.Object> _rulerOwned = new List<UnityEngine.Object>();
        private Vector3 _panelHead, _panelForward = Vector3.forward;
        private float _moveDistance, _moveYaw, _movePitch, _moveTurn;
        private bool _wasHeld;
        private ARPlaneManager _planes;
        private GazePointer _gaze;

        private sealed class Read
        {
            public byte[] Glb;
            public StlResult Stl;
            public string Error;
        }

        public static ModelViewer Create(ModelStore store, IModelPicker picker)
        {
            var go = new GameObject("ModelViewer");
            var v = go.AddComponent<ModelViewer>();
            v._store = store;
            v._picker = picker;
            v.Ratio = ModelUnits.RealSize;
            v.Root = new GameObject("ModelRoot").transform;
            v.Root.SetParent(go.transform, false);
            return v;
        }

        public string Status
        {
            get
            {
                if (_picking) return "Choosing a file";
                if (Loading) return "Loading";
                if (Model == null) return "None open";
                if (Hidden) return "Paused";
                return Ratio == ModelUnits.RealSize ? "Part at real size" : "Part at " + ModelUnits.RatioLabels[Ratio];
            }
        }

        public string Message { get { return _message; } }

        // ---- panels ---------------------------------------------------------------------------------------------
        public void Open()
        {
            Build();
            PanelOpen = true;
            _showLibrary = Model == null;
            AnchorPanels();
            RefreshList();
            Refresh();
        }

        public void ClosePanel()
        {
            PanelOpen = false;
            _deleteArmed = -1;
            Refresh();
        }

        private void Build()
        {
            if (Library != null) return;
            Library = new LibraryPanel(Pick, Select, Bind, OpenSelected, DeleteSelected, ClosePanel);
            Part = new PartPanel(SetUnit, SetRatio, Turn, Tip, OnSurface, ResetPose, NextColour, ToggleSeeThrough, ToggleRuler,
                ShowLibrary, Remove, ClosePanel);
            Library.Panel.transform.SetParent(transform, true);
            Part.Panel.transform.SetParent(transform, true);
            Library.Panel.Hide();
            Part.Panel.Hide();
        }

        private void ShowLibrary()
        {
            _showLibrary = true;
            _deleteArmed = -1;
            RefreshList();
            Refresh();
        }

        private void AnchorPanels()
        {
            HeadPose(out _panelHead, out _panelForward);
            PlacePanels();
        }

        private void PlacePanels()
        {
            if (Library == null) return;
            Vector3 forward = Model == null && !Loading
                ? _panelForward
                : Quaternion.Euler(0f, PanelYawOffset, 0f) * UiPlacement.FlatForward(_panelForward);
            Library.Panel.PlaceInFront(_panelHead, forward);
            Part.Panel.PlaceInFront(_panelHead, forward);
        }

        private void RefreshList()
        {
            _entries = _store.List();
            if (_selected >= _entries.Count) _selected = _entries.Count - 1;
            if (_selected < 0 && _entries.Count > 0) _selected = 0;
            Library.List.SetCount(_entries.Count);
            Library.List.Refresh();
        }

        private void Bind(int i, UiListRow row)
        {
            if (i < 0 || i >= _entries.Count) return;
            ModelEntry e = _entries[i];
            row.SetContent((i == _selected ? "> " : string.Empty) + e.Name, (e.IsGlb ? "glb " : "stl ") + SizeOf(e.Bytes), false, true);
        }

        private static string SizeOf(long bytes)
        {
            return bytes < 1024 * 1024 ? (bytes + 1023) / 1024 + " KB" : (bytes / (1024f * 1024f)).ToString("0.0") + " MB";
        }

        private void Select(int i)
        {
            _selected = i;
            _deleteArmed = -1;
            Library.List.Refresh();
            Refresh();
        }

        private void Refresh()
        {
            if (Library == null) return;
            bool visible = PanelOpen && !Hidden && !HomeMenu.IsOpen;
            bool library = _showLibrary || Model == null;
            Show(Library.Panel, visible && library);
            Show(Part.Panel, visible && !library);

            bool any = _selected >= 0 && _selected < _entries.Count;
            Library.OpenButton.Interactable = any && !Loading;
            Library.DeleteButton.Interactable = any && !Loading;
            Library.PickButton.Interactable = !Loading && !_picking;
            Library.DeleteButton.Text = any && _deleteArmed == _selected ? "Really delete?" : "Delete";
            Library.Message.Text = _message.Length > 0 ? _message
                : _entries.Count == 0 ? "No models yet. Add one from the phone." : "Look at a name, press A or pinch";

            if (Model == null) return;
            Part.Name.Text = _name + "  (" + Model.Triangles + " triangles)";
            Part.Size.Text = ModelUnits.SizeText(RealSize());
            Part.Note.Text = ModelUnits.ScaleNote(Ratio);
            Part.Message.Text = _message.Length > 0 ? _message : "width x depth x height";
            for (int i = 0; i < Part.Units.Length; i++) Part.Units[i].Interactable = !Model.IsGlb; // glTF is always metres
            PartPanel.Mark(Part.Units, ModelUnits.UnitLabels, Model.IsGlb ? (int)StlUnit.Metre : Unit);
            PartPanel.Mark(Part.Scales, ModelUnits.RatioLabels, Ratio);
            Part.Colour.Text = ModelLook.ColourNames[_colour];
            Part.SeeThrough.Text = _seeThrough ? "See-thru" : "Solid";
            Part.Ruler.Text = RulerOn ? "Ruler on" : "Ruler off";
        }

        private static void Show(UiPanel p, bool shown)
        {
            if (p.IsShown == shown) return;
            if (shown) p.Show(); else p.Hide();
        }

        // ---- library ----------------------------------------------------------------------------------------------
        public void Pick()
        {
            if (_picking || Loading) return;
            _deleteArmed = -1;
            string error = null;
            try
            {
                _store.PrepareIncoming();
                _picking = _picker.Start(_store.IncomingPath, ModelLimits.MaxFileBytes, out error);
            }
            catch (Exception) { error = "Could not prepare the model folder."; }
            _message = _picking ? "Choose an .stl or .glb on the phone screen" : error;
            Refresh();
        }

        private void PollPicker()
        {
            int state = _picker.State();
            if (state == ModelPicker.Picking) return;
            _picking = false;
            ModelEntry entry = null;
            string error = null;
            if (state == ModelPicker.Done) _store.TryImport(_picker.PickedName(), out entry, out error);
            else if (state == ModelPicker.Failed) error = _picker.Error();
            else error = "No file chosen.";
            _picker.Reset();
            _message = error ?? string.Empty;
            RefreshList();
            if (entry != null) { _selected = 0; Load(entry); }
            Refresh();
        }

        private void OpenSelected()
        {
            if (_selected >= 0 && _selected < _entries.Count) Load(_entries[_selected]);
        }

        private void DeleteSelected()
        {
            if (_selected < 0 || _selected >= _entries.Count) return;
            if (_deleteArmed != _selected) { _deleteArmed = _selected; Refresh(); return; }
            _deleteArmed = -1;
            _message = _store.Delete(_entries[_selected].Path) ? "Deleted." : "Could not delete it.";
            RefreshList();
            Refresh();
        }

        // ---- loading ----------------------------------------------------------------------------------------------
        public void Load(ModelEntry entry)
        {
            if (entry == null || Loading) return;
            Unload(); // free the old one first: two big parts at once may not fit
            _loadingName = entry.Name;
            _loadingPath = entry.Path;
            _message = "Loading...";
            BusyRegistry.Set(BusyKey, true);
            _store.Touch(entry.Path);
            string path = entry.Path;
            bool glb = entry.IsGlb;
            _read = Task.Run(() => ReadFile(path, glb));
            PlacePanels();
            Refresh();
        }

        private static Read ReadFile(string path, bool glb)
        {
            try
            {
                if (new FileInfo(path).Length > ModelLimits.MaxFileBytes) return new Read { Error = ModelLimits.TooBigText };
                byte[] bytes = File.ReadAllBytes(path);
                return glb ? new Read { Glb = bytes } : new Read { Stl = StlParser.Parse(bytes) };
            }
            catch (OutOfMemoryException) { return new Read { Error = "Not enough memory for this file." }; }
            catch (Exception) { return new Read { Error = "Could not read the file." }; }
        }

        private void PollLoading()
        {
            if (_read != null && _read.IsCompleted)
            {
                Read read = _read.Result;
                _read = null;
                if (read.Error != null) Finish(new LoadedModel { Error = read.Error });
                else if (read.Stl != null) Finish(ModelScene.BuildStl(read.Stl));
                else _build = BuildGlb != null ? BuildGlb(read.Glb) : ModelScene.BuildGlbAsync(read.Glb, DeferAgent);
            }
            if (_build != null && _build.IsCompleted)
            {
                LoadedModel model = _build.Result;
                _build = null;
                Finish(model);
            }
        }

        private void Finish(LoadedModel model)
        {
            BusyRegistry.Set(BusyKey, false);
            if (_destroyed || !model.Ok)
            {
                _message = model.Error ?? string.Empty;
                model.Unload();
                _showLibrary = true;
                PlacePanels();
            }
            else
            {
                Model = model;
                _name = _loadingName;
                _message = string.Empty;
                model.Content.transform.SetParent(Root, false);
                ModelLook.Apply(model.Material, _colour, _seeThrough);
                _showLibrary = false;
                _path = _loadingPath;
                StlUnit unit;
                int tip;
                _store.LoadView(_path, out unit, out tip);
                Unit = (int)unit;
                TipSteps = tip;
                Root.gameObject.SetActive(!Hidden);
                PlaceInFront();
                PlacePanels();
            }
            Refresh();
        }

        private void Unload()
        {
            StopMoving();
            if (Model != null) Model.Unload();
            Model = null;
            SetExtras();
        }

        private void Remove()
        {
            Unload();
            _message = string.Empty;
            _showLibrary = true;
            PlacePanels();
            RefreshList();
            Refresh();
        }

        // ---- the part ---------------------------------------------------------------------------------------------
        private float UnitMetres { get { return Model.IsGlb ? 1f : ModelUnits.MetresPer((StlUnit)Unit); } }

        /// <summary>Width, height, depth in metres as the part stands now, at 1:1.</summary>
        public Vector3 RealSize()
        {
            if (Model == null) return Vector3.zero;
            return ModelPose.RotatedSize(Model.Size, ModelPose.Orientation(TipSteps, Model.IsGlb)) * UnitMetres;
        }

        private void Apply()
        {
            if (Model == null) return;
            float scale = UnitMetres * ModelUnits.Ratios[Ratio];
            Quaternion rotation = ModelPose.Orientation(TipSteps, Model.IsGlb);
            Transform t = Model.Content.transform;
            t.localRotation = rotation;
            t.localScale = Vector3.one * scale;
            t.localPosition = ModelPose.ContentOffset(Model.Centre, scale, rotation, RealSize().y * ModelUnits.Ratios[Ratio]);
            SetExtras();
            _message = string.Empty;
            Refresh();
        }

        // The ruler beside the part and the "NOT real size" tag above it.
        private void SetExtras()
        {
            bool ruler = Model != null && RulerOn;
            if (ruler && _ruler == null) _ruler = ModelScene.BuildRuler(Root, _rulerOwned);
            if (_ruler != null) _ruler.SetActive(ruler);

            string note = Model == null ? string.Empty : ModelUnits.ScaleNote(Ratio);
            if (note.Length > 0 && _scaleTag == null)
                _scaleTag = UiVisuals.MakeText("ScaleTag", Root, Vector3.zero, 0.035f, TextAnchor.LowerCenter, UiTheme.HeaderText);
            if (_scaleTag != null)
            {
                _scaleTag.gameObject.SetActive(note.Length > 0);
                _scaleTag.text = note;
            }
            if (Model == null) return;
            Vector3 size = RealSize() * ModelUnits.Ratios[Ratio];
            if (ruler) _ruler.transform.localPosition = new Vector3(size.x * 0.5f + 0.03f, 0f, 0f);
            if (_scaleTag != null) _scaleTag.transform.localPosition = new Vector3(0f, size.y + 0.03f, 0f);
        }

        private void SetUnit(int unit) { if (Model == null || Model.IsGlb) return; Unit = unit; SaveView(); Apply(); }

        private void SetRatio(int ratio) { Ratio = ratio; Apply(); }

        private void Tip() { TipSteps = (TipSteps + 1) % 4; SaveView(); Apply(); }

        private void Turn(int direction) { Root.Rotate(0f, direction * ModelPose.TurnDegrees, 0f, Space.World); }

        private void SaveView() { _store.SaveView(_path, (StlUnit)Unit, TipSteps); }

        /// <summary>1:1, standing as in the file and in front of you again. The unit stays.</summary>
        public void ResetPose()
        {
            if (Model == null) return;
            TipSteps = 0;
            SaveView();
            PlaceInFront();
        }

        private void PlaceInFront()
        {
            StopMoving();
            Ratio = ModelUnits.RealSize;
            Vector3 head, forward;
            HeadPose(out head, out forward);
            float yaw;
            Vector3 position = ModelPose.Place(head, forward, RealSize(), out yaw);
            Root.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
            Apply();
        }

        private void NextColour() { _colour = (_colour + 1) % ModelLook.ColourNames.Length; Recolour(); }

        private void ToggleSeeThrough() { _seeThrough = !_seeThrough; Recolour(); }

        private void Recolour()
        {
            if (Model != null) ModelLook.Apply(Model.Material, _colour, _seeThrough);
            Refresh();
        }

        private void ToggleRuler() { RulerOn = !RulerOn; SetExtras(); Refresh(); }

        private void OnSurface()
        {
            if (_planes == null) _planes = FindFirstObjectByType<ARPlaneManager>();
            var heights = new List<float>();
            Vector3 at = Root.position;
            if (_planes != null && _planes.enabled)
                foreach (ARPlane plane in _planes.trackables)
                {
                    if (plane.alignment != PlaneAlignment.HorizontalUp || plane.subsumedBy != null) continue;
                    Vector3 local = plane.transform.InverseTransformPoint(new Vector3(at.x, plane.transform.position.y, at.z));
                    Vector2 c = plane.centerInPlaneSpace, e = plane.extents;
                    if (Mathf.Abs(local.x - c.x) <= e.x && Mathf.Abs(local.z - c.y) <= e.y) heights.Add(plane.transform.position.y);
                }
            Vector3 head, forward;
            HeadPose(out head, out forward);
            float y;
            if (ModelPose.BestSurface(heights, head.y, out y))
            {
                Root.position = new Vector3(at.x, y, at.z);
                _message = string.Empty;
            }
            else _message = "No table or floor seen under it yet";
            Refresh();
        }

        // ---- every frame ------------------------------------------------------------------------------------------
        private void Update() { RunUpdate(Time.unscaledDeltaTime); }

        /// <summary>One frame. Public so an EditMode test can drive it.</summary>
        public void RunUpdate(float deltaTime)
        {
            if (_picking) PollPicker();
            PollLoading();
            bool hidden = Blocked();
            if (hidden != Hidden)
            {
                Hidden = hidden;
                if (hidden) StopMoving();
                Root.gameObject.SetActive(!hidden);
                Refresh();
            }
            if (Library != null && PanelOpen && (Library.Panel.IsShown || Part.Panel.IsShown) == (HomeMenu.IsOpen || hidden)) Refresh();
            if (!hidden) UpdateMove(deltaTime);
        }

        // "Move" works like an app window's Move button: hold A or a pinch on it and look around.
        private void UpdateMove(float deltaTime)
        {
            UiInput input = UiInput.Instance;
            var pad = ControllerModal.IsOwnedByOther(this) ? null : Gamepad.current;
            bool a = pad != null && pad.buttonSouth.isPressed;
            bool pinch = input != null && input.PinchHeld;
            bool held = a || pinch;
            bool started = held && !_wasHeld;
            _wasHeld = held;

            if (!Moving)
            {
                if (!started || Model == null || HomeMenu.IsOpen || Part == null || !Part.Panel.IsShown || input.GazedThing() != Part.Move.Gaze) return;
                Grab();
                return;
            }
            if (!held || HomeMenu.IsOpen) { StopMoving(); return; }
            float stick = pad != null ? pad.leftStick.ReadValue().y + pad.rightStick.ReadValue().y : 0f;
            Drag(Mathf.Abs(stick) > UiInput.StickDeadzone ? Mathf.Clamp(stick, -1f, 1f) * MoveSpeed * deltaTime : 0f);
        }

        /// <summary>Starts holding the part. Public for tests.</summary>
        public void Grab()
        {
            if (Model == null) return;
            Vector3 head, forward;
            HeadPose(out head, out forward);
            Vector3 to = Root.position - head;
            _moveDistance = Mathf.Clamp(to.magnitude, ModelPose.MinMoveDistance, ModelPose.MaxMoveDistance);
            _moveYaw = Mathf.DeltaAngle(ModelPose.Yaw(forward), ModelPose.Yaw(to));
            _movePitch = ModelPose.Pitch(to) - ModelPose.Pitch(forward);
            _moveTurn = Mathf.DeltaAngle(ModelPose.Yaw(forward), Root.eulerAngles.y);
            Moving = true;
            ControllerModal.Take(this); // the sticks now push and pull the part, not the lists
            Part.Move.Text = "Moving...";
        }

        public void Drag(float push)
        {
            if (!Moving) return;
            Vector3 head, forward;
            HeadPose(out head, out forward);
            _moveDistance = Mathf.Clamp(_moveDistance + push, ModelPose.MinMoveDistance, ModelPose.MaxMoveDistance);
            Root.SetPositionAndRotation(ModelPose.Follow(head, forward, _moveDistance, _moveYaw, _movePitch),
                Quaternion.Euler(0f, ModelPose.Yaw(forward) + _moveTurn, 0f));
        }

        public void StopMoving()
        {
            if (!Moving) return;
            Moving = false;
            ControllerModal.Release(this);
            if (Part != null) Part.Move.Text = "Hold: move";
        }

        private void HeadPose(out Vector3 position, out Vector3 forward)
        {
            Transform head = Head != null ? Head() : null;
            if (head == null)
            {
                if (_gaze == null) _gaze = FindFirstObjectByType<GazePointer>();
                if (_gaze != null) head = _gaze.transform;
                else if (Camera.main != null) head = Camera.main.transform;
            }
            position = head != null ? head.position : Vector3.zero;
            forward = head != null ? head.forward : Vector3.forward;
        }

        // A .glb still being built would otherwise keep its meshes for ever. The await comes back on the main thread.
        private static async void UnloadWhenBuilt(Task<LoadedModel> build)
        {
            LoadedModel model = await build;
            model.Unload();
        }

        private void OnDisable() { StopMoving(); }

        private void OnDestroy() { Teardown(); }

        /// <summary>Removes the part and lets go of everything. Safe to call twice (tests call it).</summary>
        public void Teardown()
        {
            _destroyed = true;
            _read = null;
            if (_build != null) UnloadWhenBuilt(_build);
            _build = null;
            BusyRegistry.Set(BusyKey, false);
            Unload();
            foreach (var o in _rulerOwned) ModelScene.Kill(o);
            _rulerOwned.Clear();
        }
    }

    internal static class GazeAccess
    {
        /// <summary>The Gazeable the pointer is on, or null.</summary>
        public static Gazeable GazedThing(this UiInput input)
        {
            return input != null && input.Gaze != null && input.Gaze.isActiveAndEnabled ? input.Gaze.CurrentTarget : null;
        }
    }
}
