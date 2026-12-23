using UnityEngine;
using UnityEngine.Events;

namespace Hanabi.Unity
{
    /// <summary>Plays a pattern from this object: a boss, or any other enemy.</summary>
    [AddComponentMenu("Hanabi/Hanabi Emitter")]
    public sealed class HanabiEmitter : MonoBehaviour
    {
        public enum Movement
        {
            [InspectorName("The script moves this object")] Script,
            [InspectorName("The game moves this object")] Game,
        }

        [SerializeField] private HanabiScript script;

        [Tooltip("Which pattern of the script to play. Empty: main, or the last one.")]
        [SerializeField] private string pattern = "";

        [SerializeField] private Movement movement = Movement.Script;

        [Tooltip("Empty: the active field of the scene.")]
        [SerializeField] private HanabiField field;

        [Tooltip("Called when the pattern reaches its end.")]
        [SerializeField] private UnityEvent finished = new UnityEvent();

        private string playedSource; // null before it played for the first time
        private Emitter emitter;
        private HanabiField playingIn;
        private bool wantsToPlay;

        /// <summary>Called when the pattern reaches its end.</summary>
        public UnityEvent Finished => finished;

        /// <summary>Whether a pattern is playing.</summary>
        public bool IsPlaying => emitter != null;

        /// <summary>Plays another pattern, for example for the next phase of a boss. It replaces the current one.</summary>
        public void Play(HanabiScript script, string pattern = "")
        {
            this.script = script;
            this.pattern = pattern;
            Restart();
        }

        /// <summary>Plays the pattern from its beginning, at the next step.</summary>
        public void Restart()
        {
            End();
            wantsToPlay = true;
        }

        /// <summary>Ends the pattern. Its bullets stay on screen. Disabling or destroying the object does the same.</summary>
        public void Stop()
        {
            End();
            playedSource = null; // so that saving the file doesn't start it again
        }

        private void End()
        {
            wantsToPlay = false;
            emitter?.Stop();
            emitter = null;
            if (playingIn != null) playingIn.Remove(this);
            playingIn = null;
        }

        private void OnEnable() => Restart();
        private void OnDisable() => Stop();

        private void Update()
        {
            // Saving the file while the game plays starts its new version.
            if (script != null && playedSource != null && playedSource != script.Source) Restart();
            if (wantsToPlay) Begin();
        }

        private void Begin()
        {
            wantsToPlay = false;
            if (script == null) return;
            playedSource = script.Source; // even if it fails, so that fixing the file starts it again
            playingIn = field != null ? field : HanabiField.Active;
            if (playingIn == null)
            {
                Debug.LogError("There is no Hanabi Field in the scene to play in. Add one with GameObject > Hanabi > Bullet Field.", this);
                return;
            }
            try
            {
                emitter = playingIn.Play(script.Program, pattern, transform.position);
                playingIn.Add(this);
            }
            catch (HanabiException e)
            {
                Debug.LogError($"{script.name}.hanabi:{e.Format(script.Source)}", script);
                playingIn = null;
            }
        }

        internal void BeforeStep()
        {
            if (movement != Movement.Game || emitter == null) return;
            var position = playingIn.ToField(transform.position);
            emitter.X = position.x;
            emitter.Y = position.y;
        }

        internal void AfterStep()
        {
            if (emitter == null) return;
            if (movement == Movement.Script)
            {
                var position = playingIn.ToWorld(emitter.X, emitter.Y);
                position.z = transform.position.z;
                transform.position = position;
            }
            if (!emitter.Finished) return;
            End();
            finished.Invoke();
        }

        internal bool Plays(HanabiProgram program) => playedSource == program.Source;

        // The field started over, so what was playing in it is gone.
        internal void OnFieldReset(bool playAgain)
        {
            emitter = null;
            playingIn = null;
            wantsToPlay = playAgain;
        }
    }
}
