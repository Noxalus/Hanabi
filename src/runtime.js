import { HanabiError } from './errors.js';
import { angleOf, cos, shortestTurn, sin } from './values.js';

// What a statement tells the block around it.
export const BREAK = 1;
export const VANISH = 2;
// Yielded by `together`; a number yielded instead is a wait, in frames.
export const JOIN = Symbol('join');

const EASES = {
  linear: (t) => t,
  in: (t) => t * t,
  out: (t) => t * (2 - t),
  inout: (t) => t * t * (3 - 2 * t),
};

const number = (key) => ({ type: 'number', get: (s) => s[key], set: (s, v) => { s[key] = v; } });
const setVelocity = (s, vx, vy) => {
  s.speed = Math.hypot(vx, vy);
  if (s.speed > 0) s.dir = angleOf(vx, vy);
};

// Everything a pattern can assign on `self`.
export const PROPS = {
  x: number('x'),
  y: number('y'),
  dir: number('dir'),
  speed: number('speed'),
  turn: number('turn'),
  accel: number('accel'),
  size: number('size'),
  length: number('length'),
  bounce: number('bounce'),
  vx: { type: 'number', get: (s) => s.speed * sin(s.dir), set: (s, v) => setVelocity(s, v, -s.speed * cos(s.dir)) },
  vy: { type: 'number', get: (s) => -s.speed * cos(s.dir), set: (s, v) => setVelocity(s, s.speed * sin(s.dir), v) },
  type: { ...number('type'), whole: true }, // means nothing here: the game decides what each type looks like
  armed: { type: 'boolean', get: (s) => s.armed, set: (s, v) => { s.armed = v; } },
};

export const typeOf = (v) => {
  if (Array.isArray(v)) return 'list';
  if (v === undefined) return 'nothing';
  return typeof v;
};

export function setProp(self, name, value, loc) {
  const prop = PROPS[name];
  if (typeOf(value) !== prop.type) {
    throw new HanabiError(`'${name}' needs a ${prop.type}, but got a ${typeOf(value)}.`, loc);
  }
  if (prop.type === 'number' && !Number.isFinite(value)) {
    throw new HanabiError(`'${name}' would become ${value}. Is something divided by zero?`, loc);
  }
  if (prop.whole && !Number.isInteger(value)) throw new HanabiError(`'${name}' needs a whole number, but got ${value}.`, loc);
  prop.set(self, value);
}

// A bullet, or the emitter ("boss") that the main pattern runs on.
class Entity {
  constructor(world, parent) {
    this.world = world;
    this.parent = parent;
    this.x = parent ? parent.x : world.width / 2;
    this.y = parent ? parent.y : world.height * 0.22;
    this.dir = parent ? parent.dir : 180;
    this.speed = parent ? 2 : 0;
    this.turn = 0;
    this.accel = 0;
    this.type = 1;
    this.size = 1;
    this.length = 0;
    this.bounce = 0;
    this.armed = true;
    this.age = 0;
    this.dead = false;
    this.body = null; // { block, env }, run on the first frame
    this.threads = null;
    this.tweens = null;
  }

  // Runs a block next to whatever this entity is already doing.
  startThread(block, env, parent = null) {
    this.world.burn(block.loc);
    const thread = { gen: block.gen(env, this), wake: this.world.now, parent, pending: 0, joinWake: 0, done: false };
    (this.threads ??= []).push(thread);
    return thread;
  }

  cancelTween(target, key) {
    if (this.tweens) this.tweens = this.tweens.filter((t) => t.target !== target || t.key !== key);
  }

  // Changes a property (target = null) or a variable (target = its scope) over `time` frames.
  addTween(target, key, from, to, time, ease, loc) {
    this.cancelTween(target, key);
    if (key === 'dir' && target === null && to.shortest) to = from + shortestTurn(from, to.value);
    else to = to.value;
    (this.tweens ??= []).push({ target, key, from, to, time, ease: EASES[ease], elapsed: 0, loc });
  }
}

// One running simulation. Same program + seed + difficulty + player movement = same result.
export class World {
  // `difficulty` is any number; the game picks the scale. `hitRadius` maps a bullet type to its radius at size 1.
  constructor({ width = 384, height = 448, seed = 1, difficulty = 1, margin = 64, maxBullets = 10000, hitRadius = () => 4, player } = {}) {
    if (!Number.isFinite(difficulty)) throw new HanabiError(`The difficulty has to be a number, but got ${difficulty}.`);
    Object.assign(this, { width, height, difficulty, margin, maxBullets, hitRadius });
    this.player = player ?? { x: width / 2, y: height * 0.85 };
    this.state = seed >>> 0;
    this.frame = 0;
    this.now = 0; // like frame, but keeps the fraction of waits such as 2.5
    this.thread = null;
    this.bullets = [];
    this.dropped = 0; // bullets refused because of maxBullets
    this.fuel = FUEL;
    this.globals = Object.create(null);
    this.boss = new Entity(this, null);
  }

  // The main pattern is over and nothing is left on screen.
  get finished() {
    return this.frame > 0 && (this.boss.dead || !this.boss.threads?.length) && !this.bullets.length;
  }

  random() { // mulberry32
    this.state = (this.state + 0x6d2b79f5) | 0;
    let t = Math.imul(this.state ^ (this.state >>> 15), 1 | this.state);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  }

  // Counts work, so that a loop that never waits is an error and not a freeze.
  burn(loc) {
    if (--this.fuel < 0) {
      throw new HanabiError('This does too much work in a single frame. Is a loop missing a wait?', loc);
    }
  }

  spawn(parent, loc) {
    this.burn(loc);
    if (this.bullets.length >= this.maxBullets) {
      this.dropped++;
      return null;
    }
    const bullet = new Entity(this, parent);
    this.bullets.push(bullet);
    return bullet;
  }

  // Advances the simulation by one frame.
  step() {
    this.fuel = FUEL;
    this.#tick(this.boss);
    // Bullets fired during this loop are appended, and get their first tick right away.
    for (let i = 0; i < this.bullets.length; i++) this.#tick(this.bullets[i]);
    let kept = 0;
    for (const b of this.bullets) if (!b.dead) this.bullets[kept++] = b;
    this.bullets.length = kept;
    this.frame++;
  }

  // The first armed bullet touching a circle, or null.
  hitTest(px, py, radius = 0) {
    for (const b of this.bullets) {
      const hit = this.hitRadius(b.type) * b.size;
      if (!b.armed || hit <= 0) continue;
      let dx = px - b.x;
      let dy = py - b.y;
      if (b.length > 0) { // distance to the segment that starts at the bullet
        const ux = sin(b.dir);
        const uy = -cos(b.dir);
        const along = Math.max(0, Math.min(b.length, dx * ux + dy * uy));
        dx -= along * ux;
        dy -= along * uy;
      }
      if (dx * dx + dy * dy < (hit + radius) ** 2) return b;
    }
    return null;
  }

  #tick(e) {
    if (e.dead) return;
    if (e.body) {
      const { block, env } = e.body;
      e.body = null;
      this.now = this.frame;
      if (!block.sync) e.startThread(block, env);
      else if (block.run(env, e) === VANISH) e.dead = true;
    }
    if (e.threads) {
      for (let i = 0; i < e.threads.length && !e.dead; i++) this.#runThread(e, e.threads[i]);
      e.threads = e.threads.filter((t) => !t.done);
      if (!e.threads.length) e.threads = null;
    }
    if (e.dead) return;
    if (e.tweens) this.#runTweens(e);
    e.speed += e.accel;
    e.dir += e.turn;
    if (e.speed !== 0) {
      e.x += e.speed * sin(e.dir);
      e.y -= e.speed * cos(e.dir);
      if (e.bounce > 0) this.#bounce(e);
    }
    e.age++;
    if (e !== this.boss && this.#isOutside(e)) e.dead = true;
  }

  #runThread(e, t) {
    while (!t.done && !e.dead && t.pending === 0 && t.wake <= this.frame + 1e-9) {
      this.now = t.wake;
      this.thread = t;
      const { value, done } = t.gen.next();
      if (!done) {
        if (value !== JOIN) t.wake += value;
        continue;
      }
      t.done = true;
      if (value === VANISH) e.dead = true;
      const p = t.parent;
      if (p) {
        p.joinWake = Math.max(p.joinWake, t.wake);
        if (--p.pending === 0) {
          p.wake = p.joinWake;
          this.#runThread(e, p);
        }
      }
    }
  }

  #runTweens(e) {
    e.tweens = e.tweens.filter((t) => {
      const k = Math.min(1, ++t.elapsed / t.time);
      const f = t.ease(k);
      const value = k === 1 ? t.to : t.from + (t.to - t.from) * f;
      if (t.target) t.target[t.key] = value;
      else setProp(e, t.key, value, t.loc);
      return k < 1;
    });
    if (!e.tweens.length) e.tweens = null;
  }

  // Bounces off the left, right and top edges. The bottom stays open.
  #bounce(e) {
    const vx = PROPS.vx.get(e);
    const vy = PROPS.vy.get(e);
    if ((e.x < 0 && vx < 0) || (e.x > this.width && vx > 0)) {
      e.x = e.x < 0 ? -e.x : 2 * this.width - e.x;
      e.dir = -e.dir;
      e.bounce--;
    }
    if (e.bounce > 0 && e.y < 0 && vy < 0) {
      e.y = -e.y;
      e.dir = 180 - e.dir;
      e.bounce--;
    }
  }

  #isOutside(e) {
    const m = this.margin;
    const endX = e.x + e.length * sin(e.dir);
    const endY = e.y - e.length * cos(e.dir);
    return Math.max(e.x, endX) < -m || Math.min(e.x, endX) > this.width + m
      || Math.max(e.y, endY) < -m || Math.min(e.y, endY) > this.height + m;
  }
}
const FUEL = 400000;

