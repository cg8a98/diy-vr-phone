using System;
using System.Collections.Generic;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.HomeSpaceFeature
{
    /// <summary>The info panel: clock, date, battery, buttons, and the line about windows that could not come back.</summary>
    public sealed class InfoPanel
    {
        public const float Width = 1.5f;
        private const float ClockEm = 0.2f;

        public readonly UiPanel Panel;
        public readonly UiButton Apps, Notifications, Reset, Move, BringBack;
        public readonly UiToggle OpenAtStart;
        private readonly UiLabel _clock, _date, _battery, _line;

        public InfoPanel(bool openAtStart, Action apps, Action notifications, Action reset, Action move, Action<bool> atStart, Action bringBack)
        {
            Panel = UiPanel.Create("Home space info", Width);
            Panel.AddSpace(0.03f);
            _clock = Panel.AddLabel("00:00");
            _clock.MainText.characterSize = UiTheme.CharacterSize(ClockEm);
            Panel.AddSpace(0.03f);
            _date = Panel.AddLabel(string.Empty);
            _battery = Panel.AddLabel(string.Empty, true);
            Apps = Panel.AddButton("Apps", apps, 3, 0);
            Notifications = Panel.AddButton("Notifications", notifications, 3, 1);
            Reset = Panel.AddButton("Reset layout", reset, 3, 2);
            OpenAtStart = Panel.AddToggle("Open at start", openAtStart, atStart, 3, 0);
            Move = Panel.AddButton("Move", move, 3, 1);
            BringBack = Panel.AddButton("Bring back", bringBack, 3, 2);
            _line = Panel.AddLabel(string.Empty, true);
            Panel.Finish();
            Panel.transform.localScale = Vector3.one * HomeSpacePlacement.Scale;
            SetLine(string.Empty, false);
        }

        public string Clock { get { return _clock.Text; } set { _clock.Text = value; } }
        public string Date { get { return _date.Text; } set { _date.Text = value; } }
        public string Battery { get { return _battery.Text; } set { _battery.Text = value; } }
        public string Line { get { return _line.Text; } }

        public void SetLine(string text, bool bringBack)
        {
            if (_line.Text != text) _line.Text = text;
            if (BringBack.gameObject.activeSelf != bringBack) BringBack.gameObject.SetActive(bringBack);
        }
    }

    /// <summary>The newest notifications. The text lives only in these labels and in the notification history.</summary>
    public sealed class NotificationPanel
    {
        public const float Width = 1.3f;
        public const int Rows = 3;

        public readonly UiPanel Panel;
        public readonly UiButton Move;
        private readonly UiLabel[] _headers = new UiLabel[Rows];
        private readonly UiLabel[] _bodies = new UiLabel[Rows];

        public NotificationPanel(Action move)
        {
            Panel = UiPanel.Create("Home space notifications", Width);
            Panel.AddTitle("Notifications");
            for (int i = 0; i < Rows; i++)
            {
                _headers[i] = Panel.AddLabel(string.Empty, true);
                _bodies[i] = Panel.AddLabel(string.Empty, true);
                _bodies[i].Color = UiTheme.TextColor;
            }
            Move = Panel.AddButton("Move", move);
            Panel.Finish();
            Panel.transform.localScale = Vector3.one * HomeSpacePlacement.Scale;
        }

        /// <summary>Shows the rows, or <paramref name="message"/> alone when it is not null.</summary>
        public void Show(List<NotificationRow> rows, string message)
        {
            if (message == null && rows.Count == 0) message = HomeSpaceText.NoNotifications;
            for (int i = 0; i < Rows; i++)
            {
                string header = string.Empty, body = string.Empty;
                if (message != null) { if (i == 0) body = message; }
                else if (i < rows.Count) { header = rows[i].Header; body = rows[i].Body; }
                _headers[i].Text = header;
                _bodies[i].Text = body;
            }
        }

        public string Header(int row) { return _headers[row].Text; }
        public string Body(int row) { return _bodies[row].Text; }
    }
}
