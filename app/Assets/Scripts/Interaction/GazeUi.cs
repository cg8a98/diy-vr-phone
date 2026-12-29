using UnityEngine;

namespace DiyVr.Interaction
{
    /// <summary>
    /// Marks an object (and its children) as UI: where the gaze ray goes through it, it wins over things that stand in
    /// front of it (test cubes, scanned walls...). Between two UI things the nearest still wins.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GazeUi : MonoBehaviour { }
}
