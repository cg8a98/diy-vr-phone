using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.PcVr
{
    /// <summary>Something "PC game mode" turns off while streaming (camera view, hand tracking, plane detection).</summary>
    public interface IGameModeSwitch
    {
        string Name { get; }
        bool IsOn { get; }
        void SetOn(bool on);
    }

    /// <summary>
    /// A feature that is a Unity component: switched by its public <c>enabled</c> flag, which each feature already handles
    /// (its OnDisable cleans up, its OnEnable starts again). Found lazily, so a feature created later is still found.
    /// </summary>
    public sealed class BehaviourSwitch<T> : IGameModeSwitch where T : Behaviour
    {
        private readonly Func<T> _find;
        private T _target;

        public BehaviourSwitch(string name, Func<T> find) { Name = name; _find = find; }

        public string Name { get; private set; }

        private T Target
        {
            get
            {
                if (_target == null) _target = _find();
                return _target;
            }
        }

        public bool IsOn { get { T t = Target; return t != null && t.enabled; } }

        public void SetOn(bool on)
        {
            T t = Target;
            if (t != null) t.enabled = on;
        }
    }

    /// <summary>
    /// Remembers what was on, switches those features off, and later puts back exactly what was on before
    /// (a feature that was already off stays off).
    /// </summary>
    public sealed class PcVrGameMode
    {
        private readonly List<IGameModeSwitch> _switches;
        private readonly List<bool> _before = new List<bool>();

        public PcVrGameMode(IEnumerable<IGameModeSwitch> switches) { _switches = new List<IGameModeSwitch>(switches); }

        public bool IsActive { get; private set; }

        public void Enter()
        {
            if (IsActive) return;
            _before.Clear();
            for (int i = 0; i < _switches.Count; i++) _before.Add(_switches[i].IsOn);
            for (int i = 0; i < _switches.Count; i++)
                if (_before[i]) _switches[i].SetOn(false);
            IsActive = true;
        }

        public void Exit()
        {
            if (!IsActive) return;
            for (int i = 0; i < _switches.Count; i++)
                if (_before[i]) _switches[i].SetOn(true);
            _before.Clear();
            IsActive = false;
        }
    }
}
