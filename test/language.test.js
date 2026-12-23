import assert from 'node:assert/strict';
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { test } from 'node:test';
import { HanabiError, compile } from '../src/index.js';
import { REFERENCE, recordAll } from '../tools/record.js';
import { outdated } from '../tools/engines.js';

const play = (source, frames = 1, options = {}) => {
  const world = compile(source).start(options);
  for (let i = 0; i < frames; i++) world.step();
  return world;
};
const main = (body, frames, options) => play(`pattern main { ${body} }`, frames, options);
const near = (actual, expected, message) => assert.ok(Math.abs(actual - expected) < 1e-6, `${message ?? ''} expected ${expected}, got ${actual}`);
const dirs = (world) => world.bullets.map((b) => Math.round(((b.dir % 360) + 360) % 360));
const failsWith = (source, pattern, line) => assert.throws(() => play(source, 5), (e) => {
  assert.ok(e instanceof HanabiError, `got ${e.stack}`);
  assert.match(e.message, pattern);
  if (line) assert.equal(e.loc.line, line);
  return true;
});

test('a plain fire makes one bullet that moves along its direction', () => {
  const [b] = main('fire dir: right speed: 3', 10).bullets;
  near(b.x, 192 + 30);
  near(b.y, 448 * 0.22);
});

test('angles start at up and grow clockwise', () => {
  const at = (dir) => {
    const [b] = main(`x = 100 y = 100 fire dir: ${dir} speed: 10`).bullets;
    return [Math.round(b.x), Math.round(b.y)];
  };
  assert.deepEqual([at('up'), at('right'), at('down'), at('left')], [[100, 90], [110, 100], [100, 110], [90, 100]]);
});

test('aim points at the player', () => {
  assert.deepEqual(dirs(main('x = 0 y = 0 fire dir: aim', 1, { player: { x: 100, y: 0 } })), [90]);
});

test('built-in shapes', () => {
  assert.deepEqual(dirs(main('fire ring(4) dir: 10')), [10, 100, 190, 280]);
  assert.deepEqual(dirs(main('fire fan(3, across: 40) dir: 90')), [70, 90, 110]);
  assert.deepEqual(dirs(main('fire fan(1) dir: 90')), [90]);
  assert.deepEqual(main('fire stack(3, step: 0.5) speed: 2').bullets.map((b) => b.speed), [2, 2.5, 3]);
  assert.deepEqual(main('x = 100 fire line(3, gap: 10) dir: up speed: 0').bullets.map((b) => Math.round(b.x)), [90, 100, 110]);
});

test('a polygon keeps straight sides as it grows', () => {
  const { bullets } = main('x = 0 y = 0 fire polygon(4, per: 4) dir: up speed: 1', 50);
  assert.equal(bullets.length, 16);
  for (const side of bullets.slice(0, 4)) near(side.y, bullets[0].y);
});

test("shapes nest with 'of', and labels reach inner shapes, bullets and blocks", () => {
  assert.deepEqual(dirs(main('fire ring(2) of fan(2, across: 20) dir: 90')), [80, 100, 260, 280]);
  assert.equal(main('fire ring(3) as i of stack(i + 1)').bullets.length, 6);
  const named = play('bullet B(v) { size = v + 1 } pattern main { fire ring(3) as i of B(i * 10 + index) }');
  assert.deepEqual(named.bullets.map((b) => b.size), [1, 12, 23]);
  const inline = main('fire ring(2) as i of stack(2) as j { size = 1 + i * 10 + j }');
  assert.deepEqual(inline.bullets.map((b) => b.size), [1, 2, 11, 12]);
});

test('place offsets follow the direction of the volley', () => {
  const { bullets: [b] } = play('shape s { place out: 10, side: 5 } pattern main { x = 100 y = 100 fire s() dir: right speed: 0 }');
  near(b.x, 110);
  near(b.y, 105);
});

test('fire settings override bullet defaults', () => {
  const { bullets } = play('bullet B speed: 5 type: 2 pattern main { fire B() fire B() speed: 1 }');
  assert.deepEqual(bullets.map((b) => b.speed), [5, 1]);
});

test('random fire settings are shared by the volley', () => {
  const [a, b] = main('fire ring(2) dir: rand(360)').bullets;
  near(b.dir - a.dir, 180);
});

test('wait and every count frames, and keep fractions', () => {
  const count = (body, frames) => main(body, frames).bullets.length;
  assert.equal(count('wait 5 fire speed: 0', 5), 0);
  assert.equal(count('wait 5 fire speed: 0', 6), 1);
  assert.equal(count('loop every 2.5 { fire speed: 0 }', 25), 10);
  assert.equal(count('loop every 0.5 { fire speed: 0 }', 10), 19); // at 0, 0.5, 1 ... 9
  assert.equal(count('wait 0.5s fire speed: 0', 31), 1);
});

test("'over' changes a value gradually and ends exactly on target", () => {
  near(main('x = 0 x = 100 over 10', 5).boss.x, 50);
  assert.equal(main('x = 0 x = 100 over 10', 10).boss.x, 100);
  assert.equal(main('x = 0 x = 100 over 10 wait 10 if x == 100 { y = 7 }', 11).boss.y, 7);
  assert.equal(main('x = 0 x = 100 over 10 wait 5 x = 3', 20).boss.x, 3);
  assert.equal(main('let r = 0 r = 100 over 10 wait 10 x = r', 11).boss.x, 100);
});

test("'dir =' takes the short way round, 'dir +=' turns by the full amount", () => {
  near(main('dir = 350 dir = 10 over 10', 5).boss.dir, 360);
  near(main('dir = 0 dir += 720 over 10', 5).boss.dir, 360);
});

test('turn, accel, vx and vy', () => {
  near(main('fire dir: 0 turn: 3', 10).bullets[0].dir, 30);
  near(main('fire speed: 1 accel: 0.1', 10).bullets[0].speed, 2);
  const [b] = main('fire dir: up speed: 1 { vx = 1 }').bullets;
  near(b.dir, 45);
  near(b.speed, Math.SQRT2);
});

test('bullets keep the variables they were fired with', () => {
  const { bullets } = main('let n = 1 fire speed: 0 { wait 3 size = n } n = 9', 5);
  assert.equal(bullets[0].size, 1);
  const copies = main('let n = 1 fire ring(3) { n += index size = n } wait 1 x = n', 3);
  assert.deepEqual(copies.bullets.map((b) => b.size), [1, 2, 3]);
  assert.equal(copies.boss.x, 1);
});

test("'start' runs next to the rest, 'together' waits for all its parts", () => {
  assert.equal(main('start { wait 5 y = 1 } x = 2', 1).boss.x, 2);
  const world = main('x = 0 together { wait 5 wait 10 run P() } x = 1 } pattern P { wait 3', 10);
  assert.equal(world.boss.x, 0);
  world.step();
  assert.equal(world.boss.x, 1);
  assert.equal(main('together { x = 5 y = 6 } size = 2', 1).boss.size, 2);
  assert.equal(main('together { together { wait 2 wait 4 } wait 1 } x = 9', 5).boss.x, 9);
});

test("'start' can be followed by a loop", () => {
  const world = main('start loop every 10 { fire speed: 0 } start repeat 2 as i every 5 { y = i } x = 3', 25);
  assert.equal(world.bullets.length, 3);
  assert.deepEqual([world.boss.x, world.boss.y], [3, 1]);
  assert.equal(main('start for i in [4, 7] every 3 { x = i } wait 1 y = 2', 4).boss.x, 7);
  assert.equal(main('loop every 100 { start loop every 2 { x += 1 break } x = 0 }', 9).boss.x, 1);
});

test('a fire in the wrong order shows the right one', () => {
  failsWith('bullet Shell { } pattern main { fire dir: up of Shell() }', /: fire Shell\(\) dir: up$/);
  failsWith('pattern main { fire ring(3) as i dir: up ~ 14, of stack(i) }', /: fire ring\(3\) as i of stack\(i\) dir: up ~ 14$/);
  failsWith('pattern main { fire speed: 2 ring(5) }', /: fire ring\(5\) speed: 2$/);
  failsWith('pattern main { fire ring(3) dir: up { x = 1 } speed: 2 }', /: fire ring\(3\) dir: up speed: 2 \{ \.\.\. \}$/);
  failsWith('pattern main { fire dir: up\n Other() } pattern Other { }', /put 'run'/, 2); // not part of the fire
});

test("each round of a loop has its own label, even inside 'start'", () => {
  const { bullets } = main('repeat 3 as i { start { wait 2 fire speed: i } }', 3);
  assert.deepEqual(bullets.map((b) => b.speed), [0, 1, 2]);
});

test('loops', () => {
  const sizes = (loop) => main(loop).bullets.map((b) => b.size);
  assert.deepEqual(sizes('for i in 1..4 { fire size: i }'), [1, 2, 3]);
  assert.deepEqual(sizes('for i in 3..0 { fire size: i }'), [3, 2, 1]);
  assert.deepEqual(sizes('for i in 0..1 step 0.25 { fire size: i }'), [0, 0.25, 0.5, 0.75]);
  assert.deepEqual(sizes('for i in [5, 7] { fire size: i }'), [5, 7]);
  assert.deepEqual(sizes('let n = 0 while n < 2 { fire size: n n += 1 }'), [0, 1]);
  assert.deepEqual(sizes('loop as i { if i == 2 { break } fire size: i }'), [0, 1]);
});

test("'difficulty' is a number that comes from the game", () => {
  const at = (difficulty) => main('fire ring(4 + 2 * difficulty)', 1, { difficulty }).bullets.length;
  assert.deepEqual([0, 1, 1.5, 3].map(at), [4, 6, 7, 10]);
  assert.equal(main('x = difficulty').boss.x, 1);
  const world = compile('pattern main { loop every 1 { x = difficulty } }').start({ difficulty: 2 });
  world.step();
  world.difficulty = 5; // the game can change it while the pattern plays
  world.step();
  assert.equal(world.boss.x, 5);
  assert.throws(() => main('', 1, { difficulty: 'hard' }), HanabiError);
});

test('a bullet type is a whole number that a bullet can change', () => {
  assert.deepEqual(main('fire fire type: 3 fire type: 3 { type = 4 + index }').bullets.map((b) => b.type), [1, 3, 4]);
  assert.equal(play('let kunai = 7 pattern main { fire type: kunai }').bullets[0].type, 7);
});

test('a polygon is closed even when its size is not a whole number', () => {
  const whole = main('fire polygon(4, per: 3)').bullets.map((b) => [b.x, b.y]);
  assert.deepEqual(main('fire polygon(4, per: 3.5)').bullets.map((b) => [b.x, b.y]), whole);
});

test('expressions', () => {
  const value = (e) => main(`x = ${e}`).boss.x;
  assert.equal(value('2 + 3 * 4 - 1'), 13);
  assert.equal(value('-7 % 5'), 3);
  assert.equal(value('[1, 2, 3][4]'), 2);
  assert.equal(value('[1, 2, 3][-1]'), 3);
  assert.equal(value('not (1 > 2) and true ? 5 : 6'), 5);
  near(value('sin(90)'), 1);
  assert.equal(play('def twice(v) = v * 2 let k = twice(4) pattern main { x = twice(k) + twice(v: 1) }').boss.x, 18);
});

test('vanish, and code that runs on bullets', () => {
  assert.equal(main('fire speed: 0 { wait 3 fire ring(5) vanish }', 3).bullets.length, 1);
  assert.equal(main('fire speed: 0 { wait 3 fire ring(5) vanish }', 4).bullets.length, 5);
  assert.equal(play('pattern P { fire ring(2) } pattern main { fire speed: 0 { run P() } }').bullets.length, 3);
  assert.equal(main('fire speed: 0 { x = 7 fire { x = parent.x + 1 } }').bullets[1].x > 7, true);
});

test('bullets leave the field and bounces keep them inside', () => {
  assert.equal(main('fire dir: left speed: 10', 40).bullets.length, 0);
  assert.equal(main('fire dir: left speed: 10', 40).finished, true);
  assert.equal(main('start loop every 5 { x += 1 } wait 10 vanish', 20).finished, true);
  const [b] = main('x = 10 fire dir: left speed: 4 bounce: 1', 10).bullets;
  near(b.x, 30);
  assert.equal(b.bounce, 0);
});

test('collisions: circles, lasers and unarmed bullets', () => {
  const hit = (body, x, y) => Boolean(main(`x = 100 y = 100 ${body}`).hitTest(x, y));
  assert.ok(hit('fire speed: 0', 102, 100));
  assert.ok(!hit('fire speed: 0', 110, 100));
  assert.ok(hit('fire speed: 0 dir: right length: 200', 280, 101));
  assert.ok(!hit('fire speed: 0 dir: right length: 200', 90, 100));
  assert.ok(!hit('fire speed: 0 armed: false', 100, 100));
  const hitRadius = (type) => (type === 2 ? 20 : 1);
  const sized = (type) => Boolean(main(`x = 100 y = 100 fire speed: 0 type: ${type}`, 1, { hitRadius }).hitTest(110, 100));
  assert.deepEqual([sized(1), sized(2)], [false, true]);
});

test('the same seed gives the same result, another seed does not', () => {
  const source = readFileSync('examples/07-fireworks.hanabi', 'utf8');
  const digest = (seed) => JSON.stringify(play(source, 400, { seed }).bullets.map((b) => [b.x, b.y, b.type]));
  assert.equal(digest(5), digest(5));
  assert.notEqual(digest(5), digest(6));
});

test('too many bullets are refused and counted', () => {
  const world = main('fire ring(30)', 1, { maxBullets: 10 });
  assert.equal(world.bullets.length, 10);
  assert.equal(world.dropped, 20);
});

test('mistakes are explained, at the right line', () => {
  failsWith('pattern main {\n  fire rong(5)\n}', /no shape or bullet called 'rong'.*'ring'/, 2);
  failsWith('pattern main {\n  fire ring(5) sped: 3\n}', /'sped'.*'speed'/, 2);
  failsWith('pattern main { let spin = 0 spni += 1 }', /'spni'.*'spin'/);
  failsWith('pattern main { foo = 1 }', /let foo/);
  failsWith('pattern main { let x = 1 }', /built in/);
  failsWith('let k = 1 pattern main { k = 2 }', /constant/);
  failsWith('pattern main { loop { fire ring(5) } }', /never waits/);
  failsWith('pattern main { while true { x = 1 } }', /missing a wait/);
  failsWith('pattern main { start { run main() } }', /missing a wait/);
  failsWith('pattern main { run main() }', /calls itself/);
  failsWith('def f(a) = f(a) pattern main { x = f(1) }', /calls itself/);
  failsWith('pattern main { fire ring() }', /needs a value for 'n'/);
  failsWith('pattern main { fire ring(1, 2, 3) }', /takes 2 arguments/);
  failsWith('pattern main { fire ring(3, foo: 3) }', /no parameter 'foo'/);
  failsWith('pattern main {\n fire ring(true) }', /In ring\(\)/, 2);
  failsWith('pattern main { fire ring(3) as i size: i }', /shared by the whole volley/);
  failsWith('shape s { wait 3 } pattern main { fire s() }', /inside a shape/);
  failsWith('shape s { x = 3 } pattern main { fire s() }', /place/);
  failsWith('pattern main { break }', /inside a loop/);
  failsWith('pattern main { loop every 5 { start { break } } }', /inside a loop/);
  failsWith('pattern main { speed = 1 / 0 }', /divided by zero/);
  failsWith('pattern main { type = true }', /'type' needs a number/);
  failsWith('pattern main { fire type: 1.5 }', /'type' needs a whole number/);
  failsWith('pattern main { type = 3 over 20 }', /can't change gradually/);
  failsWith('pattern main { difficulty = 3 }', /read but not changed/);
  failsWith('pattern main { if 3 { } }', /true or false/);
  failsWith('pattern main { aim = 3 }', /read but not changed/);
  failsWith('pattern main { x = 3px }', /'3px'/);
  failsWith('pattern main { fire ring(5|7) }', /Unexpected character '\|'/);
  failsWith('pattern main {\n loop every 2 {\n}', /never closed/, 1);
  failsWith('pattern a { } pattern a { }', /already declared/);
  failsWith('pattern p(n) { }', /no default value/);
  failsWith('', /no pattern/);
  failsWith('bullet b { } pattern main { fire b() { } }', /already has a body/);
  failsWith('bullet b { } pattern main { run b() }', /fire b\(\)/);
});

for (const file of readdirSync('examples')) {
  test(`examples/${file} plays at every difficulty`, () => {
    const source = readFileSync(`examples/${file}`, 'utf8');
    for (const difficulty of [0, 1, 1.5, 2, 3]) {
      const world = compile(source).start({ difficulty });
      let peak = 0;
      for (let i = 0; i < 1500; i++) {
        world.step();
        peak = Math.max(peak, world.bullets.length);
      }
      assert.ok(peak > 10, `only ${peak} bullets at difficulty ${difficulty}`);
      assert.equal(world.dropped, 0);
    }
  });
}

for (const phase of ['Sparks', 'Pinwheel', 'Fireworks']) {
  test(`the phase ${phase} of the example game plays at every difficulty`, () => {
    const source = `${readFileSync('game/boss.hanabi', 'utf8')}\npattern main { run ${phase}() }`;
    for (const difficulty of [0, 1, 1.5, 2, 3]) assert.ok(play(source, 1500, { difficulty }).bullets.length > 0);
  });
}

test('every hanabi snippet in the docs plays', () => {
  for (const file of ['README.md', 'docs/reference.md'].filter(existsSync)) {
    const text = readFileSync(file, 'utf8');
    for (const [, code] of text.matchAll(/```hanabi\r?\n([\s\S]*?)```/g)) {
      const source = /^(pattern|bullet|shape|def)\b/m.test(code) ? code : `pattern main {\n${code}\n}`;
      try {
        play(/^pattern\b/m.test(source) ? source : `${source}\npattern main { }`, 200);
      } catch (e) {
        assert.fail(`${file}: ${e instanceof HanabiError ? e.format(source) : e.stack}`);
      }
    }
  }
});

test('the results that the C# version is checked against are up to date', () => {
  assert.ok(readFileSync(REFERENCE, 'utf8') === recordAll(), "The language behaves differently now. Run 'npm run record', then update dotnet/ until its tests pass.");
});

test('the generated files of the Unity package and the Godot addon are up to date', () => {
  assert.deepEqual(outdated(), [], "Run 'npm run build'.");
});
