using System;
using System.Collections.Generic;
using DiyVr.Eyes;

namespace DiyVr.Tests
{
    /// <summary>Two drawn eyes and their channels, for the tests.</summary>
    sealed class EyeTestRig
    {
        public readonly SyntheticEye[] Eyes = new SyntheticEye[2];
        public readonly EyeChannel[] Channels = { new EyeChannel(), new EyeChannel() };
        readonly byte[][] pictures = new byte[2][];
        double time;

        public EyeTestRig(Func<SyntheticEyeSettings> settings)
        {
            for (int i = 0; i < 2; i++)
            {
                var s = settings();
                Eyes[i] = new SyntheticEye(s, (EyeSide)i);
                pictures[i] = new byte[s.Width * s.Height];
            }
        }

        public static EyeFrame Frame(byte[] gray, int width, int height, double time = 0) =>
            new EyeFrame { Gray = gray, Width = width, Height = height, Stride = width, Time = time };

        public void See(int eye, float yaw, float pitch, float open = 1)
        {
            var s = Eyes[eye].Settings;
            Eyes[eye].Render(yaw, pitch, open, pictures[eye], s.Width);
            Channels[eye].Process(Frame(pictures[eye], s.Width, s.Height), time);
        }

        public GazeEstimate Step(GazeEstimator estimator, float yaw, float pitch, float open = 1)
        {
            time += 1 / 60.0;
            See(0, yaw, pitch, open);
            See(1, yaw, pitch, open);
            return estimator.Update(time, Channels[0].Reading, Channels[1].Reading);
        }

        public CalibrationSample[] Collect(int eye, out int count)
        {
            var samples = new CalibrationSample[9];
            count = 0;
            var collector = new CalibrationCollector();
            foreach (var pitch in new[] { -13f, 0f, 13f })
                foreach (var yaw in new[] { -18f, 0f, 18f })
                {
                    collector.Clear();
                    for (int k = 0; k < 10; k++)
                    {
                        See(eye, yaw, pitch);
                        collector.Add(Channels[eye].Pupil, Channels[eye].FrameWidth, Channels[eye].FrameHeight);
                    }
                    if (collector.TryGet(yaw, pitch, out var sample)) samples[count++] = sample;
                }
            return samples;
        }

        public bool Calibrate()
        {
            for (int eye = 0; eye < 2; eye++)
            {
                var samples = Collect(eye, out var count);
                if (!EyeCalibration.TryFit(samples, count, out var calibration)) return false;
                Channels[eye].Calibration = calibration;
            }
            return true;
        }

        /// <summary>Gaze errors in degrees over a grid between the calibration points, sorted.</summary>
        public List<float> Errors()
        {
            var errors = new List<float>();
            var estimator = new GazeEstimator();
            for (int yaw = -18; yaw <= 18; yaw += 4)
                for (int pitch = -13; pitch <= 13; pitch += 4)
                {
                    estimator.Reset();
                    GazeEstimate gaze = default;
                    for (int k = 0; k < 4; k++) gaze = Step(estimator, yaw, pitch);
                    errors.Add(gaze.Lost ? 90 : Distance(gaze.Yaw - yaw, gaze.Pitch - pitch));
                }
            errors.Sort();
            return errors;
        }

        public static float Distance(float a, float b) => (float)Math.Sqrt(a * a + b * b);
    }
}
