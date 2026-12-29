using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// Knows whether any UI panel is on screen, so things that would sit in front of it (the test cube) can get out of
    /// the way without knowing about the UI kit. UiPanel.Create registers each panel.
    /// </summary>
    public static class UiOnScreen
    {
        private static readonly List<GameObject> Panels = new List<GameObject>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics() { Panels.Clear(); }

        public static void Register(GameObject panel)
        {
            if (panel != null) Panels.Add(panel);
        }

        /// <summary>True while at least one registered panel is shown. No allocations.</summary>
        public static bool Any
        {
            get
            {
                for (int i = Panels.Count - 1; i >= 0; i--)
                {
                    if (Panels[i] == null) { Panels.RemoveAt(i); continue; }
                    if (Panels[i].activeInHierarchy) return true;
                }
                return false;
            }
        }
    }
}
