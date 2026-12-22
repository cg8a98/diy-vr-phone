using System;
using System.Diagnostics;

namespace DiyVr.Eyes
{
    /// <summary>
    /// Drawn test eyes in place of cameras. By itself the gaze jumps between a few points and blinks now and then;
    /// <see cref="Look"/> takes over. Costs nothing until started. Call from one thread.
    /// </summary>
    public sealed class SyntheticEyeSource : IEyeFrameSource
    {
        static readonly float[] ScriptYaw = { 0, -15, 15, 15, -15, 0, 0, 8 };
        static readonly float[] ScriptPitch = { 0, 10, 10, -10, -10, 14, -14, 4 };

        readonly SyntheticEye[] eyes = new SyntheticEye[2];
        readonly byte[][] buffers = new byte[2][];
        readonly long[] rendered = new long[2];
        readonly Func<double> clock;
        readonly double framesPerSecond;
        double started;
        bool manual;
        float manualYaw, manualPitch, manualOpen = 1;

        public SyntheticEyeSource(SyntheticEyeSettings settings = null, double framesPerSecond = 30,
                                  Func<double> clock = null)
        {
            settings = settings ?? new SyntheticEyeSettings();
            this.framesPerSecond = framesPerSecond;
            if (clock == null)
            {
                var watch = Stopwatch.StartNew();
                clock = () => watch.Elapsed.TotalSeconds;
            }
            this.clock = clock;
            for (int i = 0; i < 2; i++) eyes[i] = new SyntheticEye(settings, (EyeSide)i);
        }

        public bool Running { get; private set; }
        public string Status => Running ? "Drawn test eyes" : "Test eyes are off";

        public void Start()
        {
            if (Running) return;
            for (int i = 0; i < 2; i++)
            {
                var s = eyes[i].Settings;
                if (buffers[i] == null) buffers[i] = new byte[s.Width * s.Height];
                rendered[i] = 0;
            }
            started = clock();
            Running = true;
        }

        public void Stop() => Running = false;

        /// <summary>Holds the gaze where told, instead of the built-in script.</summary>
        public void Look(float yaw, float pitch, float open = 1)
        {
            manual = true;
            manualYaw = yaw; manualPitch = pitch; manualOpen = open;
        }

        public void PlayScript() => manual = false;

        /// <summary>The true gaze at a moment (seconds since Start), for checking results.</summary>
        public void Truth(double seconds, out float yaw, out float pitch, out float open)
        {
            if (manual) { yaw = manualYaw; pitch = manualPitch; open = manualOpen; return; }
            const double hold = 1.2, jump = 0.05;
            int step = (int)(seconds / hold);
            int now = step % ScriptYaw.Length, before = (step + ScriptYaw.Length - 1) % ScriptYaw.Length;
            float t = step == 0 ? 1 : (float)Math.Min(1, (seconds - step * hold) / jump);
            yaw = ScriptYaw[before] + (ScriptYaw[now] - ScriptYaw[before]) * t;
            pitch = ScriptPitch[before] + (ScriptPitch[now] - ScriptPitch[before]) * t;
            // A quarter second blink every four seconds.
            double blink = seconds % 4.0 - 3.0;
            open = blink < 0 || blink > 0.25 ? 1 : (float)Math.Min(1, Math.Abs(blink - 0.125) / 0.1);
        }

        public bool TryGetLatest(EyeSide side, long lastNumber, ref EyeFrame frame)
        {
            if (!Running) return false;
            int i = (int)side;
            double since = clock() - started;
            long number = (long)Math.Floor(since * framesPerSecond + 1e-6) + 1;
            if (number <= lastNumber) return false;
            var s = eyes[i].Settings;
            double taken = (number - 1) / framesPerSecond;
            if (number != rendered[i])
            {
                Truth(taken, out var yaw, out var pitch, out var open);
                eyes[i].Render(yaw, pitch, open, buffers[i], s.Width);
                rendered[i] = number;
            }
            frame.Gray = buffers[i];
            frame.Width = frame.Stride = s.Width;
            frame.Height = s.Height;
            frame.Time = started + taken;
            frame.Number = number;
            return true;
        }
    }
}
