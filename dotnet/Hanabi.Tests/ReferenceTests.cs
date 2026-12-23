using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

namespace Hanabi.Tests
{
    // Compares with what the JavaScript version did, as recorded by tools/record.js.
    public class ReferenceTests
    {
        private static readonly JsonElement Reference = JsonDocument.Parse(File.ReadAllText("reference.json")).RootElement;

        public static IEnumerable<object[]> Plays() => Reference.GetProperty("plays").EnumerateArray().Select(p => new object[] { p.GetProperty("name").GetString() });
        public static IEnumerable<object[]> Errors() => Reference.GetProperty("errors").EnumerateArray().Select(p => new object[] { p.GetProperty("source").GetString() });

        [Theory]
        [MemberData(nameof(Plays))]
        public void PlaysLikeTheJavaScriptVersion(string name)
        {
            var play = Reference.GetProperty("plays").EnumerateArray().First(p => p.GetProperty("name").GetString() == name);
            var world = new World(new WorldOptions { Difficulty = play.GetProperty("difficulty").GetDouble(), Seed = play.GetProperty("seed").GetUInt32() });
            var boss = world.Play(HanabiProgram.Compile(play.GetProperty("source").GetString()));
            foreach (var sample in play.GetProperty("samples").EnumerateArray())
            {
                var frame = sample.GetProperty("frame").GetInt32();
                while (world.Frame < frame)
                {
                    world.PlayerX = 92 + world.Frame * 3 % 200;
                    world.PlayerY = 380 - world.Frame % 50;
                    world.Step();
                }
                var count = sample.GetProperty("count").GetInt32();
                Assert.True(count == world.Bullets.Count, $"frame {frame}: expected {count} bullets, got {world.Bullets.Count}");
                AssertSame(sample.GetProperty("boss"), boss, $"frame {frame}, boss");
                var expected = sample.GetProperty("bullets").EnumerateArray().ToArray();
                for (var i = 0; i < expected.Length; i++)
                {
                    var n = (int)((long)i * count / expected.Length);
                    AssertSame(expected[i], world.Bullets[n], $"frame {frame}, bullet {n}");
                }
            }
        }

        private static void AssertSame(JsonElement expected, Actor actual, string what)
        {
            var names = new[] { "x", "y", "dir", "speed", "type", "size", "length", "armed" };
            var values = new[] { actual.X, actual.Y, actual.Direction, actual.Speed, actual.Type, actual.Size, actual.Length, actual.Armed ? 1 : 0 };
            for (var i = 0; i < names.Length; i++)
            {
                var e = expected[i].GetDouble();
                Assert.True(Math.Abs(e - values[i]) < 1e-5, $"{what}: expected {names[i]} {e}, got {values[i]}");
            }
        }

        [Theory]
        [MemberData(nameof(Errors))]
        public void ExplainsMistakesLikeTheJavaScriptVersion(string source)
        {
            var expected = Reference.GetProperty("errors").EnumerateArray().First(p => p.GetProperty("source").GetString() == source);
            var e = Assert.Throws<HanabiException>(() =>
            {
                var world = new World();
                world.Play(HanabiProgram.Compile(source));
                for (var i = 0; i < 5; i++) world.Step();
            });
            Assert.Equal(expected.GetProperty("message").GetString(), e.Message);
            Assert.Equal((expected.GetProperty("line").GetInt32(), expected.GetProperty("column").GetInt32()), (e.Line, e.Column));
        }
    }
}
