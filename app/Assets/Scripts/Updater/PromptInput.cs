namespace DiyVr.Updater
{
    public enum PromptAnswer { None, Install, Later }

    /// <summary>
    /// A = install, B = later, but only from a press that began while the prompt could be answered: after it has been
    /// on screen for a moment and both buttons were up. Pure.
    /// </summary>
    public sealed class PromptButtons
    {
        public const float MinShownSeconds = 0.5f;

        private float _shown;
        private bool _armed;

        public PromptAnswer Update(bool answerable, bool a, bool b, float deltaTime)
        {
            if (!answerable)
            {
                _shown = 0f;
                _armed = false;
                return PromptAnswer.None;
            }
            _shown += deltaTime;
            if (!a && !b)
            {
                if (_shown >= MinShownSeconds) _armed = true;
                return PromptAnswer.None;
            }
            if (!_armed) return PromptAnswer.None;
            _armed = false;
            return b ? PromptAnswer.Later : PromptAnswer.Install; // both at once: the harmless one
        }
    }

    /// <summary>
    /// One tap with one finger, and no second tap or finger after it for a moment: a double tap (camera view) or a two or
    /// three finger tap is not "install". Pure.
    /// </summary>
    public sealed class PromptTap
    {
        public const float WaitSeconds = 0.5f;

        private float _waited = -1f;
        private bool _spoiled;

        /// <param name="began">A finger touched down this frame.</param>
        /// <param name="fingers">Fingers on the screen now.</param>
        public bool Update(bool began, int fingers, float deltaTime)
        {
            if (fingers > 1 || (began && _waited >= 0f))
            {
                _spoiled = true;
                _waited = -1f;
            }
            else if (began && !_spoiled) _waited = 0f;

            if (_waited >= 0f)
            {
                _waited += deltaTime;
                if (_waited < WaitSeconds) return false;
                _waited = -1f;
                return true;
            }
            // After a multi tap, stay out until the screen has been quiet for a while.
            if (_spoiled)
            {
                if (began || fingers > 0) _quiet = 0f;
                else if ((_quiet += deltaTime) >= WaitSeconds) { _spoiled = false; _quiet = 0f; }
            }
            return false;
        }

        private float _quiet;

        public void Reset()
        {
            _waited = -1f;
            _spoiled = false;
            _quiet = 0f;
        }
    }
}
