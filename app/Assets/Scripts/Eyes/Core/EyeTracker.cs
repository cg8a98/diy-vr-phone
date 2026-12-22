namespace DiyVr.Eyes
{
    /// <summary>The whole chain for one eye: pupil, lid, calibration.</summary>
    public sealed class EyeChannel
    {
        public readonly PupilFinder Finder = new PupilFinder();
        public readonly BlinkDetector Blink = new BlinkDetector();
        public EyeCalibration Calibration;

        public PupilResult Pupil { get; private set; }
        public int FrameWidth { get; private set; }
        public int FrameHeight { get; private set; }
        public EyeReading Reading { get; private set; }

        public void Reset()
        {
            Finder.Forget();
            Blink.Reset();
            Pupil = default;
            Reading = default;
        }

        /// <param name="now">The caller's clock, for telling how old the reading is.</param>
        public void Process(in EyeFrame frame, double now)
        {
            Pupil = Finder.Find(frame);
            FrameWidth = frame.Width;
            FrameHeight = frame.Height;
            Blink.Update(Pupil);
            var reading = new EyeReading { Time = now, Confidence = Pupil.Confidence };
            if (Calibration != null && Blink.State == LidState.Open)
            {
                EyeCalibration.Normalise(Pupil.X, Pupil.Y, frame.Width, frame.Height, out var u, out var v);
                Calibration.Map(u, v, out reading.Yaw, out reading.Pitch);
                reading.ErrorDegrees = Calibration.ErrorDegrees;
                reading.Usable = true;
            }
            Reading = reading;
        }
    }

    /// <summary>
    /// Takes pictures from any <see cref="IEyeFrameSource"/> and gives one gaze direction. Nothing runs until
    /// Update is called.
    /// </summary>
    public sealed class EyeTracker
    {
        public readonly EyeChannel Left = new EyeChannel(), Right = new EyeChannel();
        public readonly GazeEstimator Estimator = new GazeEstimator();
        EyeFrame leftFrame, rightFrame;
        long leftNumber, rightNumber;

        public GazeEstimate Gaze { get; private set; }

        public EyeChannel Channel(EyeSide side) => side == EyeSide.Left ? Left : Right;

        public void Reset()
        {
            Left.Reset();
            Right.Reset();
            Estimator.Reset();
            leftNumber = rightNumber = 0;
            Gaze = default;
        }

        /// <summary>Main thread. <paramref name="now"/> is the caller's clock in seconds.</summary>
        public GazeEstimate Update(IEyeFrameSource source, double now)
        {
            if (source.TryGetLatest(EyeSide.Left, leftNumber, ref leftFrame))
            {
                leftNumber = leftFrame.Number;
                Left.Process(leftFrame, now);
            }
            if (source.TryGetLatest(EyeSide.Right, rightNumber, ref rightFrame))
            {
                rightNumber = rightFrame.Number;
                Right.Process(rightFrame, now);
            }
            return Gaze = Estimator.Update(now, Left.Reading, Right.Reading);
        }
    }
}
