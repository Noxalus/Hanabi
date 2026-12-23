using System;
using System.Collections.Generic;

namespace Hanabi
{
    /// <summary>Settings of a <see cref="World"/>. The defaults are the ones of the playground.</summary>
    public sealed class WorldOptions
    {
        /// <summary>Width of the field, in pixels.</summary>
        public double Width { get; set; } = 384;

        /// <summary>Height of the field, in pixels.</summary>
        public double Height { get; set; } = 448;

        /// <summary>How far outside the field a bullet can go before it disappears.</summary>
        public double Margin { get; set; } = 64;

        /// <summary>The same seed, difficulty and player movement always give the same bullets.</summary>
        public uint Seed { get; set; } = 1;

        /// <summary>See <see cref="World.Difficulty"/>.</summary>
        public double Difficulty { get; set; } = 1;

        /// <summary>Bullets fired beyond this many are refused, and counted in <see cref="World.Dropped"/>.</summary>
        public int MaxBullets { get; set; } = 10000;

        /// <summary>Gives the hitbox radius of a bullet type, at size 1. 4 for every type if left out.</summary>
        public Func<int, double> HitRadius { get; set; }
    }

    /// <summary>One running simulation: the patterns that are playing, and all their bullets.</summary>
    public sealed class World
    {
        private const int Fuel = 400000;

        private readonly List<Bullet> bullets = new List<Bullet>();
        private readonly List<Emitter> emitters = new List<Emitter>();
        private readonly Stack<Bullet> spareBullets = new Stack<Bullet>();
        private readonly Stack<ScriptThread> spareThreads = new Stack<ScriptThread>();
        private readonly Func<int, double> hitRadius;
        private double difficulty;
        private uint random;
        private int fuel;
        private long lastId;

        internal readonly Volley Volley = new Volley();
        internal ScriptThread CurrentThread;
        internal double Now; // like Frame, but keeps the fraction of waits such as 2.5
        internal int CallDepth;

        /// <summary>Creates an empty world.</summary>
        public World(WorldOptions options = null)
        {
            options ??= new WorldOptions();
            Width = options.Width;
            Height = options.Height;
            Margin = options.Margin;
            MaxBullets = options.MaxBullets;
            Difficulty = options.Difficulty;
            hitRadius = options.HitRadius ?? (_ => 4);
            random = options.Seed;
            PlayerX = Width / 2;
            PlayerY = Height * 0.85;
        }

        /// <summary>Width of the field, in pixels.</summary>
        public double Width { get; }

        /// <summary>Height of the field, in pixels.</summary>
        public double Height { get; }

        /// <summary>How far outside the field a bullet can go before it disappears.</summary>
        public double Margin { get; }

        /// <summary>Most bullets at once.</summary>
        public int MaxBullets { get; }

        /// <summary>Position of the player. Set it before every step.</summary>
        public double PlayerX { get; set; }

        /// <summary>Position of the player. Set it before every step.</summary>
        public double PlayerY { get; set; }

        /// <summary>What scripts read as `difficulty`. Any number; the game picks the scale and can change it at any time.</summary>
        public double Difficulty
        {
            get => difficulty;
            set
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentException("The difficulty has to be a number.");
                difficulty = value;
            }
        }

        /// <summary>Steps played so far.</summary>
        public int Frame { get; private set; }

        /// <summary>How many bullets were refused because of <see cref="MaxBullets"/>.</summary>
        public int Dropped { get; private set; }

        /// <summary>All bullets, oldest first.</summary>
        public IReadOnlyList<Bullet> Bullets => bullets;

        /// <summary>
        /// Starts a pattern, by default `main`, at a position, by default the top centre. It begins at the next step.
        /// Several patterns can play at once, from the same program or from different ones.
        /// </summary>
        public Emitter Play(HanabiProgram program, string pattern = null, double? x = null, double? y = null)
        {
            var decl = program.FindPattern(pattern);
            var emitter = new Emitter();
            emitter.Reset(this, null, x ?? Width / 2, y ?? Height * 0.22, 180, 0);
            fuel = Fuel;
            CallDepth = 0;
            program.Prepare(emitter, decl);
            emitters.Add(emitter);
            return emitter;
        }

        /// <summary>
        /// Advances by one frame. Call it 60 times per second, whatever the frame rate of the game.
        /// If a script fails it throws a <see cref="HanabiException"/>, and the world shouldn't be used any more.
        /// </summary>
        public void Step()
        {
            fuel = Fuel;
            CallDepth = 0;
            var kept = 0;
            for (var i = 0; i < emitters.Count; i++)
            {
                var e = emitters[i];
                e.Tick();
                if (e.Dead) e.Release();
                else emitters[kept++] = e;
            }
            emitters.RemoveRange(kept, emitters.Count - kept);

            // Bullets fired during this loop are appended, and get their first tick right away.
            for (var i = 0; i < bullets.Count; i++)
            {
                var b = bullets[i];
                b.Tick();
                if (!b.Dead && b.IsOutside()) b.Dead = true;
            }
            kept = 0;
            for (var i = 0; i < bullets.Count; i++)
            {
                var b = bullets[i];
                if (b.Dead) Recycle(b);
                else bullets[kept++] = b;
            }
            bullets.RemoveRange(kept, bullets.Count - kept);
            Frame++;
        }

        /// <summary>Removes every bullet, for a bomb or the end of a phase. Patterns keep playing.</summary>
        public void ClearBullets()
        {
            foreach (var b in bullets) Recycle(b);
            bullets.Clear();
        }

        /// <summary>The first armed bullet that touches a circle, or null.</summary>
        public Bullet HitTest(double x, double y, double radius = 0)
        {
            for (var i = 0; i < bullets.Count; i++)
            {
                var b = bullets[i];
                if (b.Dead || !b.Armed) continue;
                var hit = hitRadius(b.Type) * b.Size;
                if (hit <= 0) continue;
                var dx = x - b.X;
                var dy = y - b.Y;
                if (b.Length > 0) // distance to the segment that starts at the bullet
                {
                    var ux = Angles.Sin(b.Direction);
                    var uy = -Angles.Cos(b.Direction);
                    var along = Math.Max(0, Math.Min(b.Length, dx * ux + dy * uy));
                    dx -= along * ux;
                    dy -= along * uy;
                }
                if (dx * dx + dy * dy < (hit + radius) * (hit + radius)) return b;
            }
            return null;
        }

        internal double Random() // mulberry32
        {
            unchecked
            {
                random += 0x6d2b79f5;
                var t = (random ^ (random >> 15)) * (1 | random);
                t = (t + (t ^ (t >> 7)) * (61 | t)) ^ t;
                return (t ^ (t >> 14)) / 4294967296.0;
            }
        }

        // Counts work, so that a loop that never waits is an error and not a freeze.
        internal void Burn(Loc loc)
        {
            if (--fuel < 0) throw new HanabiException("This does too much work in a single frame. Is a loop missing a wait?", loc);
        }

        internal Bullet Spawn(Actor parent, Loc loc)
        {
            Burn(loc);
            if (bullets.Count >= MaxBullets)
            {
                Dropped++;
                return null;
            }
            if (parent is Bullet shooter) shooter.HasFired = true;
            var b = spareBullets.Count > 0 ? spareBullets.Pop() : new Bullet();
            b.Reset(this, parent, parent.X, parent.Y, parent.Direction, 2);
            b.Id = ++lastId;
            bullets.Add(b);
            return b;
        }

        private void Recycle(Bullet b)
        {
            b.Release();
            b.Parent = null;
            // The bullets it fired can still read `parent`, so it has to keep its last values.
            if (!b.HasFired) spareBullets.Push(b);
        }

        internal ScriptThread NewThread() => spareThreads.Count > 0 ? spareThreads.Pop() : new ScriptThread();

        internal void Recycle(ScriptThread thread)
        {
            thread.Reset();
            spareThreads.Push(thread);
        }
    }
}
