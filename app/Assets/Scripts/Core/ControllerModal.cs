using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Core
{
    /// <summary>
    /// Owner of <see cref="ControllerModal"/> that only wants A, B and the sticks (an app window), so START still opens
    /// the home menu while it holds the controller.
    /// </summary>
    public interface IKeepsHomeMenuReachable { }

    /// <summary>
    /// Who has taken over the controller. While anyone has (<see cref="IsOpen"/>), GamepadControls ignores the buttons,
    /// and keeps ignoring A and B until they are released, so "A = save" in one feature does not also move the test cube.
    /// Every feature takes and releases only for itself, so several can overlap in any order; a destroyed Unity object no
    /// longer counts. No allocation after the first few owners.
    /// </summary>
    public static class ControllerModal
    {
        private static readonly List<object> Owners = new List<object>(8);

        public static bool IsOpen { get { return AnyOwner(null); } }

        /// <summary>True when somebody other than <paramref name="owner"/> has the controller.</summary>
        public static bool IsOwnedByOther(object owner) { return AnyOwner(owner); }

        public static bool IsOwnedBy(object owner) { return IndexOf(owner) >= 0 && Alive(owner); }

        /// <summary>True when an owner also wants START (keyboard, scan align, cinema chord).</summary>
        public static bool BlocksHomeMenu
        {
            get
            {
                Prune();
                for (int i = 0; i < Owners.Count; i++)
                    if (!(Owners[i] is IKeepsHomeMenuReachable)) return true;
                return false;
            }
        }

        public static void Take(object owner)
        {
            if (owner == null || !Alive(owner) || IndexOf(owner) >= 0) return;
            Owners.Add(owner);
        }

        /// <summary>Harmless when <paramref name="owner"/> does not have it.</summary>
        public static void Release(object owner)
        {
            int i = IndexOf(owner);
            if (i >= 0) Owners.RemoveAt(i);
        }

        private static bool AnyOwner(object except)
        {
            Prune();
            for (int i = 0; i < Owners.Count; i++)
                if (!ReferenceEquals(Owners[i], except)) return true;
            return false;
        }

        private static int IndexOf(object owner)
        {
            for (int i = 0; i < Owners.Count; i++)
                if (ReferenceEquals(Owners[i], owner)) return i;
            return -1;
        }

        private static bool Alive(object owner)
        {
            var unity = owner as Object;
            return ReferenceEquals(unity, null) || unity != null; // Unity's == is null for destroyed objects
        }

        private static void Prune()
        {
            for (int i = Owners.Count - 1; i >= 0; i--)
                if (!Alive(Owners[i])) Owners.RemoveAt(i);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Owners.Clear();
        }
    }
}
