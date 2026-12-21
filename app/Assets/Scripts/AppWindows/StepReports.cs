using System;

namespace DiyVr.AppWindows
{
    public enum StepState { Pending = 0, Wait = 1, Ok = 2, Fail = 3 }

    /// <summary>One line of the trial's checklist: which step, how it went, and the reason in plain words.</summary>
    public struct StepReport
    {
        public int Step;
        public StepState State;
        public string Text;

        public StepReport(int step, StepState state, string text) { Step = step; State = state; Text = text ?? string.Empty; }
    }

    /// <summary>
    /// Parses the strings the Java side sends: "step:state:text" (state ok, fail, wait; the text may contain colons) and
    /// "key=value;key=value" for the Shizuku state. Never throws; bad input gives false.
    /// </summary>
    public static class StepWire
    {
        public static bool TryParse(string wire, out StepReport report)
        {
            report = default(StepReport);
            if (string.IsNullOrEmpty(wire)) return false;
            int a = wire.IndexOf(':');
            if (a <= 0) return false;
            int b = wire.IndexOf(':', a + 1);
            if (b < 0) return false;
            int step;
            if (!int.TryParse(wire.Substring(0, a), out step) || step < 1 || step > StepMachine.StepCount) return false;
            string state = wire.Substring(a + 1, b - a - 1);
            StepState s;
            if (state == "ok") s = StepState.Ok;
            else if (state == "fail") s = StepState.Fail;
            else if (state == "wait") s = StepState.Wait;
            else return false;
            report = new StepReport(step, s, wire.Substring(b + 1));
            return true;
        }
    }

    /// <summary>What the Shizuku gate says (installed, running, permission). Fields are -1 when unknown.</summary>
    public struct ShizukuInfo
    {
        public bool Installed;
        public bool Running;
        /// <summary>1 granted, 0 not given, -1 cannot tell.</summary>
        public int Permission;
        public bool DeniedForever;
        public int Version;
        public int Uid;
        public bool PreV11;

        public static bool TryParse(string text, out ShizukuInfo info)
        {
            info = new ShizukuInfo { Permission = -1, Version = -1, Uid = -1 };
            if (string.IsNullOrEmpty(text)) return false;
            bool any = false;
            string[] parts = text.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                int eq = parts[i].IndexOf('=');
                if (eq <= 0) continue;
                string key = parts[i].Substring(0, eq);
                int v;
                if (!int.TryParse(parts[i].Substring(eq + 1), out v)) continue;
                any = true;
                switch (key)
                {
                    case "installed": info.Installed = v == 1; break;
                    case "running": info.Running = v == 1; break;
                    case "permission": info.Permission = v; break;
                    case "forever": info.DeniedForever = v == 1; break;
                    case "version": info.Version = v; break;
                    case "uid": info.Uid = v; break;
                    case "prev11": info.PreV11 = v == 1; break;
                }
            }
            return any;
        }
    }

    /// <summary>The seven steps in order, as one panel line each.</summary>
    public sealed class StepMachine
    {
        public const int StepCount = 7;

        public static readonly string[] Names =
        {
            "Shizuku installed",
            "Shizuku running",
            "Permission given",
            "Virtual screen made",
            "App started on it",
            "First picture arrived",
            "Tap delivered",
        };

        private readonly StepState[] _state = new StepState[StepCount];
        private readonly string[] _text = new string[StepCount];

        public StepMachine() { Reset(); }

        public void Reset()
        {
            for (int i = 0; i < StepCount; i++) { _state[i] = StepState.Pending; _text[i] = string.Empty; }
        }

        public StepState StateOf(int step) { return _state[step - 1]; }
        public string TextOf(int step) { return _text[step - 1]; }

        /// <summary>The lowest step that failed, or 0 when none did.</summary>
        public int FirstFailed
        {
            get { for (int i = 0; i < StepCount; i++) if (_state[i] == StepState.Fail) return i + 1; return 0; }
        }

        /// <summary>The lowest step that is not yet ok (1..7), or 0 when all are ok.</summary>
        public int NextOpen
        {
            get { for (int i = 0; i < StepCount; i++) if (_state[i] != StepState.Ok) return i + 1; return 0; }
        }

        public bool AllOk { get { return NextOpen == 0; } }

        /// <summary>
        /// Records a report. When a step fails, the later steps that were still waiting go back to "not reached".
        /// </summary>
        public void Apply(StepReport r)
        {
            if (r.Step < 1 || r.Step > StepCount) return;
            int i = r.Step - 1;
            StepState s = r.State;
            _state[i] = s;
            _text[i] = r.Text ?? string.Empty;
            if (s == StepState.Fail || s == StepState.Pending)
            {
                // Everything after a failed step has not been reached any more.
                for (int k = i + 1; k < StepCount; k++) if (_state[k] == StepState.Wait) { _state[k] = StepState.Pending; _text[k] = string.Empty; }
            }
        }

        /// <summary>Steps 1-3 from the Shizuku gate.</summary>
        public void ApplyShizuku(ShizukuInfo s)
        {
            Apply(new StepReport(1, s.Installed ? StepState.Ok : StepState.Fail,
                s.Installed ? "Shizuku app found" : "Install the Shizuku app (see the owner steps)"));
            if (!s.Installed) { Apply(new StepReport(2, StepState.Pending, "")); Apply(new StepReport(3, StepState.Pending, "")); return; }
            Apply(new StepReport(2, s.Running ? StepState.Ok : StepState.Fail,
                s.Running ? "Shizuku v" + s.Version + " (user " + s.Uid + ")" : "Open Shizuku and start it (wireless debugging); do this after every reboot"));
            if (!s.Running) { Apply(new StepReport(3, StepState.Pending, "")); return; }
            if (s.PreV11) { Apply(new StepReport(2, StepState.Fail, "Shizuku is too old: update it")); return; }
            StepState p3 = s.Permission == 1 ? StepState.Ok : s.Permission == 0 ? StepState.Fail : StepState.Wait;
            string t3 = s.Permission == 1 ? "granted" : s.DeniedForever ? "refused for good: open Shizuku, Authorized apps, allow this app" : "not given yet: tap Ask again";
            Apply(new StepReport(3, p3, t3));
        }
    }
}
