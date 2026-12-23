# Hanabi

A small language for describing bullet hell (danmaku) patterns. *Hanabi* is Japanese for fireworks.

```hanabi
bullet Sleeper(kind) type: kind speed: 3.5 {
  speed = 0 over 45 ease out
  wait 70
  dir = aim
  speed = 4 over 40 ease in
}

pattern main {
  loop as n every 45 {
    fire ring(16 + 6 * difficulty) of Sleeper([5, 9, 8][n]) dir: n * 5
  }
}
```

Every 45 frames, a ring of bullets flies out, brakes, turns towards the player and rushes in. The higher the difficulty, the more bullets in the ring.

## Try it

Open the [playground](https://noxalus.github.io/Hanabi/), or `playground.html` from this repository: it needs no install or server. Edit the code and the pattern restarts as you type.

To write patterns in VS Code, install the [Hanabi extension](vscode/README.md). It colours `.hanabi` files and underlines mistakes as you type.

## The ideas behind it

- **Shapes nest.** `ring(6) of fan(3) of stack(4)` is a ring of fans of stacks. You can write your own shapes, and the built-in ones are written in Hanabi too ([src/prelude.js](src/prelude.js)).
- **Bullets are scripts.** A bullet runs the same kind of code as the boss: it can wait, turn, aim, fire and vanish.
- **Things change over time.** `speed = 0 over 45 ease out` works on any number, including your own variables.
- **Difficulty is a number.** The game passes it in, and the pattern uses it like any variable: `ring(8 + 4 * difficulty)`.
- **The game does the drawing.** A bullet has a `type`, which is only a number. What type 3 looks like is up to the game.
- **It is repeatable.** The same seed, difficulty and player movement always give the same bullets.
- **Mistakes are explained.** Names are checked before anything runs, and a loop that never waits is an error, not a freeze.

The [language reference](docs/reference.md) covers everything.

## Use it from code

```js
import { compile } from './src/index.js';

const program = compile(source); // throws HanabiError, with .loc and .format(source)
const world = program.start({
  difficulty: 2, // any number, 1 if left out
  seed: 42,
  player: { x: 192, y: 380 },
  hitRadius: (type) => [4, 2.5, 13][type - 1], // for hitTest, at size 1. 4 for every type if left out
});

// 60 times per second:
world.player.x = mouseX;
world.step();
for (const b of world.bullets) draw(b.type, b.x, b.y, b.dir, b.size, b.length, b.armed);
if (world.hitTest(world.player.x, world.player.y, 2.5)) loseLife();
```

The language has no dependencies and doesn't draw anything itself, so it runs in browsers and in Node 20 or later.

## Use it from C#

`dotnet/Hanabi` is the same language as a C# library, for Unity and Godot. It knows nothing about either engine, and it needs only .NET Standard 2.1 and C# 9.

```csharp
using Hanabi;

var program = HanabiProgram.Compile(source); // throws HanabiException, with Line, Column and Format(source)
var world = new World(new WorldOptions { Difficulty = 2, Seed = 42, HitRadius = type => type == 3 ? 13 : 4 });
var boss = world.Play(program); // or world.Play(program, "Storm", x, y), for as many enemies as you like

// 60 times per second, whatever the frame rate:
world.PlayerX = playerX;
world.PlayerY = playerY;
world.Step();
foreach (var b in world.Bullets) Draw(b.Type, b.X, b.Y, b.Direction, b.Size, b.Length);
if (world.HitTest(playerX, playerY, 2.5) is Bullet hit) hit.Remove();
```

The rest of what the game controls:

| Member | What it does |
| --- | --- |
| `boss.X`, `boss.Y` | Where the enemy is. The script can move it, and so can the game |
| `boss.Stop()`, `boss.Finished` | End the pattern when the enemy dies, or find out that it ended |
| `world.ClearBullets()` | Remove every bullet, for a bomb or the end of a phase |
| `world.Difficulty` | Can change at any time |
| `bullet.Id` | Tells bullets apart. Bullet objects are reused, so don't keep one after its bullet is gone |

The [Unity package](unity/README.md) and the [Godot addon](godot/README.md) are built on it. Both come with the same small game, a boss fight, to start from. Positions are in pixels with y pointing down, as in Godot. Unity's y points up.

## Command line

```
node bin/hanabi.js check examples/07-fireworks.hanabi
node bin/hanabi.js stats examples/07-fireworks.hanabi --difficulty 3 --frames 1200
node bin/hanabi.js trace examples/07-fireworks.hanabi > bullets.jsonl
```

`trace` writes every bullet of every frame as JSON, for engines that would rather play a recording. A recording can't react to the player.

## Working on it

- `npm test` runs the tests. They also play every example at several difficulties, and every `hanabi` snippet in these docs.
- `dotnet test dotnet/Hanabi.Tests` tests the C# version, with .NET 10. It has to do exactly what the JavaScript version does, error messages included.
- `npm run record` records what the JavaScript version does, for the C# tests. Run it after changing the language, then change `dotnet/Hanabi` until its tests pass. `test/cases.json` holds the small scripts that are compared.
- `npm run build` rebuilds `playground.html` from `src`, `examples` and `playground`, and copies `dotnet/Hanabi`, `examples`, the boss of the example game (`game/boss.hanabi`) and `LICENSE` into `unity` and `godot`. Run it after changing any of those.
- `npm run vsix` builds the VS Code extension from `src` and `vscode`. After adding a keyword or a property, add it to `vscode/grammar.json` too.

## Not supported yet

- Curving lasers. Straight ones work (see `examples/08-laser-web.hanabi`).
- Health, phases that end when the boss is damaged, and sound. The game around the pattern has to handle these.
- Splitting a pattern over several files.

## License

[MIT](LICENSE)
