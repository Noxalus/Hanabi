using System;
using System.Linq;
using System.Text;
using System.Threading;
using Xunit;

namespace Hanabi.Tests
{
    // What a game can do with a world, beyond what the JavaScript version offers.
    public class WorldTests
    {
        private static HanabiProgram Main(string body) => HanabiProgram.Compile($"pattern main {{ {body} }}");

        private static void Step(World world, int frames)
        {
            for (var i = 0; i < frames; i++) world.Step();
        }

        [Fact]
        public void SeveralPatternsPlayInOneWorld()
        {
            var world = new World();
            var program = HanabiProgram.Compile("let n = 2 pattern a { fire ring(n) speed: 0 } pattern b { wait 3 fire type: n speed: 0 }");
            world.Play(program, "a", 10, 20);
            world.Play(program, "b", 30, 40);
            world.Play(Main("fire type: 9 speed: 0"), x: 50, y: 60);
            Step(world, 4);
            Assert.Equal(new[] { (1, 10.0, 20.0), (1, 10.0, 20.0), (9, 50.0, 60.0), (2, 30.0, 40.0) }, world.Bullets.Select(b => (b.Type, b.X, b.Y)));
            Assert.Equal(new long[] { 1, 2, 3, 4 }, world.Bullets.Select(b => b.Id));
        }

        [Fact]
        public void TheGameCanMoveAndStopAnEmitter()
        {
            var world = new World();
            var enemy = world.Play(Main("loop every 1 { fire speed: 0 }"));
            enemy.X = 5;
            world.Step();
            enemy.X = 7;
            world.Step();
            Assert.False(enemy.Finished);
            enemy.Stop();
            Step(world, 3);
            Assert.True(enemy.Finished);
            Assert.Equal(new[] { 5.0, 7.0 }, world.Bullets.Select(b => b.X));
        }

        [Fact]
        public void AnEmitterFinishesWithItsPattern()
        {
            var world = new World();
            var boss = world.Play(Main("wait 2"));
            Assert.False(boss.Finished);
            Step(world, 2);
            Assert.False(boss.Finished);
            world.Step();
            Assert.True(boss.Finished);
        }

        [Fact]
        public void BulletsCanBeRemovedAndCleared()
        {
            var world = new World(new WorldOptions { HitRadius = type => type == 2 ? 20 : 1 });
            var boss = world.Play(Main("fire speed: 0 type: 2 fire speed: 0 type: 1 wait 5 fire speed: 0"), x: 100, y: 100);
            world.Step();
            var hit = world.HitTest(110, 100);
            Assert.Equal(2, hit.Type);
            hit.Remove();
            Assert.Null(world.HitTest(110, 100));
            world.Step();
            Assert.Equal(1, Assert.Single(world.Bullets).Type);
            world.ClearBullets();
            Assert.Empty(world.Bullets);
            Step(world, 4);
            Assert.Single(world.Bullets);
            Assert.True(boss.Finished);
        }

        [Fact]
        public void DifficultyCanChangeWhilePlaying()
        {
            var world = new World(new WorldOptions { Difficulty = 2 });
            var boss = world.Play(Main("loop every 1 { x = difficulty }"));
            world.Step();
            world.Difficulty = 5;
            world.Step();
            Assert.Equal(5, boss.X);
            Assert.Throws<ArgumentException>(() => world.Difficulty = double.NaN);
        }

        [Fact]
        public void BulletsRememberAShooterThatIsGone()
        {
            var world = new World();
            // The first bullet leaves a child behind. The bullets fired later must not take its place in memory.
            world.Play(Main("fire speed: 0 { x = 33 fire speed: 0 { loop every 1 { size = parent.x } } vanish } wait 3 loop every 1 { fire speed: 0 x: 99 { wait 2 vanish } }"));
            Step(world, 30);
            Assert.Equal(33, world.Bullets[0].Size);
        }

        [Fact]
        public void TooManyBulletsAreRefusedAndCounted()
        {
            var world = new World(new WorldOptions { MaxBullets = 10 });
            world.Play(Main("fire ring(30)"));
            world.Step();
            Assert.Equal((10, 20), (world.Bullets.Count, world.Dropped));
        }

        [Fact]
        public void MistakesShowTheSourceLine()
        {
            const string source = "pattern main {\r\n\tfire rong(5)\r\n}";
            var e = Assert.Throws<HanabiException>(() => HanabiProgram.Compile(source));
            Assert.Equal($"2:7: {e.Message}\n  \tfire rong(5)\n  \t     ^", e.Format(source));
            Assert.Throws<HanabiException>(() => new World().Play(Main(""), "other"));
        }

        [Fact]
        public void AFailureTellsWhichScriptItWas()
        {
            var world = new World();
            var bad = Main("wait 1 fire { x = 1 / 0 }");
            world.Play(Main("loop every 1 { fire }"));
            world.Play(bad);
            var e = Assert.Throws<HanabiException>(() => Step(world, 5));
            Assert.Same(bad, e.Program);
        }

        // A stack overflow can't be caught: it would close the game, or the editor.
        [Fact]
        public void DeepScriptsNeverOverflowTheStack()
        {
            string Repeat(string s, int n) => new StringBuilder().Insert(0, s, n).ToString();
            var scripts = new[]
            {
                "def f(a) = 1 + (a > 0 ? max(1, f(a + 1)) : 0) pattern main { x = f(1) }",
                "pattern main { run main() }",
                "pattern main { together { run main() } }",
                "pattern p(n) { if n > 0 { together { run p(n - 1) } } } pattern main { run p(50000) x = 1 / 0 }",
                $"pattern main {{ x = {Repeat("(", 100000)}",
                $"pattern main {{ x = {Repeat("-", 100000)}1 }}",
                $"pattern main {{ x = 1{Repeat(" + 1", 100000)} }}",
                $"pattern main {{ {Repeat("if true { ", 100000)}",
            };
            foreach (var script in scripts)
            {
                Exception caught = null;
                var thread = new Thread(() =>
                {
                    try
                    {
                        var world = new World();
                        world.Play(HanabiProgram.Compile(script));
                        Step(world, 5);
                    }
                    catch (Exception e) { caught = e; }
                }, 512 * 1024);
                thread.Start();
                thread.Join();
                Assert.IsType<HanabiException>(caught);
            }
        }

        [Fact]
        public void PlainBulletsMakeLittleGarbage()
        {
            var world = new World();
            world.Play(Main("loop every 1 { fire ring(8) speed: 6 }"));
            Step(world, 300); // enough to fill the pools
            var before = GC.GetAllocatedBytesForCurrentThread();
            Step(world, 300);
            var perBullet = (GC.GetAllocatedBytesForCurrentThread() - before) / (300.0 * 8);
            Assert.True(perBullet < 150, $"{perBullet} bytes per bullet");
        }
    }
}
