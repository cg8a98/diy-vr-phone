using System;
using System.Collections.Generic;
using DiyVr.AppWindows;
using UnityEngine;

namespace DiyVr.BigScreen
{
    /// <summary>What the virtual controller reports. A value type, so comparing and copying costs no garbage.</summary>
    public struct PadState : IEquatable<PadState>
    {
        // Bits follow the HID button numbers of PadReport.java (Linux BTN_GAMEPAD order).
        public const int A = 1 << 0, B = 1 << 1, X = 1 << 3, Y = 1 << 4, LeftShoulder = 1 << 6, RightShoulder = 1 << 7,
            Select = 1 << 10, Start = 1 << 11, LeftStick = 1 << 13, RightStick = 1 << 14;

        public int Buttons, Hat, Lx, Ly, Rx, Ry, Lt, Rt;

        /// <summary>Sticks -1..1 with up positive (as Unity reads them); HID wants down positive.</summary>
        public void SetSticks(Vector2 left, Vector2 right)
        {
            Lx = Axis(left.x); Ly = Axis(-left.y);
            Rx = Axis(right.x); Ry = Axis(-right.y);
        }

        public void SetTriggers(float left, float right) { Lt = Trigger(left); Rt = Trigger(right); }

        public static int Axis(float v) { return float.IsNaN(v) ? 0 : Mathf.RoundToInt(Mathf.Clamp(v, -1f, 1f) * 32767f); }

        public static int Trigger(float v) { return float.IsNaN(v) ? 0 : Mathf.RoundToInt(Mathf.Clamp01(v) * 32767f); }

        /// <summary>HID hat: 0 centred, then 1 = up, clockwise to 8 = up-left.</summary>
        public static int HatValue(bool up, bool down, bool left, bool right)
        {
            if (up) return left ? 8 : right ? 2 : 1;
            if (down) return left ? 6 : right ? 4 : 5;
            return left ? 7 : right ? 3 : 0;
        }

        /// <summary>Nothing pressed, sticks and triggers roughly at rest.</summary>
        public bool AtRest
        {
            get { return Buttons == 0 && Hat == 0 && Lt < 4000 && Rt < 4000; }
        }

        public bool Equals(PadState o)
        {
            return Buttons == o.Buttons && Hat == o.Hat && Lx == o.Lx && Ly == o.Ly && Rx == o.Rx && Ry == o.Ry && Lt == o.Lt && Rt == o.Rt;
        }
    }

    /// <summary>
    /// START while the game has the controller: it is never passed on while held. Let go early and the game gets one short
    /// press; hold 2 seconds and the controller comes back to the app, and the game never sees it.
    /// </summary>
    public sealed class StartHold
    {
        public const float HoldSeconds = 2f, TapSeconds = 0.1f;
        private float _held, _tap;
        private bool _fired;

        /// <summary>True on the frame the 2 seconds are reached.</summary>
        public bool Fired { get; private set; }
        /// <summary>True while the game should see START pressed.</summary>
        public bool SendStart { get { return _tap > 0f; } }

        public void Update(bool down, float dt)
        {
            dt = Mathf.Min(dt, 0.1f); // a hitch must not count as holding
            Fired = false;
            if (_tap > 0f) _tap -= dt;
            if (down)
            {
                _held += dt;
                if (!_fired && _held >= HoldSeconds) { _fired = true; Fired = true; }
                return;
            }
            if (_held > 0f && !_fired) _tap = TapSeconds;
            _held = 0f;
            _fired = false;
        }

        public void Reset() { _held = _tap = 0f; _fired = false; Fired = false; }
    }

    public enum BigScreenState { Off, Waiting, Opening, Starting, Live, Problem }

    /// <summary>Where the session is, and who has the controller: the pointer (our app) or the game.</summary>
    public sealed class BigScreenMachine
    {
        public const float ProbeGraceSeconds = 6f, StepTimeoutSeconds = 20f;
        public const string TimeoutText = "The screen did not open in time. Choose Restart.";
        private float _timedFrom;
        public const string NoPictureText = "The app has not drawn a picture yet. Look for its message on the phone.";

        public BigScreenState State { get; private set; }
        public bool GameHasController { get; private set; }
        /// <summary>One readable line; empty when all is well.</summary>
        public string Message { get; private set; }
        private float _since;
        private int _gone;

        public BigScreenMachine() { Message = string.Empty; }

        public void Open() { Set(BigScreenState.Waiting, "Getting ready..."); }

        /// <summary>Waiting: <paramref name="gate"/> is AppWindows.Readiness.</summary>
        public void Gate(string gate)
        {
            if (State != BigScreenState.Waiting) return;
            Message = gate == "ready" ? "Opening the screen..."
                : gate == "needs permission" ? "Allow DiyVR in the Shizuku question on the phone."
                : gate == "start Shizuku" ? "Start Shizuku on the phone (after each restart)."
                : "Install and start the Shizuku app first.";
        }

        public void Opening() { if (State == BigScreenState.Waiting) Set(BigScreenState.Opening, "Opening the screen..."); }

        /// <summary>Answers from the helper, "step:ok:text" or "step:fail:why". True when the app should be started now.</summary>
        public bool Opened(string wire)
        {
            if (State != BigScreenState.Opening) return false;
            if (!Ok(wire)) { Fail("The screen could not be made: " + Text(wire)); return false; }
            Set(BigScreenState.Starting, "Starting the app...");
            return true;
        }

        public void Started(string wire, float now)
        {
            if (State != BigScreenState.Starting) return;
            if (!Ok(wire)) { Fail("The app did not start: " + Text(wire)); return; }
            Set(BigScreenState.Live, string.Empty);
            _since = now;
            _gone = 0;
        }

        public void Frames(int frames, float now)
        {
            if (State != BigScreenState.Live) return;
            if (frames > 0) { if (Message == NoPictureText) Message = string.Empty; }
            else if (now - _since > ProbeGraceSeconds && Message.Length == 0) Message = NoPictureText;
        }

        /// <summary>"tasks=N;secure=N;pad=N". Two empty answers in a row mean the app is gone.</summary>
        public void Probed(string probe, float now)
        {
            if (State != BigScreenState.Live || probe == null || now - _since < ProbeGraceSeconds) return;
            if (GameHasController && probe.Contains("pad=0")) TakeBack("The virtual controller stopped. Give it to the game again.");
            if (probe.StartsWith("tasks=0;") || probe.StartsWith("tasks=-1;")) _gone++; else _gone = 0;
            if (_gone >= 2) Fail("The streaming app closed, or the screen was lost. Choose Restart.");
        }

        public bool GiveToGame()
        {
            if (State != BigScreenState.Live || GameHasController) return false;
            GameHasController = true;
            Message = string.Empty;
            return true;
        }

        public void TakeBack(string why = "")
        {
            if (!GameHasController) return;
            GameHasController = false;
            Message = why;
        }

        /// <summary>The virtual controller could not be made.</summary>
        public void PadAnswer(string wire) { if (!Ok(wire)) TakeBack(Text(wire)); }

        public void Fail(string message)
        {
            if (State == BigScreenState.Off) return;
            GameHasController = false;
            Set(BigScreenState.Problem, message);
        }

        public void Close() { GameHasController = false; Set(BigScreenState.Off, string.Empty); }

        /// <summary>Opening and starting may each take this long, no longer.</summary>
        public void Tick(float now)
        {
            if (State != BigScreenState.Opening && State != BigScreenState.Starting) return;
            if (_timedFrom < 0f) _timedFrom = now;
            else if (now - _timedFrom > StepTimeoutSeconds) Fail(TimeoutText);
        }

        private void Set(BigScreenState state, string message) { State = state; Message = message; _timedFrom = -1f; }

        public static bool Ok(string wire) { return wire != null && wire.Contains(":ok:"); }

        public static string Text(string wire)
        {
            if (string.IsNullOrEmpty(wire)) return "no answer";
            string[] parts = wire.Split(new[] { ':' }, 3);
            return parts.Length == 3 ? parts[2] : wire;
        }
    }

    /// <summary>Where the screen is and how big, in metres, and where the gaze hits it in pixels. Pure.</summary>
    public static class BigScreenGeometry
    {
        public const int PixelWidth = 1920, PixelHeight = 1080;
        public const float MinAngle = 40f, MaxAngle = 90f, DefaultAngle = 60f;
        public const float MinDistance = 2f, MaxDistance = 4f, DefaultDistance = 2.75f;
        public const float MinLift = -0.6f, MaxLift = 0.8f;
        public const float GentleCurve = 0.5f;

        public static float ClampAngle(float a) { return Mathf.Clamp(a, MinAngle, MaxAngle); }
        public static float ClampDistance(float d) { return Mathf.Clamp(d, MinDistance, MaxDistance); }
        public static float ClampLift(float h) { return Mathf.Clamp(h, MinLift, MaxLift); }

        /// <summary>Width of a flat screen that fills this angle from this far away.</summary>
        public static float Width(float angle, float distance) { return 2f * distance * Mathf.Tan(angle * 0.5f * Mathf.Deg2Rad); }

        public static float Height(float width) { return width * PixelHeight / PixelWidth; }

        /// <summary>
        /// A point of the screen (local space: viewer at the origin, screen middle at z = distance, y = 0) to display pixels,
        /// (0,0) top left. False outside the picture.
        /// </summary>
        public static bool ToPixel(Vector3 local, float width, float distance, float curvature, out float px, out float py)
        {
            float x = local.x;
            float r = curvature < 0.001f ? 0f : distance / curvature;
            if (r > 0f) x = Mathf.Atan2(local.x, local.z - (distance - r)) * r;
            float u = x / width + 0.5f, v = local.y / Height(width) + 0.5f;
            px = Mathf.Clamp(u * PixelWidth, 0f, PixelWidth - 1);
            py = Mathf.Clamp((1f - v) * PixelHeight, 0f, PixelHeight - 1);
            return u >= 0f && u <= 1f && v >= 0f && v <= 1f;
        }
    }

    /// <summary>The settings panel hides when it has not been looked at for a while.</summary>
    public sealed class AutoHide
    {
        public const float Seconds = 6f;
        private float _until;

        public void Show(float now) { _until = now + Seconds; }
        public void Hide() { _until = 0f; }
        public bool Visible(bool lookedAt, float now)
        {
            if (lookedAt) Show(now);
            return now < _until;
        }
    }

    /// <summary>The picker's order: apps that look like game streaming first, then the rest by name.</summary>
    public static class StreamApps
    {
        private static readonly string[] Known =
            { "nightjar", "moonlight", "com.limelight", "artemis", "steam link", "steamlink", "parsec", "rubylight", "chiaki", "psplay", "xbplay", "remote play" };

        public static bool LooksLikeStreaming(AppEntry app)
        {
            string text = (app.Package + " " + app.Label).ToLowerInvariant();
            for (int i = 0; i < Known.Length; i++)
                if (text.Contains(Known[i])) return true;
            return false;
        }

        public static List<AppEntry> Order(List<AppEntry> apps)
        {
            var byName = AppList.Order(apps, new List<string>());
            var result = new List<AppEntry>(byName.Count);
            foreach (var a in byName) if (LooksLikeStreaming(a)) result.Add(a);
            foreach (var a in byName) if (!LooksLikeStreaming(a)) result.Add(a);
            return result;
        }
    }
}
