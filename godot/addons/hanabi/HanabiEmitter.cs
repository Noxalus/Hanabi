using Godot;
using Hanabi;

namespace HanabiGodot
{
    /// <summary>Plays a pattern from this node: a boss, or any other enemy.</summary>
    [GlobalClass]
    public partial class HanabiEmitter : Node2D
    {
        public enum MovementMode
        {
            ScriptMovesThis,
            GameMovesThis,
        }

        private const double SecondsBetweenRefreshes = 0.5;

        private string playedSource; // null before it played for the first time
        private Emitter emitter;
        private HanabiField playingIn;
        private bool wantsToPlay;
        private double sinceRefresh;

        /// <summary>Emitted when the pattern reaches its end.</summary>
        [Signal] public delegate void FinishedEventHandler();

        /// <summary>The .hanabi file to play.</summary>
        [Export] public HanabiScript PatternFile { get; set; }

        /// <summary>Which pattern of the file to play. Empty: main, or the last one.</summary>
        [Export] public string PatternName { get; set; } = "";

        [Export] public MovementMode Movement { get; set; } = MovementMode.ScriptMovesThis;

        /// <summary>Empty: the active field of the scene.</summary>
        [Export] public HanabiField Field { get; set; }

        /// <summary>Whether a pattern is playing.</summary>
        public bool IsPlaying => emitter != null;

        /// <summary>Plays another pattern, for example for the next phase of a boss. It replaces the current one.</summary>
        public void Play(HanabiScript file, string pattern = "")
        {
            PatternFile = file;
            PatternName = pattern;
            Restart();
        }

        /// <summary>Plays the pattern from its beginning, at the next step.</summary>
        public void Restart()
        {
            End();
            wantsToPlay = true;
        }

        /// <summary>Ends the pattern. Its bullets stay on screen. Freeing the node does the same.</summary>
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
            if (IsInstanceValid(playingIn)) playingIn.Remove(this);
            playingIn = null;
        }

        public override void _EnterTree() => Restart();
        public override void _ExitTree() => Stop();

        public override void _PhysicsProcess(double delta)
        {
            sinceRefresh += delta;
            if (PatternFile != null && playedSource != null && sinceRefresh >= SecondsBetweenRefreshes)
            {
                sinceRefresh = 0;
                PatternFile.Refresh();
                if (playedSource != PatternFile.Source) Restart();
            }
            if (wantsToPlay) Begin();
        }

        private void Begin()
        {
            wantsToPlay = false;
            if (PatternFile == null) return;
            playedSource = PatternFile.Source; // even if it fails, so that fixing the file starts it again
            playingIn = Field ?? HanabiField.Active;
            if (playingIn == null)
            {
                GD.PushError("There is no HanabiField in the scene to play in.");
                return;
            }
            try
            {
                emitter = playingIn.Play(PatternFile.Program, PatternName, GlobalPosition);
                playingIn.Add(this);
            }
            catch (HanabiException e)
            {
                GD.PushError($"{PatternFile.ResourcePath}:{e.Format(PatternFile.Source)}");
                playingIn = null;
            }
        }

        internal void BeforeStep()
        {
            if (Movement != MovementMode.GameMovesThis || emitter == null) return;
            var position = playingIn.ToLocal(GlobalPosition);
            emitter.X = position.X;
            emitter.Y = position.Y;
        }

        internal void AfterStep()
        {
            if (emitter == null) return;
            if (Movement == MovementMode.ScriptMovesThis) GlobalPosition = playingIn.ToGlobal(new Vector2((float)emitter.X, (float)emitter.Y));
            if (!emitter.Finished) return;
            End();
            EmitSignal(SignalName.Finished);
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
