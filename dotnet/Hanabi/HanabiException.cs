using System;
using System.Collections.Generic;

namespace Hanabi
{
    /// <summary>A mistake in a script, found while compiling it or while it plays.</summary>
    public sealed class HanabiException : Exception
    {
        internal readonly Loc Loc;

        internal HanabiException(string message, Loc loc = default) : base(message)
        {
            Loc = loc;
        }

        /// <summary>Line of the mistake, from 1. 0 when it has no precise place.</summary>
        public int Line => Loc.Line;

        /// <summary>Column of the mistake, from 1. 0 when it has no precise place.</summary>
        public int Column => Loc.Column;

        /// <summary>The script that failed while it played. Null when it didn't even compile.</summary>
        public HanabiProgram Program { get; internal set; }

        /// <summary>"3:7: message", followed by the source line and a caret.</summary>
        public string Format(string source)
        {
            if (Line == 0) return Message;
            var lines = source.Split('\n');
            var text = Line <= lines.Length ? lines[Line - 1].TrimEnd('\r') : "";
            var pad = text.Substring(0, Math.Min(Column - 1, text.Length)).ToCharArray();
            for (var i = 0; i < pad.Length; i++) if (pad[i] != '\t') pad[i] = ' ';
            return $"{Line}:{Column}: {Message}\n  {text}\n  {new string(pad)}^";
        }
    }

    /// <summary>A place in a script, or in the built-in prelude.</summary>
    internal readonly struct Loc
    {
        public readonly int Line;
        public readonly int Column;
        public readonly bool InPrelude;

        public Loc(int line, int column, bool inPrelude)
        {
            Line = line;
            Column = column;
            InPrelude = inPrelude;
        }
    }

    internal static class Spelling
    {
        /// <summary>" Did you mean 'x'?" when a known name is close enough, otherwise "".</summary>
        public static string Suggest(string name, IEnumerable<string> candidates)
        {
            string best = null;
            var bestDistance = Math.Max(1, name.Length / 3) + 1;
            foreach (var c in candidates)
            {
                var d = EditDistance(name.ToLowerInvariant(), c.ToLowerInvariant());
                if (d >= bestDistance) continue;
                best = c;
                bestDistance = d;
            }
            return best == null ? "" : $" Did you mean '{best}'?";
        }

        // Number of typing slips between two words. Swapping two neighbouring letters counts as one.
        private static int EditDistance(string a, string b)
        {
            var d = new int[a.Length + 1, b.Length + 1];
            for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
            for (var j = 1; j <= b.Length; j++) d[0, j] = j;
            for (var i = 1; i <= a.Length; i++)
            {
                for (var j = 1; j <= b.Length; j++)
                {
                    d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                    if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1]) d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
                }
            }
            return d[a.Length, b.Length];
        }
    }
}
