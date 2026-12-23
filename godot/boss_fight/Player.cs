using Godot;
using HanabiGodot;

namespace BossFight
{
    /// <summary>Moves, shoots and gets hurt.</summary>
    public partial class Player : Node2D
    {
        [Export] private HanabiField field;
        [Export] private Boss boss;
        [Export] private PackedScene shot;

        [ExportGroup("In pixels per second")]
        [Export] private float speed = 240;
        [Export] private float slowSpeed = 110;

        [ExportGroup("In seconds")]
        [Export] private double timeBetweenShots = 0.07;
        [Export] private double safeTimeAfterHit = 2;

        [ExportGroup("")]
        [Export] private int startingLives = 3;

        private const float Edge = 10; // how close the player can get to the edge of the field

        private Vector2 start;
        private double nextShot;
        private double safeTime;

        public int Lives { get; private set; }

        public override void _Ready() => start = Position;

        public void Begin()
        {
            SetPhysicsProcess(true);
            Position = start;
            Lives = startingLives;
            safeTime = 0;
        }

        public void Leave()
        {
            Hide();
            SetPhysicsProcess(false);
        }

        /// <summary>Loses a life, unless it lost one just before.</summary>
        public void Hurt()
        {
            if (safeTime > 0 || Lives == 0) return;
            Lives--;
            safeTime = safeTimeAfterHit;
            Position = start;
            field.ClearBullets();
        }

        public override void _PhysicsProcess(double delta)
        {
            Move((float)delta);
            nextShot -= delta;
            if (Input.IsPhysicalKeyPressed(Key.Space) && nextShot <= 0)
            {
                nextShot = timeBetweenShots;
                foreach (var side in new[] { -6, 6 }) Shoot(Position + new Vector2(side, -15));
            }
            safeTime -= delta;
            Visible = safeTime <= 0 || Mathf.PosMod(safeTime, 0.2) < 0.1;
        }

        private void Move(float delta)
        {
            var direction = Input.GetVector("ui_left", "ui_right", "ui_up", "ui_down");
            var position = Position + direction * (Input.IsPhysicalKeyPressed(Key.Shift) ? slowSpeed : speed) * delta;
            Position = position.Clamp(new Vector2(Edge, Edge), field.Size - new Vector2(Edge, Edge));
        }

        private void Shoot(Vector2 from)
        {
            var fired = shot.Instantiate<Shot>();
            fired.Position = from;
            fired.Target = boss;
            AddSibling(fired);
        }
    }
}
