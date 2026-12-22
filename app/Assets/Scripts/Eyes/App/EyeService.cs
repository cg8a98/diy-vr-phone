using System;
using System.Diagnostics;
using System.IO;
using DiyVr.Core;
using DiyVr.Eyes.Cameras;
using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Movies;
using DiyVr.PcVr;
using DiyVr.Thermal;
using UnityEngine;
using UnityEngine.InputSystem;

namespace DiyVr.Eyes.App
{
    public enum EyeSourceKind { TestEyes, Cameras }

    /// <summary>What the rest of the app is doing that matters for eye tracking.</summary>
    public struct EyeConditions
    {
        public int HeatStep;
        public bool PcMode;
        /// <summary>A film, or a PC game on the big screen.</summary>
        public bool FilmPlaying;

        public static EyeConditions Now() => new EyeConditions
        {
            HeatStep = ThermalGovernor.Level, PcMode = PcVrMode.IsOn,
            // A PC game on the big screen needs the phone as much as a film does; the pointer is still used there.
            FilmPlaying = Cinema.PlaybackActive || PcPicture.Shown,
        };
    }

    /// <summary>
    /// Eye tracking while it is switched on: the source, the worker thread, the calibration, the dot screens and the
    /// eye pointer. Nothing of this exists while off. Only calibration numbers are saved, never pictures.
    /// </summary>
    public sealed class EyeService : IGazeDirection, IDisposable
    {
        const float LookupSeconds = 1f;
        static readonly Color EyeReticle = new Color(0.3f, 0.9f, 1f, 1f);

        public static EyeService Current { get; private set; }

        /// <summary>Raised after a dot screen ends or is cancelled.</summary>
        public event Action RunEnded;

        readonly string folder;
        readonly bool threaded;
        readonly Stopwatch watch = Stopwatch.StartNew();
        readonly Func<double> testClock;
        readonly GazeAssist assist = new GazeAssist();
        readonly Func<Vector3, object> probe;

        IEyeFrameSource source;
        EyeProcessor processor;
        EyeWorker worker;
        EyeFrame cameraFrame;
        readonly long[] cameraNumber = new long[2];
        double cameraOffset, manualNow;

        EyeCalibration left, right;
        GazePointer pointer;
        Transform head;
        float nextLookup;
        bool pointerWanted, suspended, keepPictures, tinted;
        EyeDots dots;
        EyeRunner runner;

        /// <summary>For tests: what the app is doing.</summary>
        public Func<EyeConditions> Conditions = EyeConditions.Now;

        public EyeSourceKind Kind { get; }
        public EyeRun State { get; private set; }
        public DotRun Run { get; private set; }
        /// <summary>The last thing worth telling the owner.</summary>
        public string Message { get; private set; } = "";
        public bool Calibrated => left != null || right != null;
        public float CalibrationError => left != null && right != null ? (left.ErrorDegrees + right.ErrorDegrees) / 2
            : left != null ? left.ErrorDegrees : right != null ? right.ErrorDegrees : 0;
        public bool PointerWanted => pointerWanted;
        /// <summary>0 = the head points, 1 = the eyes point.</summary>
        public float PointerWeight => assist.Weight;
        public bool Working => processor != null;
        public EyeProcessor Processor => processor;
        public bool WorkerAlive => worker != null && worker.Alive;

        /// <param name="folder">The app's private folder, for the calibration numbers.</param>
        /// <param name="head">The head, when there is no gaze pointer to take it from.</param>
        /// <param name="testClock">Tests only: the clock of the test eyes; the work is then done inside Tick.</param>
        public EyeService(EyeSourceKind kind, string folder, Transform head = null, Func<double> testClock = null)
        {
            Kind = kind;
            this.folder = folder;
            this.head = head;
            this.testClock = testClock;
            threaded = testClock == null;
            probe = Probe;
            if (CalibrationStore.TryLoad(CalibrationPath, out left, out right))
                Message = "Calibration loaded. Headset moved? Use Quick fix";
        }

        public string CalibrationPath => Path.Combine(folder, Kind == EyeSourceKind.TestEyes ? "eyes-test.cal" : "eyes-camera.cal");

        public static EyeService TurnOn(EyeSourceKind kind)
        {
            TurnOff();
            Current = new EyeService(kind, Application.persistentDataPath);
            Current.runner = EyeRunner.Create(Current);
            return Current;
        }

        public static void TurnOff()
        {
            var service = Current;
            Current = null;
            service?.Dispose();
        }

        public void Dispose()
        {
            EndRun(null);
            Detach();
            StopSource();
            if (runner != null) EyeDots.Destroy(runner.gameObject);
            runner = null;
            if (Current == this) Current = null;
        }

        public bool KeepPictures
        {
            set
            {
                keepPictures = value;
                if (processor != null) processor.KeepPictures = value;
            }
        }

        /// <summary>The app went to the background or came back.</summary>
        public void Suspend(bool paused)
        {
            suspended = paused;
            if (!paused) return;
            EndRun("Cancelled");
            StopSource();
        }

        double SourceNow => testClock != null ? testClock() : watch.Elapsed.TotalSeconds + cameraOffset;

        void StartSource()
        {
            if (Kind == EyeSourceKind.TestEyes)
            {
                var test = new SyntheticEyeSource(null, 30, testClock ?? (() => watch.Elapsed.TotalSeconds));
                test.Start();
                source = test;
                processor = new EyeProcessor(test);
            }
            else
            {
                source = EyeCameras.Source;
                source.Start();
                processor = new EyeProcessor();
            }
            processor.KeepPictures = keepPictures;
            processor.SetCalibration(left, right);
            cameraNumber[0] = cameraNumber[1] = 0;
            assist.Reset();
            if (threaded) worker = new EyeWorker(processor, watch);
        }

        void StopSource()
        {
            worker?.Dispose();
            worker = null;
            source?.Stop();
            source = null;
            processor = null;
            assist.Reset();
        }

        /// <summary>Once per frame, main thread.</summary>
        public void Tick()
        {
            if (suspended) return;
            var c = Conditions();
            var state = EyePolicy.Decide(true, c.HeatStep, c.PcMode, c.FilmPlaying, out var rate);
            State = state;
            if (state != EyeRun.Running)
            {
                if (processor != null) { EndRun("Paused"); StopSource(); }
                return;
            }
            if (processor == null) StartSource();
            processor.MaxRate = rate;

            if (Kind == EyeSourceKind.Cameras) FeedCameras();
            FindHead();
            if (Kind == EyeSourceKind.TestEyes) SteerTestEyes();
            if (!threaded) processor.Step(SourceNow);
            if (Run != null) TickRun();
            Attach();
        }

        void FeedCameras()
        {
            var cameras = (UsbEyeCameraSource)source;
            double now = cameras.Now;
            if (now > 0) cameraOffset = now - watch.Elapsed.TotalSeconds;
            if (worker != null) worker.ClockOffset = cameraOffset;
            for (int i = 0; i < 2; i++)
                if (cameras.TryGetLatest((EyeSide)i, cameraNumber[i], ref cameraFrame))
                {
                    cameraNumber[i] = cameraFrame.Number;
                    processor.Post((EyeSide)i, cameraFrame);
                }
        }

        void FindHead()
        {
            if (pointer != null || Time.realtimeSinceStartup < nextLookup) return;
            nextLookup = Time.realtimeSinceStartup + LookupSeconds;
            pointer = UnityEngine.Object.FindFirstObjectByType<GazePointer>();
            if (pointer != null) head = pointer.transform;
        }

        // The drawn eyes behave like real ones: at the dot on a dot screen; while they point, at whatever the head
        // points at; otherwise they wander along a fixed path.
        void SteerTestEyes()
        {
            if (Run != null) { processor.TestLook(Run.Yaw, Run.Pitch); return; }
            if (!pointerWanted || head == null) { processor.TestScript(); return; }
            float yaw = 0, pitch = 0;
            if (Physics.Raycast(head.position, head.forward, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore))
            {
                var target = hit.collider.GetComponentInParent<Gazeable>();
                if (target != null)
                {
                    var local = head.InverseTransformDirection(hit.collider.bounds.center - head.position).normalized;
                    yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -18, 18);
                    pitch = Mathf.Clamp(Mathf.Asin(local.y) * Mathf.Rad2Deg, -12, 12);
                }
            }
            processor.TestLook(yaw, pitch);
        }

        object Probe(Vector3 direction)
        {
            if (head == null || !Physics.Raycast(head.position, direction, out var hit, 20f, ~0, QueryTriggerInteraction.Ignore))
                return null;
            var target = hit.collider.GetComponentInParent<Gazeable>();
            return target != null && target.isActiveAndEnabled ? target : null;
        }

        /// <summary>The newest estimate in the world, when there is one to go by.</summary>
        public bool TryGetGaze(out Vector3 direction, out float confidence, out float ageSeconds, out bool holding)
        {
            direction = Vector3.zero;
            confidence = ageSeconds = 0;
            holding = false;
            if (processor == null || head == null || !Calibrated) return false;
            var s = processor.Gaze;
            if (!s.Valid) return false;
            double age = SourceNow - s.PictureTime;
            if (age > 0.5) return false;
            direction = head.TransformDirection(new Vector3(s.Gaze.X, s.Gaze.Y, s.Gaze.Z));
            confidence = s.Gaze.Confidence;
            ageSeconds = Mathf.Max(0, (float)age);
            holding = s.Gaze.Holding;
            return true;
        }

        public Vector3 Direction(Transform from, float deltaTime)
        {
            head = from;
            bool has = TryGetGaze(out var eyes, out var confidence, out _, out var holding);
            bool usable = has && (holding || confidence >= GazeAssist.MinConfidence) && Run == null;
            var result = assist.Direction(from.forward, usable, holding, eyes, CalibrationError, deltaTime, probe);
            bool tint = assist.Weight > 0.5f;
            if (tint != tinted && pointer != null)
            {
                tinted = tint;
                pointer.TintReticle(tint ? EyeReticle : pointer.reticleColor);
            }
            return result;
        }

        /// <summary>Switches the eye pointer. Refused without a calibration.</summary>
        public void SetPointer(bool on)
        {
            if (on && !Calibrated) { Message = "Calibrate first"; return; }
            pointerWanted = on;
            if (on) Attach();
            else Detach();
        }

        void Attach()
        {
            if (!Calibrated) pointerWanted = false;
            if (!pointerWanted) { Detach(); return; }
            if (pointer != null && pointer.DirectionProvider != this) pointer.DirectionProvider = this;
        }

        void Detach()
        {
            assist.Reset();
            if (pointer == null) return;
            if (pointer.DirectionProvider == this) pointer.DirectionProvider = null;
            if (tinted) pointer.TintReticle(pointer.reticleColor);
            tinted = false;
        }

        /// <summary>For tests and for a pointer made after the service: use this one.</summary>
        public void UsePointer(GazePointer gazePointer)
        {
            pointer = gazePointer;
            if (gazePointer != null) head = gazePointer.transform;
        }

        public bool StartRun(DotRunKind kind)
        {
            if (Run != null || processor == null) { Message = "Not ready"; return false; }
            if (head == null) { Message = "Not ready"; return false; }
            if (kind != DotRunKind.Calibrate && !Calibrated) { Message = "Calibrate first"; return false; }
            if (ControllerModal.IsOwnedByOther(this)) { Message = "Close the other tool first"; return false; }
            Run = new DotRun(kind, left, right);
            ControllerModal.Take(this);
            ActionClaim.Claim(this);
            if (pointer != null) pointer.enabled = false;
            dots = new EyeDots(head);
            dots.Show(Run.Yaw, Run.Pitch);
            return true;
        }

        public void CancelRun() => EndRun("Cancelled");

        void TickRun()
        {
            var gamepad = Gamepad.current;
            if ((gamepad != null && gamepad.buttonEast.wasPressedThisFrame) || HomeMenu.IsOpen) { CancelRun(); return; }
            var run = Run;
            run.Update(SourceNow, processor.Snapshot(EyeSide.Left), processor.Snapshot(EyeSide.Right), processor.Gaze);
            if (!run.Done) { dots.Show(run.Yaw, run.Pitch); return; }
            if (run.Success && run.Kind == DotRunKind.Calibrate) { left = run.Left; right = run.Right; Store(); }
            if (run.Success && run.Kind == DotRunKind.QuickFix)
            {
                if (run.Left != null) left = run.Left;
                if (run.Right != null) right = run.Right;
                Store();
            }
            EndRun(run.Message);
        }

        void EndRun(string message)
        {
            if (Run == null) return;
            Run = null;
            if (message != null) Message = message;
            ControllerModal.Release(this);
            ActionClaim.Release(this);
            dots?.Dispose();
            dots = null;
            if (pointer != null) pointer.enabled = true;
            RunEnded?.Invoke();
        }

        void Store()
        {
            processor?.SetCalibration(left, right);
            try { CalibrationStore.Save(CalibrationPath, left, right); }
            catch (IOException) { Message = "Could not save the calibration"; }
            catch (UnauthorizedAccessException) { Message = "Could not save the calibration"; }
        }

        public void Forget()
        {
            EndRun("Cancelled");
            left = right = null;
            processor?.SetCalibration(null, null);
            SetPointer(false);
            try { File.Delete(CalibrationPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            Message = "Calibration forgotten";
        }

        /// <summary>Exchange the cameras; each calibration belongs to its camera, so those move too.</summary>
        public void SwapLeftRight()
        {
            if (Kind != EyeSourceKind.Cameras) { Message = "Only for real cameras"; return; }
            EyeCameras.SwapLeftRight();
            var keep = left;
            left = right;
            right = keep;
            if (Calibrated) Store();
            Message = "Left and right swapped";
        }

        /// <summary>One readable line for the panel.</summary>
        public string Status
        {
            get
            {
                if (worker != null && worker.Error != null) return "Stopped by an error (" + worker.Error + "): switch off and on";
                if (State == EyeRun.PausedHeat) return "Paused: the phone is hot";
                if (State == EyeRun.PausedPc) return "Paused during PC games";
                return source != null ? source.Status : "Starting";
            }
        }

        /// <summary>For the home menu tile, at most 19 characters.</summary>
        public static string ShortStatus
        {
            get
            {
                var s = Current;
                if (s == null) return "Off";
                if (s.worker != null && s.worker.Error != null) return "Stopped (error)";
                if (s.State == EyeRun.PausedHeat) return "Paused (heat)";
                if (s.State == EyeRun.PausedPc) return "Paused (PC)";
                if (s.Kind == EyeSourceKind.TestEyes) return "On (test eyes)";
                return EyeCameras.IsOn ? "On (cameras)" : "No cameras";
            }
        }
    }

    /// <summary>Hidden object that drives the service once per frame. Only exists while eye tracking is on.</summary>
    sealed class EyeRunner : MonoBehaviour
    {
        EyeService service;

        public static EyeRunner Create(EyeService service)
        {
            var go = new GameObject("Eyes");
            if (Application.isPlaying) DontDestroyOnLoad(go);
            var runner = go.AddComponent<EyeRunner>();
            runner.service = service;
            return runner;
        }

        void Update() => service?.Tick();
        void OnApplicationPause(bool paused) => service?.Suspend(paused);
        void OnDestroy() => service?.Suspend(true);
    }
}
