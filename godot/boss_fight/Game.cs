using Godot;
using HanabiGodot;

namespace BossFight
{
    /// <summary>The rules: when the fight starts, who won, and what the screen says about it.</summary>
    public partial class Game : Node2D
    {
        [Export] private HanabiField field;
        [Export] private Player player;
        [Export] private Boss boss;

        [ExportGroup("Screen")]
        [Export] private ColorRect healthBar;
        [Export] private Label phase;
        [Export] private Label lives;
        [Export] private Label message;

        private bool playing;

        public override void _Ready()
        {
            field.PlayerHit += _ => player.Hurt();
            Begin();
        }

        private void Begin()
        {
            field.ClearBullets();
            player.Begin();
            boss.Begin();
            message.Text = "";
            playing = true;
        }

        public override void _PhysicsProcess(double delta)
        {
            if (playing && boss.IsDefeated) End("You win!");
            else if (playing && player.Lives == 0) End("Game over");
            else if (!playing && Input.IsPhysicalKeyPressed(Key.Enter)) Begin();

            healthBar.Scale = new Vector2(boss.Health, 1);
            phase.Text = boss.PhaseName;
            lives.Text = $"Lives {player.Lives}";
        }

        private void End(string result)
        {
            playing = false;
            boss.Leave();
            player.Leave();
            field.ClearBullets();
            message.Text = $"{result}\nPress Enter to play again";
        }
    }
}
