using System.Collections.Generic;
using Godot;
using Hanabi;

namespace HanabiGodot
{
    /// <summary>
    /// The area that bullets fly in, with its top left corner at this node. It runs the patterns 60 times per second,
    /// draws the bullets and checks if they hit the player.
    /// </summary>
    [Tool, GlobalClass]
    public partial class HanabiField : Node2D
    {
        private const int StepsPerSecond = 60;
        private const int MaxStepsPerTick = 4; // slows the game down rather than freezing it

        private readonly List<HanabiEmitter> emitters = new List<HanabiEmitter>();
        private World world;
        private BulletRenderer renderer;
        private Vector2 size = new Vector2(384, 448);
        private float difficulty = 1;
        private double time; // in steps

        /// <summary>Emitted when a bullet touches the player.</summary>
        [Signal] public delegate void PlayerHitEventHandler(int bulletType);

        /// <summary>In pixels, the unit of the scripts. Set it before anything plays.</summary>
        [Export]
        public Vector2 Size
        {
            get => size;
            set
            {
                size = value;
                QueueRedraw();
            }
        }

        /// <summary>What scripts read as `difficulty`. It can change at any time.</summary>
        [Export]
        public float Difficulty
        {
            get => difficulty;
            set
            {
                difficulty = value;
                if (world != null) world.Difficulty = value;
            }
        }

        /// <summary>The same seed gives the same bullets, if the player moves the same way. 0: different every time.</summary>
        [Export] public uint Seed { get; set; }

        [Export] public int MaxBullets { get; set; } = 10000;

        [ExportGroup("Player")]

        /// <summary>What bullets aim at.</summary>
        [Export] public Node2D Player { get; set; }

        /// <summary>Radius of the player's hitbox, in pixels of the field.</summary>
        [Export] public float PlayerRadius { get; set; } = 2.5f;

        [Export] public bool RemoveBulletThatHits { get; set; } = true;

        [ExportGroup("Look")]

        /// <summary>The first one is type 1. Later ones are drawn on top. A type without one is a coloured disc.</summary>
        [Export] public Godot.Collections.Array<HanabiBulletType> BulletTypes { get; set; } = new Godot.Collections.Array<HanabiBulletType>();

        /// <summary>The field that emitters use when they don't name one.</summary>
        public static HanabiField Active { get; private set; }

        /// <summary>The simulation behind this field.</summary>
        public World World => world ??= new World(new WorldOptions
        {
            Width = Size.X,
            Height = Size.Y,
            Difficulty = Difficulty,
            Seed = Seed == 0 ? GD.Randi() : Seed,
            MaxBullets = MaxBullets,
            HitRadius = type => FindType(type)?.HitRadius ?? 4,
        });

        public int BulletCount => World.Bullets.Count;

        /// <summary>
        /// Plays a pattern at a global position, without a <see cref="HanabiEmitter"/>.
        /// Without a name, it plays main, or the last pattern.
        /// </summary>
        public Emitter Play(HanabiProgram program, string pattern, Vector2 globalPosition)
        {
            var at = ToLocal(globalPosition);
            return World.Play(program, string.IsNullOrEmpty(pattern) ? null : pattern, at.X, at.Y);
        }

        /// <summary>Removes every bullet, for a bomb or the end of a phase. Patterns keep playing.</summary>
        public void ClearBullets() => World.ClearBullets();

        /// <summary>Removes every bullet and plays all patterns from their beginning.</summary>
        public void Restart() => Restart(null);

        private void Restart(HanabiProgram except)
        {
            world = null;
            time = 0;
            var playing = emitters.ToArray();
            emitters.Clear();
            foreach (var e in playing) e.OnFieldReset(except == null || !e.Plays(except));
        }

        internal void Add(HanabiEmitter emitter) => emitters.Add(emitter);
        internal void Remove(HanabiEmitter emitter) => emitters.Remove(emitter);

        internal HanabiBulletType FindType(int type) => type >= 1 && type <= BulletTypes.Count ? BulletTypes[type - 1] : null;

        public override void _EnterTree()
        {
            if (Engine.IsEditorHint()) return;
            Active ??= this;
            ProcessPhysicsPriority = 100; // after the player and the enemies have moved
        }

        public override void _ExitTree()
        {
            if (Active == this) Active = null;
        }

        public override void _Ready()
        {
            if (Engine.IsEditorHint()) return;
            renderer = new BulletRenderer(this);
            // Godot can't tell by itself how far the bullets are.
            RenderingServer.CanvasItemSetCustomRect(GetCanvasItem(), true, new Rect2(Vector2.Zero, Size).Grow(1000));
        }

        public override void _Draw()
        {
            if (Engine.IsEditorHint()) DrawRect(new Rect2(Vector2.Zero, Size), Colors.Orange, false);
            else renderer?.Draw();
        }

        public override void _PhysicsProcess(double delta)
        {
            if (Engine.IsEditorHint()) return;
            time = Mathf.Min(time + delta * StepsPerSecond, MaxStepsPerTick);
            while (time >= 1 - 1e-6)
            {
                time--;
                if (!Step()) break;
            }
            renderer.Update(World.Bullets);
        }

        private bool Step()
        {
            if (IsInstanceValid(Player))
            {
                var position = ToLocal(Player.GlobalPosition);
                World.PlayerX = position.X;
                World.PlayerY = position.Y;
            }
            foreach (var e in emitters) e.BeforeStep();
            try
            {
                World.Step();
            }
            catch (HanabiException e)
            {
                // A world can't go on after a failure. The other patterns start again, and this one does when its file is fixed.
                GD.PushError($"A Hanabi script failed. {e.Format(e.Program.Source)}");
                Restart(e.Program);
                return false;
            }
            // Backwards, because an emitter that is finished leaves the list. Its signal could remove others too.
            for (var i = emitters.Count - 1; i >= 0; i--)
            {
                if (i < emitters.Count) emitters[i].AfterStep();
            }
            CheckHit();
            return true;
        }

        private void CheckHit()
        {
            if (!IsInstanceValid(Player)) return;
            var hit = World.HitTest(World.PlayerX, World.PlayerY, PlayerRadius);
            if (hit == null) return;
            if (RemoveBulletThatHits) hit.Remove();
            EmitSignal(SignalName.PlayerHit, hit.Type);
        }
    }
}
