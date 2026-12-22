using DiyVr.Diagnostics;
using DiyVr.Experiments;
using DiyVr.Experiments.PlaceObjects;
using DiyVr.Interaction;
using DiyVr.Passthrough;
using DiyVr.Room;
using DiyVr.Stereo.LensTool;
using DiyVr.Tracking;
using UnityEngine;

namespace DiyVr.Home
{
    /// <summary>
    /// The tiles for the features that existed before the home menu. They call each feature's own public API and look the
    /// feature up lazily, so a missing feature (no hand tracking, no scan loaded...) shows "n/a" and does nothing. New
    /// features should NOT be added here: register from the feature's own bootstrap with <see cref="HomeMenu.Register"/>.
    /// </summary>
    public static class HomeRegistrations
    {
        public const string NotAvailable = "n/a";

        // Looks a scene object up, remembers it and retries at most once a second while it is missing.
        private sealed class Finder<T> where T : Object
        {
            private T _value;
            private float _next;
            public T Get()
            {
                if ((Object)_value != null) return _value;
                if (Time.unscaledTime < _next) return null;
                _next = Time.unscaledTime + 1f;
                _value = Object.FindFirstObjectByType<T>();
                return _value;
            }
        }

        private static readonly Finder<PassthroughController> CameraF = new Finder<PassthroughController>();
        private static readonly Finder<DebugOverlay> OverlayF = new Finder<DebugOverlay>();
        private static readonly Finder<LensToolController> LensF = new Finder<LensToolController>();
        private static readonly Finder<PlaneDebugView> PlanesF = new Finder<PlaneDebugView>();
        private static readonly Finder<FiveButtonTest> FiveF = new Finder<FiveButtonTest>();
        private static readonly Finder<PlaceObjectsController> CubesF = new Finder<PlaceObjectsController>();
        private static readonly Finder<ScanLoadController> ScanF = new Finder<ScanLoadController>();
        private static readonly Finder<ScanAlignController> AlignF = new Finder<ScanAlignController>();
        private static readonly Finder<RoomFrameController> RoomF = new Finder<RoomFrameController>();
        private static readonly Finder<GazePointer> HeadF = new Finder<GazePointer>();

        private static int _cubeCount = -1;
        private static string _cubeText = string.Empty;

        public static string OnOff(bool on) { return on ? "On" : "Off"; }

        /// <summary>Cached "N placed" text so the status line makes no garbage while the count stays the same.</summary>
        public static string CubeText(int count)
        {
            if (count != _cubeCount)
            {
                _cubeCount = count;
                _cubeText = count == 1 ? "1 placed" : count + " placed";
            }
            return _cubeText;
        }

        /// <summary>Registers every existing feature (safe to call twice: the tiles are replaced).</summary>
        public static void RegisterBuiltIns()
        {
            // View
            HomeMenu.Register("view.camera", "Camera view", HomeMenu.GroupView, 10,
                () => { var c = CameraF.Get(); return c != null ? OnOff(c.IsVisible) : NotAvailable; },
                () => { var c = CameraF.Get(); if (c != null) c.Toggle(); });
            HomeMenu.Register("view.overlay", "Debug overlay", HomeMenu.GroupView, 20,
                () => { var o = OverlayF.Get(); return o != null ? OnOff(o.Visible) : NotAvailable; },
                () => { var o = OverlayF.Get(); if (o != null) o.Toggle(); });
            HomeMenu.Register("view.planes", "Plane patches", HomeMenu.GroupView, 30,
                () => PlanesF.Get() != null ? OnOff(PlaneDebugView.Visible) : NotAvailable,
                () => { var p = PlanesF.Get(); if (p != null) p.Toggle(); });

            // Scan
            HomeMenu.Register("scan.pick", "Choose scan file", HomeMenu.GroupScan, 10,
                () => { var s = ScanF.Get(); return s == null ? NotAvailable : s.Scan != null ? "Loaded" : "None"; },
                () => { var s = ScanF.Get(); if (s != null) s.BeginPick(); },
                true);
            HomeMenu.Register("scan.visible", "Scan hide / show", HomeMenu.GroupScan, 20,
                () => { var s = ScanF.Get(); return s == null ? NotAvailable : s.Scan == null ? "None" : s.IsVisible ? "Shown" : "Hidden"; },
                () => { var s = ScanF.Get(); if (s != null) s.ToggleVisible(); });
            HomeMenu.Register("scan.align", "Align scan", HomeMenu.GroupScan, 30,
                () => { var a = AlignF.Get(); return a == null ? NotAvailable : a.IsAligning ? "Aligning" : a.HasSaved ? "Saved" : "Not set"; },
                () => { var a = AlignF.Get(); if (a != null) a.EnterAlign(); },
                true);

            // Room frame
            HomeMenu.Register("room.show", "Room frame show / hide", HomeMenu.GroupRoom, 10,
                () => { var r = RoomF.Get(); return r == null ? NotAvailable : r.Shown ? "Shown" : "Hidden"; },
                () => { var r = RoomF.Get(); if (r != null) r.SetShown(!r.Shown); });
            HomeMenu.Register("room.recalibrate", "Recalibrate room frame", HomeMenu.GroupRoom, 20,
                () => { var r = RoomF.Get(); return r == null || r.Frame == null ? NotAvailable : r.Frame.IsLocked ? "Locked" : "Not locked"; },
                () => { var r = RoomF.Get(); if (r != null) { r.SetShown(true); r.Calibrate(); } },
                true);
            HomeMenu.Register("room.testcube", "Drop room test cube", HomeMenu.GroupRoom, 80,
                () => { var r = RoomF.Get(); return r == null || r.Data == null ? NotAvailable : r.Data.hasTestObject ? "Placed" : "None"; },
                () =>
                {
                    var r = RoomF.Get();
                    var h = HeadF.Get();
                    if (r != null && h != null) r.DropTestObject(h.transform.position);
                },
                true);

            // Tools
            HomeMenu.Register("tools.lens", "Lens tool", HomeMenu.GroupTools, 10,
                () => { var l = LensF.Get(); return l == null ? NotAvailable : l.IsOpen ? "Open" : "Closed"; },
                () => { var l = LensF.Get(); if (l != null) { if (l.IsOpen) l.Close(); else l.Open(); } },
                true);
            HomeMenu.Register("tools.fivebutton", "Five-button test", HomeMenu.GroupTools, 20,
                () => { var f = FiveF.Get(); return f != null ? OnOff(f.IsOn) : NotAvailable; },
                () => { var f = FiveF.Get(); if (f != null) f.Toggle(); },
                true);
            HomeMenu.Register("tools.placecubes", "Pinch places cubes", HomeMenu.GroupTools, 30,
                () => CubesF.Get() != null ? OnOff(PlaceObjectsController.IsOn) : NotAvailable,
                () => { if (CubesF.Get() != null) PlaceObjectsController.Toggle(); },
                true);
            HomeMenu.Register("tools.clearcubes", "Clear placed cubes", HomeMenu.GroupTools, 40,
                () => { var c = CubesF.Get(); return c != null ? CubeText(c.PlacedCount) : NotAvailable; },
                () => { var c = CubesF.Get(); if (c != null) c.ClearAll(); });
        }
    }
}
