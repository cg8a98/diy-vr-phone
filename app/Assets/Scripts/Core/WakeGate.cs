namespace DiyVr.Core
{
    /// <summary>
    /// The button press that wakes a dimmed screen only wakes it: the controller stays taken from the moment the screen
    /// dims until it is awake again and every button is up. Pure.
    /// </summary>
    public sealed class WakeGate
    {
        private bool _swallowing;

        /// <summary>Call every frame. True while nothing else may react to the controller.</summary>
        public bool Update(bool dimmed, bool anyButtonHeld)
        {
            if (dimmed) _swallowing = true;
            else if (!anyButtonHeld) _swallowing = false;
            return _swallowing;
        }
    }
}
