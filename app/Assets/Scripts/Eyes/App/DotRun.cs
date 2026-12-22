using System;

namespace DiyVr.Eyes.App
{
    public enum DotRunKind { Calibrate, QuickFix, Check }

    /// <summary>
    /// One dot screen: calibration (9 dots), quick fix (1 dot) or check (5 dots). Plain C#: it is told the time and what
    /// the eyes show, and says which dot to draw. Dots are fixed to the head, angles in degrees, right and up positive.
    /// </summary>
    public sealed class DotRun
    {
        public const double Settle = 0.7, Shortest = 1.2, Timeout = 4.5;
        public const int Enough = 15, AtLeast = 8;
        public const float GoodDegrees = 1.5f, OkDegrees = 3f;
        const float Still = 0.012f, Moved = 0.035f; // picture widths between two pictures

        static readonly float[] NineYaw = { 0, -15, 0, 15, 15, 15, 0, -15, -15 };
        static readonly float[] NinePitch = { 0, 10, 10, 10, 0, -10, -10, -10, 0 };
        static readonly float[] CheckYaw = { 8, -10, 10, -8, 0 };
        static readonly float[] CheckPitch = { 5, -6, -6, 6, 0 };
        static readonly float[] OneYaw = { 0 }, OnePitch = { 0 };

        sealed class Eye
        {
            public readonly CalibrationCollector Collector = new CalibrationCollector();
            public readonly CalibrationSample[] Samples = new CalibrationSample[9];
            public int Count;
            public long Serial;
            public bool HasLast;
            public float LastU, LastV;
            public EyeCalibration Current;
        }

        readonly float[] yaws, pitches;
        readonly Eye[] eyes = { new Eye(), new Eye() };
        readonly float[] checkErrors = new float[120];
        readonly float[] dotErrors = new float[5];
        int checkCount, dotsMeasured;
        double started = -1, lastPicture = double.MinValue;

        public DotRunKind Kind { get; }
        public int Index { get; private set; }
        public int Dots => yaws.Length;
        public bool Done { get; private set; }
        public bool Success { get; private set; }
        public float Yaw => yaws[Math.Min(Index, yaws.Length - 1)];
        public float Pitch => pitches[Math.Min(Index, yaws.Length - 1)];
        /// <summary>Degrees, when done and successful (calibration and check).</summary>
        public float ErrorDegrees { get; private set; }
        public string Message { get; private set; } = "";
        /// <summary>The new calibration (calibrate and quick fix, when successful). An eye may be null.</summary>
        public EyeCalibration Left { get; private set; }
        public EyeCalibration Right { get; private set; }

        /// <param name="left">The calibration in use now, for the quick fix.</param>
        public DotRun(DotRunKind kind, EyeCalibration left = null, EyeCalibration right = null)
        {
            Kind = kind;
            yaws = kind == DotRunKind.Calibrate ? NineYaw : kind == DotRunKind.Check ? CheckYaw : OneYaw;
            pitches = kind == DotRunKind.Calibrate ? NinePitch : kind == DotRunKind.Check ? CheckPitch : OnePitch;
            eyes[0].Current = left;
            eyes[1].Current = right;
        }

        public void Update(double now, in EyeSnapshot left, in EyeSnapshot right, in GazeSample gaze)
        {
            if (Done) return;
            if (started < 0) Begin(now, left, right);
            double t = now - started;
            bool settled = t >= Settle;
            Take(eyes[0], left, settled);
            Take(eyes[1], right, settled);
            if (Kind == DotRunKind.Check && settled && gaze.Valid && !gaze.Gaze.Holding && gaze.PictureTime > lastPicture &&
                checkCount < checkErrors.Length)
            {
                lastPicture = gaze.PictureTime;
                float dy = gaze.Gaze.Yaw - Yaw, dp = gaze.Gaze.Pitch - Pitch;
                checkErrors[checkCount++] = (float)Math.Sqrt(dy * dy + dp * dp);
            }
            if (t < Shortest || (t < Timeout && !Full(t))) return;

            Keep();
            Index++;
            if (Index < Dots) Begin(now, left, right);
            else Finish();
        }

        bool Full(double t)
        {
            if (Kind == DotRunKind.Check) return checkCount >= Enough;
            int l = eyes[0].Collector.Count, r = eyes[1].Collector.Count;
            if (l >= Enough && r >= Enough) return true;
            // One eye alone is enough when the other has shown nothing for a while.
            return t > 2 && ((l >= Enough && r == 0) || (r >= Enough && l == 0));
        }

        void Begin(double now, in EyeSnapshot left, in EyeSnapshot right)
        {
            started = now;
            checkCount = 0;
            eyes[0].Collector.Clear();
            eyes[1].Collector.Clear();
            eyes[0].HasLast = eyes[1].HasLast = false;
            eyes[0].Serial = left.Serial;
            eyes[1].Serial = right.Serial;
        }

        static void Take(Eye eye, in EyeSnapshot s, bool settled)
        {
            if (s.Serial == eye.Serial) return;
            eye.Serial = s.Serial;
            if (!settled || s.Lid != LidState.Open || !s.Pupil.Found) { eye.HasLast = false; return; }
            EyeCalibration.Normalise(s.Pupil.X, s.Pupil.Y, s.Width, s.Height, out var u, out var v);
            float moved = eye.HasLast ? (float)Math.Sqrt((u - eye.LastU) * (u - eye.LastU) + (v - eye.LastV) * (v - eye.LastV)) : 1;
            bool first = !eye.HasLast;
            eye.HasLast = true;
            eye.LastU = u;
            eye.LastV = v;
            if (!first && moved > Moved) eye.Collector.Clear();
            else if (moved < Still) eye.Collector.Add(s.Pupil, s.Width, s.Height);
        }

        void Keep()
        {
            if (Kind == DotRunKind.Check)
            {
                if (checkCount < AtLeast) return;
                Array.Sort(checkErrors, 0, checkCount);
                dotErrors[dotsMeasured++] = checkErrors[checkCount / 2];
                return;
            }
            foreach (var eye in eyes)
                if (eye.Collector.TryGet(Yaw, Pitch, out var sample, AtLeast)) eye.Samples[eye.Count++] = sample;
        }

        void Finish()
        {
            Done = true;
            if (Kind == DotRunKind.Calibrate) FinishCalibration();
            else if (Kind == DotRunKind.QuickFix) FinishQuickFix();
            else FinishCheck();
        }

        void FinishCalibration()
        {
            float sum = 0;
            int n = 0;
            if (EyeCalibration.TryFit(eyes[0].Samples, eyes[0].Count, out var l) && l.ErrorDegrees <= OkDegrees)
            {
                Left = l; sum += l.ErrorDegrees; n++;
            }
            if (EyeCalibration.TryFit(eyes[1].Samples, eyes[1].Count, out var r) && r.ErrorDegrees <= OkDegrees)
            {
                Right = r; sum += r.ErrorDegrees; n++;
            }
            Success = n > 0;
            if (!Success) { Message = "Try again: I could not follow your eyes well enough"; return; }
            ErrorDegrees = sum / n;
            Message = (ErrorDegrees <= GoodDegrees ? "Good, about " : "OK, about ") + Degrees(ErrorDegrees) +
                      (n == 1 ? (Left != null ? " (left eye only)" : " (right eye only)") : "");
        }

        void FinishQuickFix()
        {
            Left = Corrected(eyes[0]);
            Right = Corrected(eyes[1]);
            Success = Left != null || Right != null;
            Message = Success ? "Quick fix done" : "Quick fix failed: calibrate again";
        }

        // Works on a copy, because the worker thread is using the current one. A failed eye keeps what it had.
        static EyeCalibration Corrected(Eye eye)
        {
            if (eye.Current == null || eye.Count == 0 || !EyeCalibration.TryParse(eye.Current.Serialize(), out var copy))
                return null;
            return copy.TryCorrect(eye.Samples[0].U, eye.Samples[0].V, eye.Samples[0].Yaw, eye.Samples[0].Pitch) ? copy : null;
        }

        void FinishCheck()
        {
            if (dotsMeasured < 3) { Message = "Check failed: eyes not seen"; return; }
            float sum = 0;
            for (int i = 0; i < dotsMeasured; i++) sum += dotErrors[i];
            ErrorDegrees = sum / dotsMeasured;
            Success = true;
            Message = "Off by about " + Degrees(ErrorDegrees) +
                      (ErrorDegrees <= OkDegrees ? ": good enough" : ": try Quick fix");
        }

        public static string Degrees(float degrees)
        {
            if (degrees < 0.75f) return "half a degree";
            int n = (int)Math.Round(degrees);
            return n <= 1 ? "1 degree" : n + " degrees";
        }
    }
}
