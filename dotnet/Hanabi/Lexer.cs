using System;
using System.Collections.Generic;
using System.Globalization;

namespace Hanabi
{
    internal enum TokenType { Number, Name, Keyword, Operator, End }

    internal readonly struct Token
    {
        public readonly TokenType Type;
        public readonly string Text;
        public readonly string Raw; // as written in the source
        public readonly double Number;
        public readonly Loc Loc;

        public Token(TokenType type, string text, double number, Loc loc, string raw = null)
        {
            Type = type;
            Text = text;
            Raw = raw ?? text;
            Number = number;
            Loc = loc;
        }

        public override string ToString() => Type == TokenType.End ? "the end of the file" : $"'{Text}'";
    }

    internal static class Lexer
    {
        // Frames per second. "1.5s" in source is this many frames times 1.5.
        private const int FramesPerSecond = 60;

        private static readonly HashSet<string> Keywords = new HashSet<string>
        {
            "pattern", "bullet", "shape", "def", "let",
            "fire", "of", "as", "place", "wait", "until", "repeat", "loop", "every", "while", "for", "in",
            "if", "else", "run", "start", "together", "vanish", "break", "over", "ease",
            "and", "or", "not", "true", "false",
        };

        private static readonly string[] Operators =
        {
            "..", "==", "!=", "<=", ">=", "+=", "-=", "*=", "/=",
            "+", "-", "*", "/", "%", "~", "<", ">", "=", "?", ":", ",", ";", ".", "(", ")", "[", "]", "{", "}",
        };

        public static List<Token> Tokenize(string source, bool isPrelude)
        {
            var tokens = new List<Token>();
            var i = 0;
            var line = 1;
            var lineStart = 0;
            while (i < source.Length)
            {
                var ch = source[i];
                if (ch == '\n')
                {
                    i++;
                    line++;
                    lineStart = i;
                    continue;
                }
                if (char.IsWhiteSpace(ch) || ch == '\uFEFF')
                {
                    i++;
                    continue;
                }
                if (ch == '/' && At(source, i + 1) == '/')
                {
                    while (i < source.Length && source[i] != '\n') i++;
                    continue;
                }
                var loc = new Loc(line, i - lineStart + 1, isPrelude);
                var start = i;
                if (IsDigit(ch) || (ch == '.' && IsDigit(At(source, i + 1))))
                {
                    while (IsDigit(At(source, i))) i++;
                    if (At(source, i) == '.' && IsDigit(At(source, i + 1)))
                    {
                        i++;
                        while (IsDigit(At(source, i))) i++;
                    }
                    var number = double.Parse(source.Substring(start, i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
                    if (At(source, i) == 's' && !IsWordPart(At(source, i + 1)))
                    {
                        number *= FramesPerSecond;
                        i++;
                    }
                    else if (IsWordPart(At(source, i)))
                    {
                        while (IsWordPart(At(source, i))) i++;
                        throw new HanabiException($"'{source.Substring(start, i - start)}' is not a number. The only unit is 's' for seconds, as in 1.5s.", loc);
                    }
                    tokens.Add(new Token(TokenType.Number, number.ToString("R", CultureInfo.InvariantCulture), number, loc, source.Substring(start, i - start)));
                }
                else if (IsWordPart(ch))
                {
                    while (IsWordPart(At(source, i))) i++;
                    var text = source.Substring(start, i - start);
                    tokens.Add(new Token(Keywords.Contains(text) ? TokenType.Keyword : TokenType.Name, text, 0, loc));
                }
                else
                {
                    var op = Array.Find(Operators, o => string.CompareOrdinal(source, start, o, 0, o.Length) == 0);
                    if (op == null) throw new HanabiException($"Unexpected character '{ch}'.", loc);
                    i += op.Length;
                    tokens.Add(new Token(TokenType.Operator, op, 0, loc));
                }
            }
            tokens.Add(new Token(TokenType.End, "", 0, new Loc(line, i - lineStart + 1, isPrelude)));
            return tokens;
        }

        private static char At(string source, int i) => i < source.Length ? source[i] : '\0';
        private static bool IsDigit(char c) => c >= '0' && c <= '9';
        private static bool IsWordPart(char c) => IsDigit(c) || (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || c == '_';
    }
}
