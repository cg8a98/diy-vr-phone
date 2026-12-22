using System;
using System.Diagnostics;
using System.Threading;

namespace DiyVr.Eyes.App
{
    /// <summary>What the worker last found in one eye.</summary>
    public struct EyeSnapshot
    {
        public long Serial;          // goes up by one for each processed picture; 0 = none yet
        public PupilResult Pupil;
        public LidState Lid;
        public int Width, Height;
        public float PerSecond;
        public float SecondsUnseen;  // since a pupil was last found
        public PictureStats Stats;
    }

    public struct GazeSample
    {
        public GazeEstimate Gaze;
        public double PictureTime;   // source clock
        public bool Valid;           // there is a direction to go by

        /// <summary>A not yet computed estimate has Lost = false and no direction: that is lost too.</summary>
        public static bool Usable(in GazeEstimate g) => !g.Lost && g.X * g.X + g.Y * g.Y + g.Z * g.Z > 0.5f;
    }

    /// <summary>
    /// Both eyes' picture processing, safe to drive from a worker thread. Camera pictures are handed in with
    /// <see cref="Post"/> (newest wins); drawn test eyes are pulled by the worker itself. Pictures stay in memory only.
    /// Plain C#: tests call <see cref="Step"/> directly.
    /// </summary>
    public sealed class EyeProcessor
    {
        // Test eyes are never perfect: a fixed offset, a little wobble and a blink every four seconds.
        public const float TestOffsetYaw = 1f, TestOffsetPitch = -0.7f, TestWobble = 0.2f;

        sealed class Eye
        {
            public readonly EyeChannel Channel = new EyeChannel();
            public EyeFrame Pending, Work;
            public byte[] PendingBuffer, WorkBuffer, ViewBuffer;
            public bool HasPending;
            public long Pulled, Posted;
            public double LastTime = double.MinValue, LastSeen = double.MinValue;
            public EyeSnapshot Snapshot;
        }

        readonly Eye[] eyes = { new Eye(), new Eye() };
        readonly GazeEstimator estimator = new GazeEstimator();
        readonly int[] histogram = new int[256];
        readonly object gate = new object();
        GazeSample gaze;
        double pictureTime;

        readonly SyntheticEyeSource test;
        bool testScript = true;
        float testYaw, testPitch;

        EyeCalibration pendingLeft, pendingRight;
        bool calibrationChanged;

        /// <summary>Most pictures per second per eye; 0 = all of them.</summary>
        public float MaxRate;
        /// <summary>Keep a copy of each picture for the live view.</summary>
        public bool KeepPictures;

        public EyeProcessor(SyntheticEyeSource testSource = null) => test = testSource;

        public void SetCalibration(EyeCalibration left, EyeCalibration right)
        {
            lock (gate) { pendingLeft = left; pendingRight = right; calibrationChanged = true; }
        }

        public void TestLook(float yaw, float pitch)
        {
            lock (gate) { testScript = false; testYaw = yaw; testPitch = pitch; }
        }

        public void TestScript()
        {
            lock (gate) testScript = true;
        }

        /// <summary>Copies a camera picture in; an older one not yet processed is dropped.</summary>
        public void Post(EyeSide side, in EyeFrame frame)
        {
            var eye = eyes[(int)side];
            lock (gate)
            {
                int size = frame.Stride * frame.Height;
                if (eye.PendingBuffer == null || eye.PendingBuffer.Length != size) eye.PendingBuffer = new byte[size];
                Buffer.BlockCopy(frame.Gray, 0, eye.PendingBuffer, 0, size);
                eye.Pending = frame;
                eye.Pending.Number = ++eye.Posted;
                eye.HasPending = true;
            }
        }

        /// <summary>One round of work. <paramref name="now"/> is on the source's clock.</summary>
        public void Step(double now)
        {
            bool script;
            float yaw, pitch;
            lock (gate)
            {
                if (calibrationChanged)
                {
                    eyes[0].Channel.Calibration = pendingLeft;
                    eyes[1].Channel.Calibration = pendingRight;
                    calibrationChanged = false;
                }
                script = testScript; yaw = testYaw; pitch = testPitch;
            }
            if (test != null)
            {
                if (script) test.PlayScript();
                else
                {
                    double blink = now % 4.0;
                    test.Look(yaw + TestOffsetYaw + TestWobble * (float)Math.Sin(now * 7),
                        pitch + TestOffsetPitch + TestWobble * (float)Math.Cos(now * 11), blink < 0.15 ? 0 : 1);
                }
            }
            for (int i = 0; i < 2; i++) StepEye(i);
            var estimate = estimator.Update(now, eyes[0].Channel.Reading, eyes[1].Channel.Reading);
            lock (gate)
                gaze = new GazeSample { Gaze = estimate, PictureTime = pictureTime, Valid = GazeSample.Usable(estimate) };
        }

        void StepEye(int i)
        {
            var eye = eyes[i];
            float rate = MaxRate;
            if (test != null)
            {
                if (!test.TryGetLatest((EyeSide)i, eye.Pulled, ref eye.Work)) return;
                eye.Pulled = eye.Work.Number;
            }
            else
            {
                lock (gate)
                {
                    if (!eye.HasPending) return;
                    var spare = eye.WorkBuffer;
                    eye.WorkBuffer = eye.PendingBuffer;
                    eye.PendingBuffer = spare;
                    eye.Work = eye.Pending;
                    eye.Work.Gray = eye.WorkBuffer;
                    eye.HasPending = false;
                }
            }
            var frame = eye.Work;
            if (rate > 0 && frame.Time - eye.LastTime < 1.0 / rate - 0.004) return;
            double since = frame.Time - eye.LastTime;
            eye.LastTime = frame.Time;
            eye.Channel.Process(frame, frame.Time);
            var pupil = eye.Channel.Pupil;
            if (pupil.Found || eye.LastSeen == double.MinValue) eye.LastSeen = frame.Time;
            var stats = EyeAdvice.Measure(frame.Gray, frame.Width, frame.Height, frame.Stride, histogram);
            pictureTime = Math.Max(pictureTime, frame.Time);
            lock (gate)
            {
                var s = eye.Snapshot;
                float perSecond = since > 0 && since < 1 ? (float)(1 / since) : 0;
                s.PerSecond = s.PerSecond <= 0 ? perSecond : s.PerSecond + 0.1f * (perSecond - s.PerSecond);
                s.Serial++;
                s.Pupil = pupil;
                s.Lid = eye.Channel.Blink.State;
                s.Width = frame.Width;
                s.Height = frame.Height;
                s.SecondsUnseen = (float)(frame.Time - eye.LastSeen);
                s.Stats = stats;
                eye.Snapshot = s;
                if (KeepPictures)
                {
                    int size = frame.Width * frame.Height;
                    if (eye.ViewBuffer == null || eye.ViewBuffer.Length != size) eye.ViewBuffer = new byte[size];
                    for (int y = 0; y < frame.Height; y++)
                        Buffer.BlockCopy(frame.Gray, y * frame.Stride, eye.ViewBuffer, y * frame.Width, frame.Width);
                }
            }
        }

        public GazeSample Gaze { get { lock (gate) return gaze; } }

        public EyeSnapshot Snapshot(EyeSide side) { lock (gate) return eyes[(int)side].Snapshot; }

        /// <summary>Copies the latest kept picture (width x height bytes) into <paramref name="into"/>.</summary>
        public bool CopyPicture(EyeSide side, ref byte[] into, out EyeSnapshot snapshot)
        {
            var eye = eyes[(int)side];
            lock (gate)
            {
                snapshot = eye.Snapshot;
                if (eye.ViewBuffer == null || eye.ViewBuffer.Length != snapshot.Width * snapshot.Height) return false;
                if (into == null || into.Length != eye.ViewBuffer.Length) into = new byte[eye.ViewBuffer.Length];
                Buffer.BlockCopy(eye.ViewBuffer, 0, into, 0, into.Length);
                return true;
            }
        }
    }

    /// <summary>The one background thread that runs the processor. Stops cleanly; an error stops it and is reported.</summary>
    public sealed class EyeWorker : IDisposable
    {
        readonly EyeProcessor processor;
        readonly Stopwatch watch;
        readonly Thread thread;
        volatile bool stop;
        double offset;

        public volatile string Error;
        public bool Alive => thread.IsAlive;

        public EyeWorker(EyeProcessor processor, Stopwatch watch)
        {
            this.processor = processor;
            this.watch = watch;
            thread = new Thread(Run) { IsBackground = true, Name = "EyeWorker", Priority = System.Threading.ThreadPriority.BelowNormal };
            thread.Start();
        }

        /// <summary>Added to the stopwatch to get the source's clock (the camera clock can only be read on the main thread).</summary>
        public double ClockOffset { set => Interlocked.Exchange(ref offset, value); }

        void Run()
        {
            try
            {
                while (!stop)
                {
                    processor.Step(watch.Elapsed.TotalSeconds + Interlocked.CompareExchange(ref offset, 0, 0));
                    Thread.Sleep(4);
                }
            }
            catch (Exception e) { Error = e.GetType().Name; }
        }

        public void Dispose()
        {
            stop = true;
            thread.Join(500);
        }
    }
}
