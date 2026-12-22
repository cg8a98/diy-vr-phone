using UnityEngine;

namespace DiyVr.AppWindows
{
    /// <summary>
    /// The trial's brain: walks the seven steps, asking the host for the next thing only when the one before is ok.
    /// No Unity objects besides time; <see cref="Tick"/> is called every frame. Everything it learns goes into the
    /// <see cref="StepMachine"/> (the panel) and the <see cref="TrialLog"/>.
    /// </summary>
    public sealed class TrialFlow
    {
        public const float StateIntervalSeconds = 1f;
        public const float ServiceTimeoutSeconds = 12f;
        public const float DisplayTimeoutSeconds = 10f;
        public const float AppTimeoutSeconds = 20f;
        public const float PictureTimeoutSeconds = 10f;

        public readonly StepMachine Steps = new StepMachine();
        public bool Running { get; private set; }

        private readonly IAppWindowHost _host;
        private readonly TrialLog _log;
        private float _nextState;
        private bool _asked, _bound, _renderStarted, _displayAsked, _appAsked;
        private float _boundAt, _displayAt, _appAt;
        private int _framesAtApp;
        private bool _wasConnected;
        private string _lastLogged = string.Empty;

        public TrialFlow(IAppWindowHost host, TrialLog log) { _host = host; _log = log; }

        /// <summary>The owner chose the tile. Starts from step 1.</summary>
        public void Start(float now)
        {
            Steps.Reset();
            Running = true;
            _asked = _bound = _renderStarted = _displayAsked = _appAsked = _wasConnected = false;
            _nextState = now;
            if (_log != null) _log.Write("trial start");
        }

        /// <summary>Closes everything on the phone side.</summary>
        public void Stop()
        {
            if (!Running) return;
            Running = false;
            _host.ReleaseDisplay();
            _host.UnbindService();
            _host.StopRender();
            if (_log != null) _log.Write("trial stop");
        }

        /// <summary>Ask for the permission again after a refusal (a dialog; only when the owner taps).</summary>
        public void AskAgain()
        {
            _host.RequestPermission();
            _asked = true;
        }

        public void OnTouchResult(StepReport r) { Apply(r); }

        public void Tick(float now)
        {
            if (!Running) return;
            string wire;
            while (!string.IsNullOrEmpty(wire = _host.PollResult()))
            {
                StepReport r;
                if (StepWire.TryParse(wire, out r)) Apply(r);
            }
            if (now >= _nextState)
            {
                _nextState = now + StateIntervalSeconds;
                ShizukuInfo info;
                if (ShizukuInfo.TryParse(_host.ShizukuState(), out info)) ApplyShizuku(info);
            }
            if (Steps.StateOf(1) != StepState.Ok || Steps.StateOf(2) != StepState.Ok) return;
            if (Steps.StateOf(3) != StepState.Ok)
            {
                if (!_asked && Steps.StateOf(3) == StepState.Fail && !LastDeniedForever) { _asked = true; _host.RequestPermission(); }
                return;
            }

            if (!_renderStarted) { _renderStarted = true; _host.StartRender(); }
            _host.UpdateRender();

            string svc = _host.ServiceState();
            if (!_bound) { _bound = true; _boundAt = now; _host.BindService(); Apply(new StepReport(4, StepState.Wait, "starting the shell service")); return; }
            if (svc == "connected") _wasConnected = true;
            if (svc == "lost" && Steps.StateOf(4) != StepState.Fail)
            {
                Apply(new StepReport(4, StepState.Fail, _wasConnected
                    ? "the shell service stopped (Shizuku was restarted or the app was killed)"
                    : "the shell service did not start (is Shizuku still running?)"));
                return;
            }
            if (svc != "connected")
            {
                if (now - _boundAt > ServiceTimeoutSeconds && Steps.StateOf(4) != StepState.Fail)
                    Apply(new StepReport(4, StepState.Fail, "the shell service did not answer in " + (int)ServiceTimeoutSeconds + " s"));
                return;
            }
            if (!_displayAsked)
            {
                if (!_host.GlReady)
                {
                    if (now - _boundAt > ServiceTimeoutSeconds + DisplayTimeoutSeconds)
                        Apply(new StepReport(4, StepState.Fail, "the picture surface was not made: " + _host.GlError));
                    return;
                }
                _displayAsked = true; _displayAt = now;
                _host.BeginCreateDisplay(WindowSpec.Width, WindowSpec.Height, WindowSpec.Dpi);
                return;
            }
            if (Steps.StateOf(4) == StepState.Wait && now - _displayAt > DisplayTimeoutSeconds)
            {
                Apply(new StepReport(4, StepState.Fail, "the virtual screen did not answer in " + (int)DisplayTimeoutSeconds + " s"));
                return;
            }
            if (Steps.StateOf(4) != StepState.Ok) return;

            if (!_appAsked)
            {
                _appAsked = true; _appAt = now; _framesAtApp = _host.FramesDrawn;
                Apply(new StepReport(5, StepState.Wait, "starting an app"));
                _host.BeginStartApp(AppChoice.Csv());
                return;
            }
            if (Steps.StateOf(5) == StepState.Wait && now - _appAt > AppTimeoutSeconds)
            {
                Apply(new StepReport(5, StepState.Fail, "no app started in " + (int)AppTimeoutSeconds + " s"));
                return;
            }
            if (Steps.StateOf(5) != StepState.Ok) return;

            if (Steps.StateOf(6) != StepState.Ok)
            {
                if (_host.FramesDrawn > _framesAtApp) Apply(new StepReport(6, StepState.Ok, _host.FramesDrawn + " pictures so far"));
                else if (now - _appAt > AppTimeoutSeconds + PictureTimeoutSeconds)
                    Apply(new StepReport(6, StepState.Fail, "the app started but no picture arrived (the app may refuse other screens)"));
                else Apply(new StepReport(6, StepState.Wait, "waiting for the first picture"));
            }
        }

        private bool LastDeniedForever;

        private void ApplyShizuku(ShizukuInfo info)
        {
            LastDeniedForever = info.DeniedForever;
            // Steps 4 and later belong to the shell side; only 1-3 come from the gate, and only until 3 is ok.
            if (Steps.StateOf(4) == StepState.Pending || Steps.StateOf(3) != StepState.Ok) Steps.ApplyShizuku(info);
            else if (!info.Running) Apply(new StepReport(2, StepState.Fail, "Shizuku stopped running"));
            string line = info.Installed + "/" + info.Running + "/" + info.Permission + "/v" + info.Version;
            if (_log != null && line != _lastLogged) { _lastLogged = line; _log.Write("shizuku installed/running/permission/version " + line); }
        }

        private void Apply(StepReport r)
        {
            StepState before = Steps.StateOf(r.Step);
            string textBefore = Steps.TextOf(r.Step);
            Steps.Apply(r);
            if (_log != null && (before != r.State || textBefore != r.Text) && r.State != StepState.Pending) _log.WriteStep(r);
        }
    }
}
