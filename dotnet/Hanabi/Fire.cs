using System.Collections.Generic;

namespace Hanabi
{
    // A property set with ':'.
    internal sealed class PropSetting
    {
        public Prop Prop;
        public Expr Value;
        public Loc Loc;
    }

    // Where `place` puts something, relative to what is around it.
    internal struct Placement
    {
        public double Turn, Out, Side, Scale, Boost;
    }

    internal sealed class PlaceStmt : Stmt
    {
        public static readonly string[] Names = { "turn", "out", "side", "scale", "boost" };

        // In the order they were written. Each key is an index in Names.
        private readonly KeyValuePair<int, NumberExpr>[] settings;
        public PlaceStmt(KeyValuePair<int, NumberExpr>[] settings) => this.settings = settings;

        public override Signal Run(Env env, Actor self)
        {
            self.World.Burn(Loc);
            var p = new Placement { Scale = 1 };
            foreach (var s in settings)
            {
                var v = s.Value.Get(env, self);
                switch (s.Key)
                {
                    case 0: p.Turn = v; break;
                    case 1: p.Out = v; break;
                    case 2: p.Side = v; break;
                    case 3: p.Scale = v; break;
                    default: p.Boost = v; break;
                }
            }
            self.World.Volley.Place(p);
            return Signal.None;
        }
    }

    internal sealed class ShapeLink
    {
        public Decl Shape;
        public Call Call;
        public Scope LabelScope; // null without `as`
        public Loc Loc;
    }

    // `fire ring(8) as i of stack(3) of Petal(i) speed: 2`
    internal sealed class FireStmt : Stmt
    {
        public ShapeLink[] Shapes;
        public PropSetting[] Settings; // worked out once per volley, by the shooter

        // At most one of these two.
        public Decl Bullet;
        public Block Body;

        public Call BulletCall;
        public Scope BulletCallScope;
        public Scope BodyScope;

        public override Signal Run(Env env, Actor self)
        {
            var world = self.World;
            var volley = world.Volley;
            volley.Begin(this, env, self);

            var spots = volley.Spots;
            for (var index = 0; index < spots.Count; index++)
            {
                var spot = spots[index];
                var b = world.Spawn(self, Loc);
                if (b == null) continue;
                if (Bullet != null) Prepare(b, self, spot.Env, index, spots.Count);
                else if (Body != null)
                {
                    var own = new Env(null, BodyScope.SlotCount);
                    own.Slots[0] = index;
                    own.Slots[1] = spots.Count;
                    // Its own copy of the variables around it, so it keeps the values from when it was fired.
                    foreach (var c in BodyScope.Copies) own.Slots[c.Key] = c.Value.Owner(spot.Env, self).Slots[c.Value.Slot];
                    b.Body = Body;
                    b.BodyEnv = own;
                }
                for (var i = 0; i < Settings.Length; i++) Props.Set(b, Settings[i].Prop, volley.Settings[i], Settings[i].Loc);

                var dir = b.Direction;
                b.X += Angles.Sin(dir) * spot.Forward + Angles.Cos(dir) * spot.Side;
                b.Y += -Angles.Cos(dir) * spot.Forward + Angles.Sin(dir) * spot.Side;
                b.Direction = dir + spot.Turn;
                b.Speed = b.Speed * spot.Scale + spot.Boost;
            }
            spots.Clear();
            return Signal.None;
        }

        // Gives a bullet the settings and the script of a `bullet` declaration.
        private void Prepare(Bullet b, Actor shooter, Env env, int index, int count)
        {
            // The scope of the arguments adds index and count around the call.
            var outer = new Env(env, BulletCallScope.SlotCount);
            outer.Slots[0] = index;
            outer.Slots[1] = count;
            var own = BulletCall.Bind(outer, shooter);
            foreach (var s in Bullet.CompiledSettings) Props.Set(b, s.Prop, s.Value.Eval(own, shooter), s.Loc);
            own.Slots[Bullet.Params.Count] = index;
            own.Slots[Bullet.Params.Count + 1] = count;
            b.Body = Bullet.Block;
            b.BodyEnv = own;
        }
    }

    // The bullets of one `fire`, while they are being placed. The chain of shapes is a set of nested loops:
    // each shape places its bullets relative to every placement of the shape before it.
    internal sealed class Volley
    {
        internal struct Spot
        {
            public double Side, Forward, Turn, Scale, Boost;
            public Env Env;
        }

        private struct Level
        {
            public Spot Around;
            public double Count;
        }

        public readonly List<Spot> Spots = new List<Spot>();
        public Value[] Settings = new Value[4];

        private Level[] levels = new Level[4];
        private int depth;
        private FireStmt fire;
        private Actor self;

        public void Begin(FireStmt fire, Env env, Actor self)
        {
            this.fire = fire;
            this.self = self;
            Spots.Clear();
            if (Settings.Length < fire.Settings.Length) Settings = new Value[fire.Settings.Length];
            if (levels.Length < fire.Shapes.Length) levels = new Level[fire.Shapes.Length];
            for (var i = 0; i < fire.Settings.Length; i++) Settings[i] = fire.Settings[i].Value.Eval(env, self);
            depth = -1;
            Visit(new Spot { Scale = 1, Env = env });
        }

        private void Visit(Spot around)
        {
            if (depth + 1 == fire.Shapes.Length)
            {
                Spots.Add(around);
                return;
            }
            depth++;
            levels[depth] = new Level { Around = around };
            var link = fire.Shapes[depth];
            var env = link.Call.Bind(around.Env, self);
            try
            {
                link.Shape.Block.Run(env, self);
            }
            catch (HanabiException e) when (e.Loc.InPrelude)
            {
                // Point at the user's code, not at the inside of a built-in shape.
                throw new HanabiException($"In {link.Shape.Name}(): {e.Message}", link.Loc);
            }
            depth--;
        }

        public void Place(Placement p)
        {
            var spot = levels[depth].Around;
            var labels = fire.Shapes[depth].LabelScope;
            if (labels != null)
            {
                spot.Env = new Env(spot.Env, labels.SlotCount);
                spot.Env.Slots[0] = levels[depth].Count++;
            }
            var turn = spot.Turn + p.Turn;
            spot.Side += Angles.Sin(turn) * p.Out + Angles.Cos(turn) * p.Side;
            spot.Forward += Angles.Cos(turn) * p.Out - Angles.Sin(turn) * p.Side;
            spot.Turn = turn;
            spot.Boost = spot.Boost * p.Scale + p.Boost;
            spot.Scale *= p.Scale;
            Visit(spot);
        }
    }
}
