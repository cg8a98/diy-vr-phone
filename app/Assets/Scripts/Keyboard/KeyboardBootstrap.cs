using DiyVr.Home;
using DiyVr.Interaction;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Keyboard
{
    /// <summary>Adds the "Keyboard test" tile: type something, press done, and a panel shows it.</summary>
    public static class KeyboardBootstrap
    {
        private static UiPanel _result;
        private static UiLabel _resultText;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install() { RegisterTiles(); }

        public static void RegisterTiles()
        {
            HomeMenu.Register("tools.keyboard", "Keyboard test", HomeMenu.GroupTools, 60, () => string.Empty, OpenTest, true);
        }

        /// <summary>The panel with the typed text, or null before the first Done.</summary>
        public static UiPanel ResultPanel { get { return _result; } }

        public static void OpenTest()
        {
            if (_result != null) _result.Hide();
            VrKeyboard.Open("Keyboard test", string.Empty, null, ShowResult);
        }

        private static void ShowResult(string text)
        {
            if (_result == null)
            {
                _result = UiPanel.Create("Keyboard result", 1.6f);
                _result.AddTitle("You typed");
                _resultText = _result.AddLabel(string.Empty);
                _result.AddButton("Again", OpenTest, 2, 0);
                _result.AddButton("Close", () => { _resultText.Text = string.Empty; _result.Hide(); }, 2, 1);
                _result.Finish();
            }
            _resultText.Text = text.Length > 0 ? text : "(nothing)";
            _result.Show();
            var gaze = Object.FindFirstObjectByType<GazePointer>();
            if (gaze != null) _result.PlaceInFront(gaze.transform.position, gaze.transform.forward);
        }
    }
}
