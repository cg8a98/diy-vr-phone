using System.Collections.Generic;

namespace DiyVr.Eyes.Cameras
{
    /// <summary>What the controller asks of the phone. Answers come back through <see cref="EyeCameraController.Handle"/>.</summary>
    public interface IUsbCameraDriver
    {
        void Open(string name);
        void Stream(string name, int slot, StreamMode mode);
        void Close(int slot);
    }

    /// <summary>
    /// Decides what to do with the cameras and what to tell the owner. No Android in here. At most two cameras, asked for
    /// permission one at a time; a camera that gives no picture is retried with the next format.
    /// </summary>
    public sealed class EyeCameraController
    {
        public const double NoPictureSeconds = 3.0;
        const char Sep = '\u001f';

        sealed class Camera
        {
            public CameraIdentity Id;
            public State State = State.New;
            public int Slot = -1;
            public List<StreamMode> Modes;
            public int Mode;
            public double Deadline;
            public string Problem = "";
        }

        enum State { New, Opening, Starting, Running, Denied, Failed }

        readonly IUsbCameraDriver driver;
        readonly List<Camera> cameras = new List<Camera>();
        double now;
        int extra;

        public EyeCameraController(IUsbCameraDriver driver, SideMemory memory) { this.driver = driver; Memory = memory; }

        public SideMemory Memory { get; }

        /// <summary>True while Android may be showing its "allow" question.</summary>
        public bool Asking => cameras.Exists(c => c.State == State.Opening);

        public void Clear() { cameras.Clear(); extra = 0; hostError = null; }

        string hostError;

        /// <summary>One event from the driver: kind, device name, details, separated by U+001F.</summary>
        public void Handle(string message, double time)
        {
            now = time;
            var p = message.Split(new[] { Sep }, 4);
            if (p.Length < 3) return;
            string kind = p[0], name = p[1];
            var camera = cameras.Find(c => c.Id.Name == name);
            switch (kind)
            {
                case "devices": Devices(p[2]); break;
                case "opened":
                    if (camera == null || p.Length < 4) break;
                    camera.Id.Serial = p[2];
                    camera.Modes = FormatChooser.Rank(FormatChooser.Parse(p[3]));
                    camera.Mode = 0;
                    if (camera.Modes.Count == 0) Fail(camera, "has no usable picture format");
                    else Start(camera);
                    break;
                case "started":
                    if (camera != null && camera.State == State.Starting) camera.Deadline = now + NoPictureSeconds;
                    break;
                case "denied":
                    if (camera != null) camera.State = State.Denied;
                    break;
                case "error":
                    if (camera == null) { if (name == "") hostError = p[2]; }
                    else if (camera.State == State.Starting) NextMode(camera);
                    else Fail(camera, "could not be opened");
                    break;
            }
            OpenNext();
        }

        /// <summary>A picture arrived on this slot.</summary>
        public void Frame(int slot)
        {
            var camera = cameras.Find(c => c.Slot == slot);
            if (camera != null && camera.State == State.Starting) camera.State = State.Running;
        }

        public void Tick(double time)
        {
            now = time;
            for (int i = 0; i < cameras.Count; i++)
                if (cameras[i].State == State.Starting && now > cameras[i].Deadline) NextMode(cameras[i]);
        }

        /// <summary>The slot that currently holds this eye's pictures, or -1.</summary>
        public int SlotOf(EyeSide side)
        {
            // No LINQ, no arrays: this runs every frame.
            Camera a = null, b = null;
            for (int i = 0; i < cameras.Count; i++)
            {
                if (cameras[i].State != State.Running) continue;
                if (a == null) a = cameras[i]; else b = cameras[i];
            }
            if (a == null) return -1;
            if (a != runningA || b != runningB) Reassign(a, b);
            if (sideA == side) return a.Slot;
            return b != null ? b.Slot : -1;
        }

        Camera runningA, runningB;
        EyeSide sideA;

        void Reassign(Camera a, Camera b)
        {
            runningA = a;
            runningB = b;
            var list = new List<CameraIdentity> { a.Id };
            if (b != null) list.Add(b.Id);
            sideA = Memory.Assign(list)[0];
        }

        public void Swap()
        {
            var list = new List<CameraIdentity>();
            foreach (var c in cameras)
                if (c.State == State.Running) list.Add(c.Id);
            Memory.Swap(list);
            runningA = runningB = null;
        }

        public int RunningCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < cameras.Count; i++) if (cameras[i].State == State.Running) n++;
                return n;
            }
        }

        public string Status
        {
            get
            {
                if (hostError != null) return "Eye cameras: " + hostError;
                if (cameras.Count == 0) return "No eye cameras found";
                if (Asking) return "Allow the eye camera in the question on the phone";
                string more = extra > 0 ? $" ({extra} more camera ignored)" : "";
                int running = RunningCount;
                if (running == 2) return "Two eye cameras on" + more;
                var problem = cameras.Find(c => c.State == State.Denied || c.State == State.Failed);
                if (running == 1)
                    return (SlotOf(EyeSide.Left) >= 0 ? "Only the left eye camera is on" : "Only the right eye camera is on")
                        + (problem == null ? "" : "; the other " + Describe(problem));
                if (problem != null) return "Eye camera " + Describe(problem) + ". Unplug it and plug it in again";
                return "Starting eye cameras";
            }
        }

        /// <summary>At most 19 characters, for a home menu tile.</summary>
        public string ShortStatus
        {
            get
            {
                if (hostError != null) return "Camera error";
                if (cameras.Count == 0) return "No cameras";
                if (Asking) return "Allow on phone";
                int running = RunningCount;
                if (running > 0) return running == 2 ? "Two cameras on" : "One camera on";
                if (cameras.Exists(c => c.State == State.Denied)) return "Not allowed";
                if (cameras.Exists(c => c.State == State.Failed)) return "Camera failed";
                return "Starting";
            }
        }

        static string Describe(Camera c) => c.State == State.Denied ? "was not allowed" : c.Problem;

        void Devices(string list)
        {
            hostError = null;
            var seen = new List<string>();
            extra = 0;
            var added = new List<Camera>();
            foreach (var entry in list.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
            {
                var f = entry.Split('|');
                if (f.Length != 3) continue;
                seen.Add(f[0]);
                if (!cameras.Exists(c => c.Id.Name == f[0]))
                    added.Add(new Camera { Id = new CameraIdentity { Name = f[0], Model = f[1], Port = f[2], Serial = "" } });
            }
            cameras.RemoveAll(c => !seen.Contains(c.Id.Name)); // the driver has already released unplugged ones
            added.Sort((x, y) => string.CompareOrdinal(x.Id.Name, y.Id.Name));
            foreach (var c in added)
                if (cameras.Count < 2) cameras.Add(c);
            extra = seen.Count - cameras.Count;
            runningA = runningB = null;
        }

        void OpenNext()
        {
            if (Asking) return; // one Android question at a time
            var next = cameras.Find(c => c.State == State.New);
            if (next == null) return;
            next.State = State.Opening;
            driver.Open(next.Id.Name);
        }

        void Start(Camera camera)
        {
            if (camera.Slot < 0) camera.Slot = cameras.Exists(c => c.Slot == 0) ? 1 : 0;
            camera.State = State.Starting;
            camera.Deadline = now + NoPictureSeconds * 2; // "started" shortens this
            driver.Stream(camera.Id.Name, camera.Slot, camera.Modes[camera.Mode]);
        }

        void NextMode(Camera camera)
        {
            if (++camera.Mode < camera.Modes.Count) Start(camera);
            else
            {
                driver.Close(camera.Slot);
                Fail(camera, "gives no picture");
            }
        }

        void Fail(Camera camera, string why)
        {
            camera.State = State.Failed;
            camera.Problem = why;
            camera.Slot = -1;
        }
    }
}
