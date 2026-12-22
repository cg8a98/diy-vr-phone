using System;

namespace DiyVr.Eyes
{
    /// <summary>The latest from one eye, ready to be combined.</summary>
    public struct EyeReading
    {
        public bool Usable;          // calibrated and the lid is open
        public float Yaw, Pitch;     // degrees
        public float Confidence;
        public float ErrorDegrees;   // of this eye's calibration
        public double Time;          // seconds, the caller's clock
    }

    /// <summary>Where the wearer looks, relative to straight ahead in the headset.</summary>
    public struct GazeEstimate
    {
        public float Yaw, Pitch;     // degrees, right and up positive
        public float X, Y, Z;        // the same as a unit direction: right, up, ahead
        public float Confidence;     // 0..1
        public bool Lost;            // nothing to go by: ignore the direction
        public bool Holding;         // a blink: this is the last good direction
        public bool LeftUsed, RightUsed;
    }

    /// <summary>
    /// The 1 euro filter (Casiez, Roussel, Vogel, CHI 2012) on two angles together, plus a clean jump when the eye
    /// really moves far, so it is steady while looking still and quick when looking elsewhere.
    /// </summary>
    public sealed class GazeFilter
    {
        public float MinCutoff = 0.7f;   // Hz while still
        public float Beta = 0.08f;       // Hz added per degree per second
        public float SpeedCutoff = 2f;   // Hz
        public float Jump = 3f;          // degrees

        bool started, jumping;
        float yaw, pitch, speedYaw, speedPitch, jumpYaw, jumpPitch;
        double time;

        public float Yaw => yaw;
        public float Pitch => pitch;

        public void Reset() => started = false;

        static float Alpha(float cutoff, float dt) => 1 / (1 + 1 / (2 * (float)Math.PI * cutoff * dt));

        static float Distance(float a, float b) => (float)Math.Sqrt(a * a + b * b);

        public void Add(double now, float y, float p)
        {
            float dt = (float)(now - time);
            if (!started)
            {
                started = true;
                yaw = y; pitch = p; speedYaw = speedPitch = 0; jumping = false; time = now;
                return;
            }
            if (dt <= 0) return;
            time = now;
            if (Distance(y - yaw, p - pitch) > Jump)
            {
                // Jump only when two pictures in a row agree, so one wrong picture does not throw the pointer.
                if (jumping && Distance(y - jumpYaw, p - jumpPitch) < Jump)
                {
                    yaw = y; pitch = p; speedYaw = speedPitch = 0; jumping = false;
                    return;
                }
                jumping = true; jumpYaw = y; jumpPitch = p;
                return;
            }
            jumping = false;
            float a = Alpha(SpeedCutoff, dt);
            speedYaw += a * ((y - yaw) / dt - speedYaw);
            speedPitch += a * ((p - pitch) / dt - speedPitch);
            float b = Alpha(MinCutoff + Beta * Distance(speedYaw, speedPitch), dt);
            yaw += b * (y - yaw);
            pitch += b * (p - pitch);
        }
    }

    /// <summary>Combines both eyes, carries on with one, holds through blinks, and says when it has lost them.</summary>
    public sealed class GazeEstimator
    {
        const double Stale = 0.15;           // a reading older than this is not used
        public double HoldSeconds = 0.5;

        readonly GazeFilter filter = new GazeFilter();
        float apartYaw, apartPitch, leftShare = 0.5f, confidence;
        bool apartKnown, have;
        double lastGood, lastLeft = double.MinValue, lastRight = double.MinValue;
        GazeEstimate current;

        public GazeFilter Filter => filter;

        public void Reset()
        {
            filter.Reset();
            have = apartKnown = false;
            leftShare = 0.5f;
            lastLeft = lastRight = double.MinValue;
            current = default;
        }

        public GazeEstimate Update(double now, in EyeReading left, in EyeReading right)
        {
            bool l = left.Usable && now - left.Time <= Stale, r = right.Usable && now - right.Time <= Stale;
            if (!l && !r) return Hold(now);
            bool fresh = (l && left.Time > lastLeft) || (r && right.Time > lastRight);
            if (!fresh && have)
            {
                current.Holding = false;
                return current;
            }
            if (l) lastLeft = left.Time;
            if (r) lastRight = right.Time;

            float wl = l ? Weight(left) : 0, wr = r ? Weight(right) : 0;
            float yaw, pitch;
            // Two eyes that suddenly disagree widely: believe the surer one.
            if (l && r && apartKnown && (Math.Abs(left.Yaw - right.Yaw - apartYaw) > 8 ||
                                         Math.Abs(left.Pitch - right.Pitch - apartPitch) > 8))
            {
                if (wl >= wr) r = false; else l = false;
            }
            if (l && r)
            {
                leftShare = wl / (wl + wr);
                yaw = leftShare * left.Yaw + (1 - leftShare) * right.Yaw;
                pitch = leftShare * left.Pitch + (1 - leftShare) * right.Pitch;
                float a = apartKnown ? 0.05f : 1;
                apartYaw += a * (left.Yaw - right.Yaw - apartYaw);
                apartPitch += a * (left.Pitch - right.Pitch - apartPitch);
                apartKnown = true;
                confidence = Math.Max(left.Confidence, right.Confidence);
            }
            else if (l)
            {
                // Allow for the usual difference between the eyes, so losing one does not make the gaze jump.
                yaw = left.Yaw - (apartKnown ? (1 - leftShare) * apartYaw : 0);
                pitch = left.Pitch - (apartKnown ? (1 - leftShare) * apartPitch : 0);
                confidence = 0.75f * left.Confidence;
            }
            else
            {
                yaw = right.Yaw + (apartKnown ? leftShare * apartYaw : 0);
                pitch = right.Pitch + (apartKnown ? leftShare * apartPitch : 0);
                confidence = 0.75f * right.Confidence;
            }

            filter.Add(Math.Max(l ? left.Time : double.MinValue, r ? right.Time : double.MinValue), yaw, pitch);
            have = true;
            lastGood = now;
            current = Make(filter.Yaw, filter.Pitch, confidence);
            current.LeftUsed = l;
            current.RightUsed = r;
            return current;
        }

        static float Weight(in EyeReading e)
        {
            float error = e.ErrorDegrees + 0.5f;
            return Math.Max(0.01f, e.Confidence) / (error * error);
        }

        GazeEstimate Hold(double now)
        {
            double age = now - lastGood;
            if (!have || age > HoldSeconds)
            {
                have = false;
                filter.Reset();
                current = Make(current.Yaw, current.Pitch, 0);
                current.Lost = true;
                return current;
            }
            current = Make(current.Yaw, current.Pitch, confidence * (float)(1 - age / HoldSeconds));
            current.Holding = true;
            return current;
        }

        static GazeEstimate Make(float yaw, float pitch, float confidence)
        {
            double a = yaw * Math.PI / 180, b = pitch * Math.PI / 180;
            return new GazeEstimate
            {
                Yaw = yaw, Pitch = pitch, Confidence = confidence,
                X = (float)(Math.Cos(b) * Math.Sin(a)), Y = (float)Math.Sin(b), Z = (float)(Math.Cos(b) * Math.Cos(a)),
            };
        }
    }
}
