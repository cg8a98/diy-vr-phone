using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Eyes.App
{
    /// <summary>The "Eye tracking" panel: switches, status, the two live eye pictures and advice.</summary>
    public sealed class EyePanel
    {
        const string SourceKey = "diyvr.eyes.source";
        const float Width = 1.3f, PictureWidth = 0.52f, PictureHeight = 0.39f;
        const double PictureSeconds = 1.0 / 15, TextSeconds = 0.25;

        public static EyePanel Open { get; private set; }

        readonly UiPanel panel;
        readonly UiLabel status, note, leftInfo, rightInfo, advice, message;
        readonly UiButton onButton, sourceButton, pointerButton;
        readonly EyePictureView[] views = new EyePictureView[2];
        readonly byte[][] pictures = new byte[2][];
        readonly long[] shown = new long[2];
        EyeService listening;
        float nextPicture, nextText;

        public UiPanel Panel => panel;

        public static EyeSourceKind SavedSource
        {
            get => PlayerPrefs.GetInt(SourceKey, 0) == 1 ? EyeSourceKind.Cameras : EyeSourceKind.TestEyes;
            private set { PlayerPrefs.SetInt(SourceKey, (int)value); PlayerPrefs.Save(); }
        }

        public static void Toggle()
        {
            if (Open != null) { Open.Close(); return; }
            Open = new EyePanel();
            var pointer = Object.FindFirstObjectByType<GazePointer>();
            if (pointer != null) Open.panel.PlaceInFront(pointer.transform.position, pointer.transform.forward);
        }

        public EyePanel()
        {
            panel = UiPanel.Create("Eye tracking", Width);
            panel.AddTitle("Eye tracking");
            status = panel.AddLabel(" ");
            note = panel.AddLabel(" ", true);
            // Room for the two pictures: their middle is this far below the top.
            float top = panel.Height - UiTheme.Padding;
            panel.AddSpace(PictureHeight + UiTheme.Gap);
            for (int i = 0; i < 2; i++)
                views[i] = new EyePictureView(panel.transform,
                    new Vector3((i == 0 ? -1 : 1) * (PictureWidth + UiTheme.Gap) / 2, -(top + PictureHeight / 2), -0.005f),
                    PictureWidth, PictureHeight);
            leftInfo = panel.AddLabel(" ", true);
            rightInfo = panel.AddLabel(" ", true);
            advice = panel.AddLabel(" ", true);
            onButton = panel.AddButton("Turn on", OnOff, 3, 0);
            sourceButton = panel.AddButton("Source", NextSource, 3, 1);
            pointerButton = panel.AddButton("Pointer", Pointer, 3, 2);
            panel.AddButton("Calibrate", () => StartRun(DotRunKind.Calibrate), 3, 0);
            panel.AddButton("Quick fix", () => StartRun(DotRunKind.QuickFix), 3, 1);
            panel.AddButton("Check", () => StartRun(DotRunKind.Check), 3, 2);
            panel.AddButton("Swap L/R", () => EyeService.Current?.SwapLeftRight(), 3, 0);
            panel.AddButton("Forget", () => EyeService.Current?.Forget(), 3, 1);
            panel.AddButton("Close", Close, 3, 2);
            message = panel.AddLabel(" ", true);
            panel.Finish();
            panel.gameObject.AddComponent<EyePanelTicker>().Target = this;
            Listen();
            Refresh();
        }

        void OnOff()
        {
            if (EyeService.Current != null) EyeService.TurnOff();
            else EyeService.TurnOn(SavedSource);
            Listen();
            Refresh();
        }

        void NextSource()
        {
            SavedSource = SavedSource == EyeSourceKind.TestEyes ? EyeSourceKind.Cameras : EyeSourceKind.TestEyes;
            if (EyeService.Current != null) EyeService.TurnOn(SavedSource);
            shown[0] = shown[1] = 0;
            views[0].Clear();
            views[1].Clear();
            Listen();
            Refresh();
        }

        void Pointer()
        {
            var s = EyeService.Current;
            s?.SetPointer(!s.PointerWanted);
            Refresh();
        }

        void StartRun(DotRunKind kind)
        {
            var s = EyeService.Current;
            if (s != null && s.StartRun(kind)) panel.Hide();
            else Refresh();
        }

        void Listen()
        {
            var s = EyeService.Current;
            if (listening == s) return;
            if (listening != null) { listening.RunEnded -= Back; listening.KeepPictures = false; }
            listening = s;
            if (s == null) return;
            s.RunEnded += Back;
            s.KeepPictures = true;
        }

        void Back()
        {
            panel.Show();
            Refresh();
        }

        public void Close()
        {
            if (listening != null) { listening.RunEnded -= Back; listening.KeepPictures = false; }
            listening = null;
            views[0].Dispose();
            views[1].Dispose();
            pictures[0] = pictures[1] = null;
            EyeDots.Destroy(panel.gameObject);
            if (Open == this) Open = null;
        }

        internal void Tick()
        {
            float now = Time.unscaledTime;
            if (now >= nextPicture) { nextPicture = now + (float)PictureSeconds; RefreshPictures(); }
            if (now >= nextText) { nextText = now + (float)TextSeconds; Refresh(); }
        }

        public void RefreshPictures()
        {
            var processor = EyeService.Current?.Processor;
            for (int i = 0; i < 2; i++)
            {
                if (processor == null || !processor.CopyPicture((EyeSide)i, ref pictures[i], out var s)) continue;
                if (s.Serial == shown[i]) continue;
                shown[i] = s.Serial;
                views[i].Show(pictures[i], s.Width, s.Height, s.Pupil);
            }
        }

        public void Refresh()
        {
            var s = EyeService.Current;
            Set(onButton, s != null ? "Turn off" : "Turn on");
            Set(sourceButton, SavedSource == EyeSourceKind.TestEyes ? "Test eyes" : "Cameras");
            Set(pointerButton, s != null && s.PointerWanted ? "Pointer: on" : "Pointer: off");
            status.Text = s != null ? s.Status : "Off";
            note.Text = SavedSource == EyeSourceKind.TestEyes ? "These are drawn test eyes, not yours" : "Pictures are never saved";
            message.Text = s != null && s.Message != "" ? s.Message : " ";
            var processor = s?.Processor;
            if (processor == null)
            {
                leftInfo.Text = rightInfo.Text = advice.Text = " ";
                return;
            }
            var l = processor.Snapshot(EyeSide.Left);
            var r = processor.Snapshot(EyeSide.Right);
            leftInfo.Text = Info("Left", l);
            rightInfo.Text = Info("Right", r);
            advice.Text = "Left: " + Advice(l) + ".  Right: " + Advice(r);
        }

        static void Set(UiButton button, string text)
        {
            if (button.Text != text) button.Text = text;
        }

        static string Info(string side, in EyeSnapshot s)
        {
            if (s.Serial == 0) return side + ": no picture";
            string lid = s.Lid == LidState.Open ? "open" : s.Lid == LidState.Closing ? "half shut" : "shut";
            return side + ": sure " + Mathf.RoundToInt(s.Pupil.Confidence * 100) + "%, " + lid + ", " +
                   Mathf.RoundToInt(s.PerSecond) + " pictures/s";
        }

        static string Advice(in EyeSnapshot s) => s.Serial == 0 ? "no picture"
            : EyeAdvice.Advise(s.Stats, s.SecondsUnseen, s.Pupil.X, s.Pupil.Y, s.Width, s.Height);
    }

    /// <summary>Refreshes the panel while it is shown.</summary>
    sealed class EyePanelTicker : MonoBehaviour
    {
        public EyePanel Target;

        void Update() => Target?.Tick();
    }
}
