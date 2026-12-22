using System;
using System.Collections.Generic;
using DiyVr.Ui;
using UnityEngine;

namespace DiyVr.Models
{
    /// <summary>The list of kept models.</summary>
    public sealed class LibraryPanel
    {
        public const float Width = 1.1f;

        public readonly UiPanel Panel;
        public readonly UiLabel Message;
        public readonly UiList List;
        public readonly UiButton PickButton, OpenButton, DeleteButton, BackButton;

        public LibraryPanel(Action pick, Action<int> select, Action<int, UiListRow> bind, Action open, Action delete, Action back)
        {
            Panel = UiPanel.Create("3D models", Width);
            Panel.AddTitle("3D models");
            Message = Panel.AddLabel(string.Empty, true);
            List = Panel.AddList(4, bind, select);
            OpenButton = Panel.AddButton("Open", open, 2, 0);
            DeleteButton = Panel.AddButton("Delete", delete, 2, 1);
            PickButton = Panel.AddButton("Add from the phone", pick);
            BackButton = Panel.AddButton("Close this panel", back);
            Panel.Finish();
        }
    }

    /// <summary>The controls of the part that is shown.</summary>
    public sealed class PartPanel
    {
        public const float Width = 1.1f;

        public readonly UiPanel Panel;
        public readonly UiLabel Name, Size, Note, Message;
        public readonly UiButton[] Units = new UiButton[4];
        public readonly UiButton[] Scales = new UiButton[4];
        public readonly UiButton TurnLeft, TurnRight, Tip, Move, Surface, Reset, Colour, SeeThrough, Ruler, Models, Remove, Hide;

        public PartPanel(Action<int> unit, Action<int> scale, Action<int> turn, Action tip, Action surface, Action reset,
            Action colour, Action seeThrough, Action ruler, Action models, Action remove, Action hide)
        {
            Panel = UiPanel.Create("Part", Width);
            Name = Panel.AddLabel(string.Empty, true);
            Size = Panel.AddLabel(string.Empty);
            Note = Panel.AddLabel(string.Empty);
            Note.Color = UiTheme.HeaderText;
            Message = Panel.AddLabel(string.Empty, true);
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                Units[i] = Panel.AddButton(ModelUnits.UnitLabels[i], () => unit(n), 4, i);
            }
            for (int i = 0; i < 4; i++)
            {
                int n = i;
                Scales[i] = Panel.AddButton(ModelUnits.RatioLabels[i], () => scale(n), 4, i);
            }
            TurnLeft = Panel.AddButton("Turn left", () => turn(-1), 3, 0);
            TurnRight = Panel.AddButton("Turn right", () => turn(1), 3, 1);
            Tip = Panel.AddButton("Tip", tip, 3, 2);
            Move = Panel.AddButton("Hold: move", null, 3, 0); // held, not clicked: ModelViewer reads it
            Surface = Panel.AddButton("On table/floor", surface, 3, 1);
            Reset = Panel.AddButton("Reset", reset, 3, 2);
            Colour = Panel.AddButton("Colour", colour, 3, 0);
            SeeThrough = Panel.AddButton("Solid", seeThrough, 3, 1);
            Ruler = Panel.AddButton("Ruler: off", ruler, 3, 2);
            Models = Panel.AddButton("Models", models, 3, 0);
            Remove = Panel.AddButton("Remove part", remove, 3, 1);
            Hide = Panel.AddButton("Hide panel", hide, 3, 2);
            Panel.Finish();
        }

        /// <summary>Marks the chosen button of a row, "[1:1]".</summary>
        public static void Mark(IList<UiButton> row, IList<string> labels, int chosen)
        {
            for (int i = 0; i < row.Count; i++) row[i].Text = i == chosen ? "[" + labels[i] + "]" : labels[i];
        }
    }
}
