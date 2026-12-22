using System;
using System.Collections.Generic;
using UnityEngine;

namespace DiyVr.Room
{
    public enum ReskinState { Off, Running, Finished }

    /// <summary>
    /// The collecting game, pure logic. Start with positions; each Tick checks the "actors" (head, hand points) against
    /// the collectibles: any actor within <see cref="CollectRadius"/> (3D) collects it. The clock only runs while not paused.
    /// When the last one is collected the state is Finished and the time stops.
    /// </summary>
    public sealed class ReskinGame
    {
        public const float CollectRadius = 0.35f;

        private readonly List<Vector3> _positions = new List<Vector3>();
        private bool[] _collected = new bool[0];

        public ReskinState State { get; private set; }
        public int Total { get { return _positions.Count; } }
        public int CollectedCount { get; private set; }
        public float Elapsed { get; private set; }
        public bool IsActive { get { return State != ReskinState.Off; } }

        /// <summary>Raised with the index of each collectible the moment it is collected.</summary>
        public event Action<int> Collected;

        /// <summary>Starts a game. False (and nothing changes) if there is nothing to collect.</summary>
        public bool Start(IList<Vector3> positions)
        {
            if (positions == null || positions.Count == 0) return false;
            _positions.Clear();
            for (int i = 0; i < positions.Count; i++) _positions.Add(positions[i]);
            _collected = new bool[_positions.Count];
            CollectedCount = 0;
            Elapsed = 0f;
            State = ReskinState.Running;
            return true;
        }

        public void Stop()
        {
            State = ReskinState.Off;
            _positions.Clear();
            _collected = new bool[0];
            CollectedCount = 0;
            Elapsed = 0f;
        }

        public Vector3 PositionOf(int i) { return _positions[i]; }
        public bool IsCollected(int i) { return _collected[i]; }

        /// <summary>Advances the game by dt seconds. Returns how many were collected in this call.</summary>
        public int Tick(float dt, Vector3[] actors, int actorCount, bool paused)
        {
            if (State != ReskinState.Running) return 0;
            if (paused) return 0;
            if (dt > 0f) Elapsed += dt;
            int got = 0;
            float r2 = CollectRadius * CollectRadius;
            for (int i = 0; i < _positions.Count; i++)
            {
                if (_collected[i]) continue;
                for (int a = 0; a < actorCount; a++)
                {
                    if ((actors[a] - _positions[i]).sqrMagnitude > r2) continue;
                    _collected[i] = true;
                    CollectedCount++;
                    got++;
                    var h = Collected;
                    if (h != null) h(i);
                    break;
                }
            }
            if (CollectedCount >= _positions.Count) State = ReskinState.Finished;
            return got;
        }

        /// <summary>"m:ss".</summary>
        public static string FormatTime(float seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        /// <summary>Short text for the menu tile and the counter.</summary>
        public string Describe()
        {
            switch (State)
            {
                case ReskinState.Running: return CollectedCount + "/" + Total + " collected";
                case ReskinState.Finished: return "Done: " + Total + "/" + Total + " in " + FormatTime(Elapsed);
                default: return "Off";
            }
        }
    }
}
