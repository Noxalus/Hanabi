using System;
using System.Globalization;

namespace Hanabi
{
    // Everything a pattern can assign on whoever runs it.
    internal enum Prop { X, Y, Dir, Speed, Turn, Accel, Size, Length, Bounce, Vx, Vy, Type, Armed }

    internal static class Props
    {
        public static readonly string[] Names = { "x", "y", "dir", "speed", "turn", "accel", "size", "length", "bounce", "vx", "vy", "type", "armed" };

        public static bool TryFind(string name, out Prop prop)
        {
            var i = Array.IndexOf(Names, name);
            prop = (Prop)i;
            return i >= 0;
        }

        public static Value Get(Actor a, Prop prop)
        {
            switch (prop)
            {
                case Prop.X: return a.X;
                case Prop.Y: return a.Y;
                case Prop.Dir: return a.Direction;
                case Prop.Speed: return a.Speed;
                case Prop.Turn: return a.Turn;
                case Prop.Accel: return a.Acceleration;
                case Prop.Size: return a.Size;
                case Prop.Length: return a.Length;
                case Prop.Bounce: return a.Bounces;
                case Prop.Vx: return a.VelocityX;
                case Prop.Vy: return a.VelocityY;
                case Prop.Type: return (double)a.Type;
                default: return a.Armed;
            }
        }

        public static void Set(Actor a, Prop prop, Value value, Loc loc)
        {
            if (prop == Prop.Armed)
            {
                if (!value.IsBool) throw WrongType(prop, "boolean", value, loc);
                a.Armed = value.Bool;
                return;
            }
            if (!value.IsNumber) throw WrongType(prop, "number", value, loc);
            var v = value.Number;
            if (double.IsNaN(v) || double.IsInfinity(v))
            {
                throw new HanabiException($"'{Names[(int)prop]}' would become {Show(v)}. Is something divided by zero?", loc);
            }
            switch (prop)
            {
                case Prop.X: a.X = v; break;
                case Prop.Y: a.Y = v; break;
                case Prop.Dir: a.Direction = v; break;
                case Prop.Speed: a.Speed = v; break;
                case Prop.Turn: a.Turn = v; break;
                case Prop.Accel: a.Acceleration = v; break;
                case Prop.Size: a.Size = v; break;
                case Prop.Length: a.Length = v; break;
                case Prop.Bounce: a.Bounces = v; break;
                case Prop.Vx: a.SetVelocity(v, a.VelocityY); break;
                case Prop.Vy: a.SetVelocity(a.VelocityX, v); break;
                case Prop.Type:
                    if (v != (int)v) throw new HanabiException($"'type' needs a whole number, but got {Show(v)}.", loc);
                    a.Type = (int)v;
                    break;
            }
        }

        private static HanabiException WrongType(Prop prop, string needed, Value value, Loc loc) =>
            new HanabiException($"'{Names[(int)prop]}' needs a {needed}, but got a {value.TypeName}.", loc);

        private static string Show(double v) => v.ToString("R", CultureInfo.InvariantCulture);
    }
}
