using Godot;

namespace BossFight
{
    /// <summary>What the player shoots. It flies up until it hits the boss or leaves the screen.</summary>
    public partial class Shot : Node2D
    {
        /// <summary>In pixels per second.</summary>
        [Export] private float speed = 750;
        [Export] private int damage = 1;

        public Boss Target { get; set; }

        public override void _PhysicsProcess(double delta)
        {
            Position += Vector2.Up * speed * (float)delta;
            if (Target.IsAt(GlobalPosition))
            {
                Target.Damage(damage);
                QueueFree();
            }
            else if (Position.Y < 0)
            {
                QueueFree();
            }
        }
    }
}
