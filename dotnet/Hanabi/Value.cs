using System;

namespace Hanabi
{
    /// <summary>A value in a script: a number, a boolean or a list.</summary>
    internal readonly struct Value
    {
        private static readonly object BoolTag = new object();
        private static readonly object NothingTag = new object();

        public static readonly Value Nothing = new Value(NothingTag, 0);

        // null for a number, a tag for a boolean, or the items of a list.
        private readonly object tag;
        private readonly double number;

        private Value(object tag, double number)
        {
            this.tag = tag;
            this.number = number;
        }

        public static implicit operator Value(double number) => new Value(null, number);
        public static implicit operator Value(bool value) => new Value(BoolTag, value ? 1 : 0);
        public static implicit operator Value(Value[] items) => new Value(items, 0);

        public bool IsNumber => tag == null;
        public bool IsBool => tag == BoolTag;

        // Only valid after checking the type.
        public double Number => number;
        public bool Bool => number != 0;

        public Value[] List => tag as Value[];

        public string TypeName => IsNumber ? "number" : IsBool ? "boolean" : tag == NothingTag ? "nothing" : "list";

        public bool Is(Value other) => tag == other.tag && number == other.number;
    }

    // Angles are in degrees: 0 points up and they grow clockwise.
    internal static class Angles
    {
        private const double Radians = Math.PI / 180;

        public static double Sin(double degrees) => Math.Sin(degrees * Radians);
        public static double Cos(double degrees) => Math.Cos(degrees * Radians);
        public static double Of(double dx, double dy) => Math.Atan2(dx, -dy) / Radians;
        public static double Mod(double a, double b) => a - b * Math.Floor(a / b);

        // Signed difference between two angles, by the shortest way round.
        public static double ShortestTurn(double from, double to) => Mod(to - from + 180, 360) - 180;
    }
}
