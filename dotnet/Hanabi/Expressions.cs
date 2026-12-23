using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Hanabi
{
    // A compiled expression. Nothing here creates garbage, apart from lists and calls to a `def`.
    internal abstract class Expr
    {
        public Loc Loc;
        public abstract Value Eval(Env env, Actor self);
    }

    internal sealed class ConstantExpr : Expr
    {
        private readonly Value value;
        public ConstantExpr(Value value) => this.value = value;
        public override Value Eval(Env env, Actor self) => value;
    }

    internal sealed class VariableExpr : Expr
    {
        private readonly Address address;
        public VariableExpr(Address address) => this.address = address;
        public override Value Eval(Env env, Actor self) => address.Owner(env, self).Slots[address.Slot];
    }

    internal sealed class PropExpr : Expr
    {
        private readonly Prop prop;
        private readonly bool ofParent;

        public PropExpr(Prop prop, bool ofParent)
        {
            this.prop = prop;
            this.ofParent = ofParent;
        }

        public override Value Eval(Env env, Actor self) => Props.Get(ofParent ? self.Parent ?? self : self, prop);
    }

    // What a script can read but not change.
    internal enum Reading { Aim, Age, Difficulty, Width, Height, PlayerX, PlayerY }

    internal sealed class ReadingExpr : Expr
    {
        public static readonly string[] Names = { "aim", "age", "difficulty", "width", "height" };

        private readonly Reading reading;
        public ReadingExpr(Reading reading) => this.reading = reading;

        public override Value Eval(Env env, Actor self)
        {
            var world = self.World;
            switch (reading)
            {
                case Reading.Aim: return Angles.Of(world.PlayerX - self.X, world.PlayerY - self.Y);
                case Reading.Age: return (double)self.Age;
                case Reading.Difficulty: return world.Difficulty;
                case Reading.Width: return world.Width;
                case Reading.Height: return world.Height;
                case Reading.PlayerX: return world.PlayerX;
                default: return world.PlayerY;
            }
        }
    }

    internal sealed class ListExpr : Expr
    {
        private readonly Expr[] items;
        public ListExpr(Expr[] items) => this.items = items;

        public override Value Eval(Env env, Actor self)
        {
            var values = new Value[items.Length];
            for (var i = 0; i < values.Length; i++) values[i] = items[i].Eval(env, self);
            return values;
        }
    }

    internal sealed class IndexExpr : Expr
    {
        private readonly Expr list;
        private readonly NumberExpr index;

        public IndexExpr(Expr list, NumberExpr index)
        {
            this.list = list;
            this.index = index;
        }

        public override Value Eval(Env env, Actor self)
        {
            var value = list.Eval(env, self);
            var items = value.List ?? throw new HanabiException($"Only a list can be indexed with [ ], but this is a {value.TypeName}.", Loc);
            var i = Angles.Mod(Math.Floor(index.Get(env, self)), items.Length); // wraps around
            return i >= 0 && i < items.Length ? items[(int)i] : Value.Nothing;
        }
    }

    // Checks that a value is a number.
    internal sealed class NumberExpr
    {
        private readonly Expr value;
        private readonly string what;
        private readonly Loc loc;

        public NumberExpr(Expr value, string what, Loc loc)
        {
            this.value = value;
            this.what = what;
            this.loc = loc;
        }

        public double Get(Env env, Actor self)
        {
            var v = value.Eval(env, self);
            if (v.IsNumber && !double.IsNaN(v.Number)) return v.Number;
            throw new HanabiException($"{what} needs a number, but got {(v.IsNumber ? "an undefined result" : $"a {v.TypeName}")}.", loc);
        }
    }

    // Checks that a value is true or false.
    internal sealed class ConditionExpr
    {
        private readonly Expr value;
        private readonly Loc loc;

        public ConditionExpr(Expr value, Loc loc)
        {
            this.value = value;
            this.loc = loc;
        }

        public bool Get(Env env, Actor self)
        {
            var v = value.Eval(env, self);
            if (v.IsBool) return v.Bool;
            throw new HanabiException($"A condition has to be true or false, but this is a {v.TypeName}.", loc);
        }
    }

    internal sealed class TernaryExpr : Expr
    {
        private readonly ConditionExpr condition;
        private readonly Expr then, other;

        public TernaryExpr(ConditionExpr condition, Expr then, Expr other)
        {
            this.condition = condition;
            this.then = then;
            this.other = other;
        }

        public override Value Eval(Env env, Actor self) => condition.Get(env, self) ? then.Eval(env, self) : other.Eval(env, self);
    }

    internal sealed class NotExpr : Expr
    {
        private readonly ConditionExpr value;
        public NotExpr(ConditionExpr value) => this.value = value;
        public override Value Eval(Env env, Actor self) => !value.Get(env, self);
    }

    internal sealed class NegateExpr : Expr
    {
        private readonly NumberExpr value;
        public NegateExpr(NumberExpr value) => this.value = value;
        public override Value Eval(Env env, Actor self) => -value.Get(env, self);
    }

    internal sealed class LogicExpr : Expr
    {
        private readonly ConditionExpr left, right;
        private readonly bool isAnd;

        public LogicExpr(ConditionExpr left, ConditionExpr right, bool isAnd)
        {
            this.left = left;
            this.right = right;
            this.isAnd = isAnd;
        }

        public override Value Eval(Env env, Actor self) =>
            isAnd ? left.Get(env, self) && right.Get(env, self) : left.Get(env, self) || right.Get(env, self);
    }

    internal enum Operator { Add, Subtract, Multiply, Divide, Modulo, Around, Less, Greater, LessOrEqual, GreaterOrEqual, Equal, NotEqual }

    internal sealed class BinaryExpr : Expr
    {
        private static readonly string[] Symbols = { "+", "-", "*", "/", "%", "~", "<", ">", "<=", ">=", "==", "!=" };

        private readonly Operator op;
        private readonly Expr left, right;

        public BinaryExpr(string symbol, Expr left, Expr right, Loc loc)
        {
            op = (Operator)Array.IndexOf(Symbols, symbol);
            this.left = left;
            this.right = right;
            Loc = loc;
        }

        public override Value Eval(Env env, Actor self)
        {
            var l = left.Eval(env, self);
            var r = right.Eval(env, self);
            if (op == Operator.Equal) return l.Is(r);
            if (op == Operator.NotEqual) return !l.Is(r);
            if (!l.IsNumber || !r.IsNumber)
            {
                throw new HanabiException($"'{Symbols[(int)op]}' works on numbers, but got a {(l.IsNumber ? r : l).TypeName}.", Loc);
            }
            var a = l.Number;
            var b = r.Number;
            switch (op)
            {
                case Operator.Add: return a + b;
                case Operator.Subtract: return a - b;
                case Operator.Multiply: return a * b;
                case Operator.Divide: return a / b;
                case Operator.Modulo: return Angles.Mod(a, b);
                case Operator.Around: return a + (self.World.Random() * 2 - 1) * b;
                case Operator.Less: return a < b;
                case Operator.Greater: return a > b;
                case Operator.LessOrEqual: return a <= b;
                default: return a >= b;
            }
        }
    }

    // The arguments of a call, matched with the parameters of what is called.
    internal sealed class Call
    {
        private readonly Decl target;
        private readonly Expr[] arguments; // one for each parameter, or null to use its default

        public Call(Decl target, Expr[] arguments)
        {
            this.target = target;
            this.arguments = arguments;
        }

        // The variables that the target starts with.
        public Env Bind(Env env, Actor self)
        {
            var inner = new Env(null, target.Scope.SlotCount);
            for (var i = 0; i < arguments.Length; i++)
            {
                inner.Slots[i] = arguments[i] != null ? arguments[i].Eval(env, self) : target.Params[i].CompiledDefault.Eval(inner, self);
            }
            return inner;
        }
    }

    internal sealed class DefExpr : Expr
    {
        // Low enough to never overflow the stack, which would close the game.
        private const int MaxDepth = 200;

        private readonly Decl def;
        private readonly Call call;

        public DefExpr(Decl def, Call call, Loc loc)
        {
            this.def = def;
            this.call = call;
            Loc = loc;
        }

        public override Value Eval(Env env, Actor self)
        {
            var world = self.World;
            world.Burn(Loc);
            if (++world.CallDepth > MaxDepth || !RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw Errors.EndlessCalls();
            var result = def.CompiledValue.Eval(call.Bind(env, self), self);
            world.CallDepth--;
            return result;
        }
    }

    internal enum Function
    {
        Sin, Cos, Abs, Sign, Floor, Ceil, Round, Sqrt, Pow, Min, Max, Clamp, Lerp,
        Rand, RandInt, Chance, Angle, Toward, Distance, Pick, Len,
    }

    internal sealed class FunctionExpr : Expr
    {
        internal readonly struct Signature
        {
            public readonly Function Function;
            public readonly int Least, Most;

            public Signature(Function function, int least, int most)
            {
                Function = function;
                Least = least;
                Most = most;
            }
        }

        public static readonly Dictionary<string, Signature> All = new Dictionary<string, Signature>
        {
            ["sin"] = new Signature(Function.Sin, 1, 1),
            ["cos"] = new Signature(Function.Cos, 1, 1),
            ["abs"] = new Signature(Function.Abs, 1, 1),
            ["sign"] = new Signature(Function.Sign, 1, 1),
            ["floor"] = new Signature(Function.Floor, 1, 1),
            ["ceil"] = new Signature(Function.Ceil, 1, 1),
            ["round"] = new Signature(Function.Round, 1, 1),
            ["sqrt"] = new Signature(Function.Sqrt, 1, 1),
            ["pow"] = new Signature(Function.Pow, 2, 2),
            ["min"] = new Signature(Function.Min, 1, int.MaxValue),
            ["max"] = new Signature(Function.Max, 1, int.MaxValue),
            ["clamp"] = new Signature(Function.Clamp, 3, 3),
            ["lerp"] = new Signature(Function.Lerp, 3, 3),
            ["rand"] = new Signature(Function.Rand, 0, 2),
            ["randint"] = new Signature(Function.RandInt, 2, 2),
            ["chance"] = new Signature(Function.Chance, 1, 1),
            ["angle"] = new Signature(Function.Angle, 2, 2),
            ["toward"] = new Signature(Function.Toward, 2, 2),
            ["distance"] = new Signature(Function.Distance, 2, 2),
            ["pick"] = new Signature(Function.Pick, 1, 1),
            ["len"] = new Signature(Function.Len, 1, 1),
        };

        private readonly Function function;
        private readonly string name;
        private readonly Expr[] arguments;

        public FunctionExpr(Function function, string name, Expr[] arguments)
        {
            this.function = function;
            this.name = name;
            this.arguments = arguments;
        }

        public override Value Eval(Env env, Actor self)
        {
            var world = self.World;
            if (function == Function.Pick || function == Function.Len)
            {
                var value = arguments[0].Eval(env, self);
                var items = value.List ?? throw WrongType("list", value, 0);
                if (function == Function.Len) return (double)items.Length;
                return items[(int)(world.Random() * items.Length)];
            }

            var a = arguments.Length > 0 ? Number(0, env, self) : 1;
            if (function == Function.Min || function == Function.Max)
            {
                for (var i = 1; i < arguments.Length; i++)
                {
                    var next = Number(i, env, self);
                    a = function == Function.Min ? Math.Min(a, next) : Math.Max(a, next);
                }
                return a;
            }

            var b = arguments.Length > 1 ? Number(1, env, self) : 0;
            var c = arguments.Length > 2 ? Number(2, env, self) : 0;
            switch (function)
            {
                case Function.Sin: return Angles.Sin(a);
                case Function.Cos: return Angles.Cos(a);
                case Function.Abs: return Math.Abs(a);
                case Function.Sign: return a > 0 ? 1 : a < 0 ? -1 : a;
                case Function.Floor: return Math.Floor(a);
                case Function.Ceil: return Math.Ceiling(a);
                case Function.Round: return a - Math.Floor(a) >= 0.5 ? Math.Floor(a) + 1 : Math.Floor(a); // halves go up
                case Function.Sqrt: return Math.Sqrt(a);
                case Function.Pow: return Math.Pow(a, b);
                case Function.Clamp: return Math.Max(b, Math.Min(c, a));
                case Function.Lerp: return a + (b - a) * c;
                case Function.Rand: return arguments.Length < 2 ? world.Random() * a : a + world.Random() * (b - a);
                case Function.RandInt: return a + Math.Floor(world.Random() * (b - a + 1));
                case Function.Chance: return world.Random() < a;
                case Function.Angle: return Angles.Of(a, b);
                case Function.Toward: return Angles.Of(a - self.X, b - self.Y);
                case Function.Distance: return Math.Sqrt((a - self.X) * (a - self.X) + (b - self.Y) * (b - self.Y));
                default: throw new InvalidOperationException($"Unknown function {name}");
            }
        }

        private double Number(int i, Env env, Actor self)
        {
            var value = arguments[i].Eval(env, self);
            if (!value.IsNumber) throw WrongType("number", value, i);
            return value.Number;
        }

        private HanabiException WrongType(string needed, Value value, int argument) =>
            new HanabiException($"'{name}' needs a {needed}, but got a {value.TypeName}.", arguments[argument].Loc);
    }
}
