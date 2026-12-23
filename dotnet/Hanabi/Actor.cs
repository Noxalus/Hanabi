using System;
using System.Collections.Generic;

namespace Hanabi
{
    /// <summary>Something that runs a script: a bullet, or the emitter that a pattern plays on.</summary>
    public abstract class Actor
    {
        internal World World;
        internal Actor Parent;
        internal HanabiProgram Program;
        internal Env Globals;
        internal bool Dead;

        // Run on the first frame.
        internal Block Body;
        internal Env BodyEnv;

        internal readonly List<ScriptThread> Threads = new List<ScriptThread>();
        private readonly List<Tween> tweens = new List<Tween>();

        /// <summary>Position in pixels, from the left of the field.</summary>
        public double X { get; set; }

        /// <summary>Position in pixels, from the top of the field. It grows downwards.</summary>
        public double Y { get; set; }

        /// <summary>Degrees. 0 is up, and it grows clockwise.</summary>
        public double Direction { get; set; }

        /// <summary>Pixels per frame.</summary>
        public double Speed { get; set; }

        internal double Turn, Acceleration, Bounces;

        /// <summary>The kind of bullet. What it means is up to the game.</summary>
        public int Type { get; internal set; }

        /// <summary>Scale of the bullet and of its hitbox.</summary>
        public double Size { get; internal set; }

        /// <summary>Above 0, a laser this long that starts at the position.</summary>
        public double Length { get; internal set; }

        /// <summary>Whether it can hit the player.</summary>
        public bool Armed { get; internal set; }

        /// <summary>Frames since it started.</summary>
        public int Age { get; private set; }

        internal double VelocityX => Speed * Angles.Sin(Direction);
        internal double VelocityY => -Speed * Angles.Cos(Direction);

        internal void SetVelocity(double vx, double vy)
        {
            Speed = Math.Sqrt(vx * vx + vy * vy);
            if (Speed > 0) Direction = Angles.Of(vx, vy);
        }

        internal void Reset(World world, Actor parent, double x, double y, double direction, double speed)
        {
            World = world;
            Parent = parent;
            Program = parent?.Program;
            Globals = parent?.Globals;
            X = x;
            Y = y;
            Direction = direction;
            Speed = speed;
            Turn = Acceleration = Bounces = Length = 0;
            Type = 1;
            Size = 1;
            Armed = true;
            Age = 0;
            Dead = false;
        }

        // Lets go of everything the script used.
        internal void Release()
        {
            Dead = true;
            Body = null;
            BodyEnv = null;
            tweens.Clear();
            foreach (var t in Threads) World.Recycle(t);
            Threads.Clear();
        }

        // Runs a statement next to whatever this actor is already doing.
        internal void StartThread(Block block, Env env, ScriptThread parent = null)
        {
            World.Burn(block.Loc);
            var thread = World.NewThread();
            thread.Wake = World.Now;
            thread.Parent = parent;
            thread.Push(block, env);
            Threads.Add(thread);
        }

        internal void CancelTween(Env target, int key)
        {
            for (var i = tweens.Count - 1; i >= 0; i--)
            {
                if (tweens[i].Target == target && tweens[i].Key == key) tweens.RemoveAt(i);
            }
        }

        internal void AddTween(Tween tween)
        {
            CancelTween(tween.Target, tween.Key);
            tweens.Add(tween);
        }

        internal void Tick()
        {
            try
            {
                Advance();
            }
            catch (HanabiException e)
            {
                e.Program = Program;
                throw;
            }
        }

        private void Advance()
        {
            if (Dead) return;
            if (Body != null)
            {
                var block = Body;
                var env = BodyEnv;
                Body = null;
                BodyEnv = null;
                World.Now = World.Frame;
                if (!block.Sync) StartThread(block, env);
                else if (block.Run(env, this) == Signal.Vanish) Dead = true;
            }
            if (Threads.Count > 0) RunThreads();
            if (Dead) return;
            if (tweens.Count > 0) RunTweens();
            Speed += Acceleration;
            Direction += Turn;
            if (Speed != 0)
            {
                X += Speed * Angles.Sin(Direction);
                Y -= Speed * Angles.Cos(Direction);
                if (Bounces > 0) Bounce();
            }
            Age++;
        }

        private void RunThreads()
        {
            // Threads started during this loop are appended, and run right away.
            for (var i = 0; i < Threads.Count && !Dead; i++) RunThread(Threads[i]);
            var kept = 0;
            for (var i = 0; i < Threads.Count; i++)
            {
                var t = Threads[i];
                if (t.Done) World.Recycle(t);
                else Threads[kept++] = t;
            }
            Threads.RemoveRange(kept, Threads.Count - kept);
        }

        private void RunThread(ScriptThread t)
        {
            while (!t.Done && !Dead && t.Pending == 0 && t.Wake <= World.Frame + 1e-9)
            {
                World.Now = t.Wake;
                World.CurrentThread = t;
                var step = t.Advance(this);
                if (step == Step.Wait) t.Wake += t.WaitTime;
                if (step != Step.Pop) continue;
                t.Done = true;
                if (t.Signal == Signal.Vanish) Dead = true;
                var parent = t.Parent;
                if (parent == null) return;
                parent.JoinWake = Math.Max(parent.JoinWake, t.Wake);
                if (--parent.Pending > 0) return;
                parent.Wake = parent.JoinWake;
                t = parent;
            }
        }

        private void RunTweens()
        {
            var kept = 0;
            for (var i = 0; i < tweens.Count; i++)
            {
                var t = tweens[i];
                var k = Math.Min(1, ++t.Elapsed / t.Time);
                var value = k == 1 ? t.To : t.From + (t.To - t.From) * Ease(t.Ease, k);
                if (t.Target != null) t.Target.Slots[t.Key] = value;
                else Props.Set(this, (Prop)t.Key, value, t.Loc);
                if (k < 1) tweens[kept++] = t;
            }
            tweens.RemoveRange(kept, tweens.Count - kept);
        }

        private static double Ease(Easing ease, double t)
        {
            switch (ease)
            {
                case Easing.In: return t * t;
                case Easing.Out: return t * (2 - t);
                case Easing.InOut: return t * t * (3 - 2 * t);
                default: return t;
            }
        }

        // Bounces off the left, right and top edges. The bottom stays open.
        private void Bounce()
        {
            var vx = VelocityX;
            var vy = VelocityY;
            if ((X < 0 && vx < 0) || (X > World.Width && vx > 0))
            {
                X = X < 0 ? -X : 2 * World.Width - X;
                Direction = -Direction;
                Bounces--;
            }
            if (Bounces > 0 && Y < 0 && vy < 0)
            {
                Y = -Y;
                Direction = 180 - Direction;
                Bounces--;
            }
        }

        internal bool IsOutside()
        {
            var m = World.Margin;
            var endX = X + Length * Angles.Sin(Direction);
            var endY = Y - Length * Angles.Cos(Direction);
            return Math.Max(X, endX) < -m || Math.Min(X, endX) > World.Width + m
                || Math.Max(Y, endY) < -m || Math.Min(Y, endY) > World.Height + m;
        }
    }

    /// <summary>
    /// One bullet on screen. Bullet objects are reused: once a bullet is gone, its object can come back as another one
    /// with a new <see cref="Id"/>. So read bullets from <see cref="Hanabi.World.Bullets"/> every frame.
    /// </summary>
    public sealed class Bullet : Actor
    {
        internal bool HasFired;

        /// <summary>Different for every bullet that a world fires.</summary>
        public long Id { get; internal set; }

        /// <summary>
        /// Takes this bullet out of the game, for example after it hit something. It stops moving and hitting right away,
        /// and leaves <see cref="Hanabi.World.Bullets"/> at the next step.
        /// </summary>
        public void Remove() => Dead = true;

        /// <summary>False once the bullet was removed.</summary>
        public bool IsAlive => !Dead;
    }

    /// <summary>
    /// A pattern that is playing: the boss, or any other enemy. The script can move it, and so can the game,
    /// by setting <see cref="Actor.X"/> and <see cref="Actor.Y"/> between two steps.
    /// </summary>
    public sealed class Emitter : Actor
    {
        /// <summary>The pattern reached its end, or was stopped. Its bullets may still be on screen.</summary>
        public bool Finished => Dead || (Body == null && Threads.Count == 0);

        /// <summary>Ends the pattern, for example because the enemy was destroyed. Its bullets stay on screen.</summary>
        public void Stop() => Dead = true;
    }

    internal enum Easing { Linear, In, Out, InOut }

    // Changes a property (no target) or a variable (the target is where it is stored) over `Time` frames.
    internal struct Tween
    {
        public Env Target;
        public int Key;
        public double From, To, Time, Elapsed;
        public Easing Ease;
        public Loc Loc;
    }
}
