using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>One launchable app. Names stay on the phone and are never logged.</summary>
    public struct AppEntry
    {
        public readonly string Package;
        public readonly string Label;
        public AppEntry(string package, string label) { Package = package; Label = label; }
    }

    /// <summary>The launcher's list: parsing the phone's answer, sorting by name, recently opened first. Pure.</summary>
    public static class AppList
    {
        public const int MaxRecent = 8;

        public static List<AppEntry> Parse(string lines)
        {
            var result = new List<AppEntry>();
            var seen = new HashSet<string>();
            if (string.IsNullOrEmpty(lines)) return result;
            foreach (string line in lines.Split('\n'))
            {
                int tab = line.IndexOf('\t');
                if (tab <= 0) continue;
                string package = line.Substring(0, tab);
                if (!InputRules.IsPackageName(package) || !seen.Add(package)) continue;
                string label = line.Substring(tab + 1).Trim();
                result.Add(new AppEntry(package, label.Length == 0 ? package : label));
            }
            return result;
        }

        /// <summary>Recently opened apps first (newest first), then everything else by name.</summary>
        public static List<AppEntry> Order(List<AppEntry> apps, IList<string> recent)
        {
            var sorted = new List<AppEntry>(apps);
            sorted.Sort((a, b) =>
            {
                int ra = Rank(recent, a.Package), rb = Rank(recent, b.Package);
                if (ra != rb) return ra.CompareTo(rb);
                int c = string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase);
                return c != 0 ? c : string.CompareOrdinal(a.Package, b.Package);
            });
            return sorted;
        }

        private static int Rank(IList<string> recent, string package)
        {
            int i = recent == null ? -1 : recent.IndexOf(package);
            return i < 0 ? int.MaxValue : i;
        }

        public static List<string> ReadRecent(string stored)
        {
            var list = new List<string>();
            if (string.IsNullOrEmpty(stored)) return list;
            foreach (string p in stored.Split(','))
                if (InputRules.IsPackageName(p) && !list.Contains(p) && list.Count < MaxRecent) list.Add(p);
            return list;
        }

        /// <summary>The stored text after <paramref name="package"/> was opened.</summary>
        public static string AddRecent(string stored, string package)
        {
            var list = ReadRecent(stored);
            list.Remove(package);
            list.Insert(0, package);
            if (list.Count > MaxRecent) list.RemoveRange(MaxRecent, list.Count - MaxRecent);
            return string.Join(",", list.ToArray());
        }
    }

    /// <summary>What may be sent to an app. The shell service checks the same rules again (Limits.java).</summary>
    public static class InputRules
    {
        public const int MaxText = 256;
        public const int KeyBack = 4, KeyLeft = 21, KeyRight = 22, KeyEnter = 66, KeyBackspace = 67;

        public static bool IsPackageName(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 200) return false;
            bool start = true;
            int dots = 0;
            foreach (char c in s)
            {
                if (c == '.') { if (start) return false; start = true; dots++; continue; }
                bool letter = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');
                if (!letter && (start || !(c == '_' || (c >= '0' && c <= '9')))) return false;
                start = false;
            }
            return dots > 0 && !start;
        }

        public static bool IsAllowedKey(int k)
        {
            return k == KeyBack || (k >= 7 && k <= 16) || (k >= 19 && k <= 23) || (k >= 29 && k <= 56) || k == 61 || k == 62
                || (k >= 66 && k <= 77) || k == 81 || k == 92 || k == 93 || k == 111 || k == 112 || k == 122 || k == 123;
        }

        /// <summary>
        /// Up to 256 characters and no control characters except newline, tab and backspace. Whether a character has a key
        /// is the phone's business: it types what it can and says when some were left out.
        /// </summary>
        public static bool IsTypeable(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxText) return false;
            foreach (char c in s)
                if (char.IsControl(c) && c != '\n' && c != '\t' && c != '\b') return false;
            return true;
        }
    }

    /// <summary>Sizes, placement, moving, resizing, which window to replace and how often to redraw. Pure.</summary>
    public static class WindowMath
    {
        public const int MaxWindows = 3;
        /// <summary>Every app sees the same screen: 1280 x 800 at 240 dpi (853 x 533 dp, so text stays large enough).</summary>
        public const int PixelWidth = 1280, PixelHeight = 800, Dpi = 240;
        public const float MinDistance = 1f, MaxDistance = 3f, DefaultDistance = 2f;
        public const float MaxPitch = 40f;
        public const float ViewAngle = 65f;
        public static readonly float[] Widths = { 1.0f, 1.4f, 1.8f };
        public const int DefaultSize = 1;
        private static readonly float[] SlotYaw = { 0f, -46f, 46f };

        public static float Width(int size) { return Widths[Mathf.Clamp(size, 0, Widths.Length - 1)]; }
        public static float Height(float width) { return width * PixelHeight / PixelWidth; }
        public static int NextSize(int size) { return (size + 1) % Widths.Length; }

        public static float Yaw(Vector3 forward)
        {
            if (forward.x * forward.x + forward.z * forward.z < 1e-6f) return 0f;
            return Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg;
        }

        /// <summary>Where window number <paramref name="slot"/> opens: in front, left or right, upright and facing the head.</summary>
        public static void SlotPose(int slot, Vector3 head, Vector3 headForward, out Vector3 position, out Quaternion rotation)
        {
            float yaw = Yaw(headForward) + SlotYaw[Mathf.Clamp(slot, 0, SlotYaw.Length - 1)];
            rotation = Quaternion.Euler(0f, yaw, 0f);
            position = head + rotation * Vector3.forward * DefaultDistance + Vector3.down * 0.05f;
        }

        /// <summary>A window being moved sits where the head looks (height limited), at <paramref name="distance"/>, upright.</summary>
        public static void MovePose(Vector3 head, Vector3 headForward, float distance, out Vector3 position, out Quaternion rotation)
        {
            float yaw = Yaw(headForward);
            float pitch = Mathf.Asin(Mathf.Clamp(headForward.normalized.y, -1f, 1f)) * Mathf.Rad2Deg;
            pitch = Mathf.Clamp(pitch, -MaxPitch, MaxPitch);
            float d = Mathf.Clamp(distance, MinDistance, MaxDistance);
            position = head + Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward * d;
            rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        public static float ClampDistance(float d) { return Mathf.Clamp(d, MinDistance, MaxDistance); }

        /// <summary>The index of the window used longest ago (to replace when all are taken).</summary>
        public static int Oldest(IList<float> lastUsed)
        {
            int best = 0;
            for (int i = 1; i < lastUsed.Count; i++) if (lastUsed[i] < lastUsed[best]) best = i;
            return best;
        }

        /// <summary>
        /// Redraw a window every N frames: every frame when looked at, every 2nd when in view, every 6th when out of view or
        /// behind; heat steps 2-3 double that, step 4 triples it.
        /// </summary>
        public static int UpdateInterval(bool focused, float angleDegrees, int heatLevel)
        {
            int interval = focused ? 1 : angleDegrees <= ViewAngle ? 2 : 6;
            return interval * (1 + Mathf.Max(0, heatLevel) / 2);
        }
    }

    /// <summary>
    /// A pinch on a window: a release without moving is a tap; moving past a small distance becomes a finger drag (scroll).
    /// Feed it the hand's movement converted to window pixels (y down). No allocation.
    /// </summary>
    public sealed class PinchTouch
    {
        public const float SlopPixels = 40f;
        private float _ax, _ay, _x, _y;

        public bool Active { get; private set; }
        public bool Dragging { get; private set; }
        public float AnchorX { get { return _ax; } }
        public float AnchorY { get { return _ay; } }

        public void Begin(float x, float y) { _ax = _x = x; _ay = _y = y; Active = true; Dragging = false; }

        /// <summary>Returns the number of events to send (0 to 2): <paramref name="first"/>, then <paramref name="second"/>.</summary>
        public int Move(float dx, float dy, out TouchOp first, out TouchOp second)
        {
            first = second = default(TouchOp);
            if (!Active) return 0;
            float x = Mathf.Clamp(_ax + dx, 0f, WindowMath.PixelWidth - 1), y = Mathf.Clamp(_ay + dy, 0f, WindowMath.PixelHeight - 1);
            if (!Dragging)
            {
                if (dx * dx + dy * dy < SlopPixels * SlopPixels) return 0;
                Dragging = true;
                _x = x; _y = y;
                first = new TouchOp(0, _ax, _ay);
                second = new TouchOp(2, x, y);
                return 2;
            }
            if (x == _x && y == _y) return 0;
            _x = x; _y = y;
            first = new TouchOp(2, x, y);
            return 1;
        }

        /// <summary>The pinch opened. True when it was a tap (at the anchor); otherwise <paramref name="up"/> lifts the drag (if any).</summary>
        public bool End(out TouchOp up, out bool hasUp)
        {
            up = new TouchOp(1, _x, _y);
            hasUp = Active && Dragging;
            bool tap = Active && !Dragging;
            Active = Dragging = false;
            return tap;
        }
    }

    public enum WindowState { Connecting, Opening, Starting, Live, Failed }

    /// <summary>
    /// What one window is doing and what it tells the user. Feed it the helper's answers; it never touches the scene.
    /// </summary>
    public sealed class WindowSession
    {
        public const float ConnectTimeout = 15f, StartTimeout = 25f, NoPictureSeconds = 8f, EmptySeconds = 4f;
        public const string SecureText = "This app does not allow being shown here";
        public const string ClosedText = "The app closed itself, or did not open in this window. Close it and try again.";
        public const string LostText = "Shizuku stopped. Start it again, then close this window and reopen the app.";

        public WindowState State { get; private set; }
        private string _failure = string.Empty;
        private bool _secure, _noPicture;
        private float _since, _emptySince = -1f;

        public WindowSession(float now) { State = WindowState.Connecting; _since = now; }

        /// <summary>The text to show in the window; empty when the app is showing normally.</summary>
        public string Message
        {
            get
            {
                if (State == WindowState.Failed) return _failure;
                if (State != WindowState.Live) return "Opening...";
                if (_secure) return SecureText;
                return _noPicture ? "No picture yet. The app may not allow being shown here." : string.Empty;
            }
        }

        public void Fail(string why) { if (State != WindowState.Failed) { State = WindowState.Failed; _failure = why; } }
        public void Opening(float now) { if (State == WindowState.Connecting) { State = WindowState.Opening; _since = now; } }

        /// <summary>The answer to "open the virtual screen". True when the app should now be started.</summary>
        public bool Opened(string wire)
        {
            if (State != WindowState.Opening) return false;
            if (!IsOk(wire)) { Fail("Could not make a screen for this window: " + Text(wire)); return false; }
            State = WindowState.Starting;
            return true;
        }

        public void Started(string wire, float now)
        {
            if (State != WindowState.Starting) return;
            if (!IsOk(wire))
            {
                string t = Text(wire);
                Fail(t.IndexOf("brought to the front", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "This app is already open on the phone. Swipe it away in recent apps, then try again."
                    : "This app would not open here: " + t);
                return;
            }
            State = WindowState.Live;
            _since = now;
        }

        /// <summary>The answer to a probe, "tasks=N;secure=N". -1 and unreadable answers change nothing.</summary>
        public void Probed(string answer, float now)
        {
            if (State != WindowState.Live || string.IsNullOrEmpty(answer)) return;
            int tasks = Value(answer, "tasks="), secure = Value(answer, "secure=");
            if (secure >= 0) _secure = secure == 1;
            if (tasks < 0) return;
            if (tasks > 0) { _emptySince = -1f; return; }
            if (_emptySince < 0f) _emptySince = now;
            else if (now - _emptySince >= EmptySeconds) Fail(ClosedText);
        }

        public void Tick(float now, int framesDrawn)
        {
            if (State == WindowState.Connecting && now - _since > ConnectTimeout) Fail("The Shizuku helper did not answer. Restart Shizuku and try again.");
            else if ((State == WindowState.Opening || State == WindowState.Starting) && now - _since > StartTimeout) Fail("The app did not open in time. Close this window and try again.");
            else if (State == WindowState.Live) _noPicture = framesDrawn == 0 && now - _since > NoPictureSeconds;
        }

        private static int Value(string s, string key)
        {
            int i = s.IndexOf(key, StringComparison.Ordinal);
            if (i < 0) return -1;
            i += key.Length;
            int end = s.IndexOf(';', i);
            int v;
            return int.TryParse(end < 0 ? s.Substring(i) : s.Substring(i, end - i), out v) ? v : -1;
        }

        // "step:state:text"
        private static bool IsOk(string wire) { return wire != null && wire.IndexOf(":ok:", StringComparison.Ordinal) == 1; }

        /// <summary>The message part of a "step:state:text" answer.</summary>
        public static string Text(string wire)
        {
            if (string.IsNullOrEmpty(wire)) return "no answer";
            string[] parts = wire.Split(new[] { ':' }, 3);
            return parts.Length == 3 ? parts[2] : wire;
        }
    }
}
