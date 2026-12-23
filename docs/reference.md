# Hanabi reference

## Basics

- **Time** is in frames, 60 per second. `1.5s` means 1.5 seconds, which is 90 frames.
- **Angles** are in degrees. 0 is up and they grow clockwise. `up`, `right`, `down` and `left` are 0, 90, 180 and 270.
- **Positions** are in pixels, with 0, 0 at the top left. The field is 384 by 448 unless the game says otherwise; use `width` and `height`.
- **Speed** is in pixels per frame.
- **Comments** start with `//`.
- Line breaks and indentation mean nothing. Commas between settings are optional.

## Files

A file is a list of declarations, in any order.

| Declaration | What it is |
| --- | --- |
| `pattern name(params) { }` | Something the boss, or a bullet, performs |
| `bullet name(params) settings { }` | A kind of bullet. The settings and the block are optional |
| `shape name(params) { }` | A way to arrange bullets |
| `def name(params) = value` | A function that returns a value |
| `let name = value` | A constant. It can only use constants declared above it |

Playing starts with the pattern called `main`, or with the last pattern if there is no `main`.

Parameters can have default values. Arguments can be given by position or by name, with positions first: `fan(5, across: 90)`.

## Firing

```hanabi
fire ring(12) of stack(3) dir: 180 speed: 2 type: 3 {
  wait 30
  speed = 5
}
```

`fire`, then a chain of shapes, then settings, then a block. Every part is optional: `fire` alone makes one bullet. A named bullet goes at the end of the chain, in place of the block:

```hanabi
bullet Seeker(delay) type: 2 speed: 1 {
  wait delay
  dir = aim over 20
  speed = 4
}

pattern main {
  fire ring(8) as i of Seeker(delay: 20 + i * 10)
}
```

What you don't set comes from the shooter (`x`, `y` and `dir`) or from the defaults in the property table. The boss's own `dir` starts as `down`.

### Once per volley, or once per bullet

This is the one rule to remember.

- **Settings** (`dir: rand(360)`) are worked out **once per volley**, by the shooter. All bullets share the result, so a randomly turned ring is still a ring.
- **The block and the arguments of a named bullet** are worked out **once per bullet**. There, `index` is the bullet's number from 0, and `count` is how many were fired.

```hanabi
fire ring(24) dir: rand(360) {
  speed = 2 + rand(1)
  type = [1, 2][index]
}
```

A bullet's settings override the ones in its `bullet` declaration. What its block does overrides both.

A bullet keeps the values that the surrounding variables had when it was fired. If either side changes them afterwards, the other doesn't notice.

## Shapes

| Shape | Result |
| --- | --- |
| `ring(n, out = 0)` | A full circle |
| `fan(n, across = 60, out = 0)` | An arc, centred on `dir` |
| `stack(n, step = 0.4)` | Same path, each bullet faster than the last by `step` |
| `line(n, gap = 16)` | Side by side, flying in parallel |
| `polygon(sides, per = 8, out = 0)` | A polygon with `per` bullets on each side, which keeps its form as it grows |
| `spray(n, across = 360, vary = 0)` | Random directions, and speeds that differ by up to `vary` |

`out` moves the starting points away from the shooter.

With `of`, each shape is repeated at every bullet of the shape before it. `as` names a shape's counter. Shapes further along the chain, bullet arguments and the block can read it:

```hanabi
fire ring(6) as arm of stack(4) as layer {
  type = layer + 1
  turn = [0.3, -0.3][arm]
}
```

### Your own shapes

A shape is a block that calls `place` once for each bullet. It can use variables, loops and `if`, but it can't wait or fire.

```hanabi
shape wave_ring(n, bumps) {
  repeat n as i {
    let a = i * 360 / n
    place turn: a, scale: 1 + 0.3 * sin(a * bumps)
  }
}

pattern main {
  fire wave_ring(60, bumps: 5) speed: 2
}
```

| `place` setting | Effect |
| --- | --- |
| `turn` | Added to the direction |
| `out` | Moves the start forward, along the new direction |
| `side` | Moves the start to the right of the new direction |
| `scale` | Multiplies the speed |
| `boost` | Is added to the speed, after `scale` |

A shape with the same name as a built-in one replaces it.

## Properties

These belong to whoever runs the code: the boss in a pattern, the bullet in a bullet's block. All of them can be read, assigned and used as settings of `fire`.

| Property | Default | Meaning |
| --- | --- | --- |
| `x`, `y` | the shooter's | Position |
| `dir` | the shooter's | Direction |
| `speed` | 2 (boss: 0) | A negative speed goes backwards |
| `vx`, `vy` | | The same movement, as horizontal and vertical speed |
| `turn` | 0 | Added to `dir` every frame |
| `accel` | 0 | Added to `speed` every frame |
| `type` | 1 | The kind of bullet, a whole number. See [Bullet types](#bullet-types) |
| `size` | 1 | Scales the bullet and its hitbox |
| `length` | 0 | Above 0, the bullet is a laser this long, starting at its position |
| `armed` | `true` | Whether it can hit the player |
| `bounce` | 0 | How many more times it bounces off the left, right and top edges |

A bullet disappears when it is more than 64 pixels outside the field.

These can only be read:

| Name | Meaning |
| --- | --- |
| `aim` | Direction to the player |
| `age` | Frames since it was fired |
| `player.x`, `player.y` | The player's position |
| `parent.x`, `parent.dir`, … | Any property of the shooter. If the shooter is gone, its last values |
| `difficulty` | A number from the game. See [Difficulty](#difficulty) |
| `width`, `height` | Size of the field |

### Bullet types

The language says what bullets do, never what they look like. `type` is only a number: the game decides which picture, colour, sound and hitbox belong to it. Names make the numbers easier to read:

```hanabi
let needle = 1
let bubble = 2

pattern main {
  fire ring(12) type: needle
  fire ring(6) type: bubble speed: 1 {
    wait 60
    type = needle
  }
}
```

### Difficulty

`difficulty` is a number that the game passes in, 1 if it doesn't. The game picks the scale, and it doesn't have to be a whole number. Use it like any other value:

```hanabi
loop every max(2, 14 - 3 * difficulty) {
  fire ring(8 + 4 * difficulty) speed: 2 + 0.3 * difficulty
  if difficulty >= 2 { fire fan(3) dir: aim }
}
```

Built-in shapes round their counts down, so `ring(8.5)` has 8 bullets. When a time shrinks with the difficulty, `max` keeps it from reaching 0.

## Statements

### Variables

`let n = 5` creates a variable, which lasts until the end of its block. `n = 6`, `n += 1`, `-=`, `*=` and `/=` change it.

### Change over time

```hanabi
x = 300 over 1s ease inout
dir += 360 over 60
```

This works on every property that is a number, except `type`, and on your own number variables. The easings are `linear` (the default), `in`, `out` and `inout`.

- The code doesn't stop: add a `wait` if the next line should come after the change.
- A new assignment to the same name cancels a change that is still going.
- `dir = angle over 30` turns the short way round. `dir += angle over 30` turns by exactly that much, even several times round.
- The target is worked out once, at the start. `dir = aim over 60` doesn't follow the player.

### Waiting and looping

| Statement | Meaning |
| --- | --- |
| `wait 30` | Pause. Fractions add up, so `every 2.5` alternates between 2 and 3 frames |
| `wait until y > 200` | Pause until this is true, checked every frame |
| `repeat 10 { }` | A number of times |
| `loop { }` | Forever |
| `while a < 5 { }` | As long as this is true |
| `for i in 0..10 { }` | 0 to 9: the end is left out. `10..0` counts down to 1. `0..1 step 0.25` sets the step |
| `for side in [-1, 1] { }` | Each item of a list |
| `break` | Leave the innermost loop |

Any loop can take `every` with a time, which waits after each round. `repeat` and `loop` can take `as` with a name that counts from 0:

```hanabi
repeat 5 as i every 10 {
  fire fan(3 + i) dir: aim
}
```

### Running patterns

| Statement | Meaning |
| --- | --- |
| `run Name(args)` | Perform a pattern, and carry on when it is done |
| `start Name(args)`, `start { }` or `start` and a loop | Begin it, and carry on immediately |
| `together { }` | Begin every statement inside at once, and carry on when all are done |

They run on the same boss or bullet, and stop when it is gone. For example, a boss that moves while it fires:

```hanabi
start loop every 100 {
  x = width / 2 ~ 120 over 90 ease inout
}
loop every 20 {
  fire ring(12)
}
```

### The rest

- `if a { } else if b { } else { }`
- `vanish` removes the bullet that runs it. In a pattern on the boss, it ends the boss's script.

## Values

| Kind | Examples |
| --- | --- |
| Number | `5`, `0.25`, `2s` |
| Yes or no | `true`, `false` |
| List | `[5, 8]`. Indexing wraps around: `[5, 8][3]` is `8` |

Operators, from loosest to tightest:

| Operator | Meaning |
| --- | --- |
| `a ? b : c` | `b` if `a` is true, otherwise `c` |
| `or`, `and`, `not` | |
| `== != < > <= >=` | |
| `+`, `-`, `~` | `a ~ b` is a random number from `a - b` to `a + b` |
| `*`, `/`, `%` | `%` is never negative for a positive divisor, so it is safe for angles |

### Functions

| Function | Result |
| --- | --- |
| `sin(a)`, `cos(a)` | In degrees |
| `angle(dx, dy)` | Direction of a movement, with `dy` pointing down |
| `toward(x, y)`, `distance(x, y)` | From here to a point |
| `rand()`, `rand(a)`, `rand(a, b)` | A random number from 0 to 1, from 0 to `a`, or from `a` to `b` |
| `randint(a, b)` | A random whole number. Both ends are possible |
| `chance(p)` | True with probability `p`, from 0 to 1 |
| `pick(list)`, `len(list)` | A random item, or the number of items |
| `lerp(a, b, t)`, `clamp(v, low, high)` | |
| `min`, `max`, `abs`, `sign`, `floor`, `ceil`, `round`, `sqrt`, `pow(a, b)` | |

## What happens in a frame

1. The boss goes first, then each bullet in the order they were fired. A bullet fired in this frame also gets its turn in this frame.
2. For each: its script runs until it waits, changes with `over` advance, `accel` and `turn` are added, and it moves.
3. Bullets that vanished or left the field are removed.

## Limits

- At most 10,000 bullets at once. More are refused, and `world.dropped` counts them. The game can change this with `maxBullets`.
- A script that does too much work in one frame stops with an error that points at the line, usually because a loop has no `wait`.
