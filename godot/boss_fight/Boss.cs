using Godot;
using HanabiGodot;

namespace BossFight
{
    /// <summary>Health and phases. What each phase does is written in boss.hanabi, the pattern file of this emitter.</summary>
    public partial class Boss : HanabiEmitter
    {
        /// <summary>Names of patterns in the file, in the order they are played.</summary>
        [Export] private string[] phases = System.Array.Empty<string>();

        /// <summary>For each phase.</summary>
        [Export] private int[] phaseHealth = System.Array.Empty<int>();

        [Export] private float hitRadius = 22;

        private Vector2 start;
        private int current;
        private int health;

        public bool IsDefeated => current == phases.Length;
        public string PhaseName => IsDefeated ? "" : phases[current];

        /// <summary>What is left of this phase, from 1 to 0.</summary>
        public float Health => IsDefeated ? 0 : (float)health / phaseHealth[current];

        public override void _Ready() => start = Position;

        public void Begin()
        {
            Show();
            Position = start;
            StartPhase(0);
        }

        public void Leave()
        {
            Hide();
            Stop();
        }

        /// <summary>Whether something at this global position touches the boss.</summary>
        public bool IsAt(Vector2 position) => Visible && position.DistanceTo(GlobalPosition) < hitRadius;

        public void Damage(int amount)
        {
            if (IsDefeated) return;
            health -= amount;
            if (health > 0) return;
            Field.ClearBullets();
            StartPhase(current + 1);
        }

        private void StartPhase(int index)
        {
            current = index;
            if (IsDefeated)
            {
                Stop();
                return;
            }
            health = phaseHealth[current];
            Play(PatternFile, phases[current]);
        }
    }
}
