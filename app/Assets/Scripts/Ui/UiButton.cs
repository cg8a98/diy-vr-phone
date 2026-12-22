using System;
using UnityEngine;

namespace DiyVr.Ui
{
    /// <summary>A button with a centred label. Selecting it raises <see cref="Clicked"/>.</summary>
    public sealed class UiButton : UiElement
    {
        public event Action Clicked;

        internal static UiButton Create(Transform parent, string name, string text, Vector2 size, Vector3 localPos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var b = go.AddComponent<UiButton>();
            b.Build(size, TextAnchor.MiddleCenter, UiTheme.BodyEm);
            b.Text = text;
            return b;
        }

        protected override void OnActivate(Vector3 worldHit)
        {
            if (Clicked != null) Clicked();
        }
    }
}
