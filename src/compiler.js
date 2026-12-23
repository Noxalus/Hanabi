import { HanabiError, suggest } from './errors.js';
import { parse } from './parser.js';
import { PRELUDE } from './prelude.js';
import { BREAK, JOIN, PROPS, VANISH, World, setProp, typeOf } from './runtime.js';
import { angleOf, cos, mod, sin } from './values.js';

// Turns the syntax tree into closures. Expressions become (env, self) => value.
// Statements become { sync: true, run } when they can't wait, or { sync: false, gen }
// (a generator) when they can. Only code that waits pays for a generator.
//
// Variables live in `env` objects chained by prototype; `self` is the entity
// (bullet or boss) that runs the code. All names are checked here, before anything runs.

const READ_ONLY = {
  aim: (s) => angleOf(s.world.player.x - s.x, s.world.player.y - s.y),
  age: (s) => s.age,
  difficulty: (s) => s.world.difficulty,
  width: (s) => s.world.width,
  height: (s) => s.world.height,
};
const RESERVED = new Set([...Object.keys(PROPS), ...Object.keys(READ_ONLY), 'player', 'parent']);
const CONSTANTS = { up: 0, right: 90, down: 180, left: 270 };

// name: [fewest arguments, most arguments, (self, ...args) => value]. Arguments are numbers, except for pick and len.
const FUNCTIONS = {
  sin: [1, 1, (_, a) => sin(a)],
  cos: [1, 1, (_, a) => cos(a)],
  abs: [1, 1, (_, a) => Math.abs(a)],
  sign: [1, 1, (_, a) => Math.sign(a)],
  floor: [1, 1, (_, a) => Math.floor(a)],
  ceil: [1, 1, (_, a) => Math.ceil(a)],
  round: [1, 1, (_, a) => Math.round(a)],
  sqrt: [1, 1, (_, a) => Math.sqrt(a)],
  pow: [2, 2, (_, a, b) => a ** b],
  min: [1, Infinity, (_, ...a) => Math.min(...a)],
  max: [1, Infinity, (_, ...a) => Math.max(...a)],
  clamp: [3, 3, (_, v, lo, hi) => Math.max(lo, Math.min(hi, v))],
  lerp: [3, 3, (_, a, b, t) => a + (b - a) * t],
  rand: [0, 2, (s, a = 1, b) => (b === undefined ? s.world.random() * a : a + s.world.random() * (b - a))],
  randint: [2, 2, (s, a, b) => a + Math.floor(s.world.random() * (b - a + 1))],
  chance: [1, 1, (s, p) => s.world.random() < p],
  angle: [2, 2, (_, dx, dy) => angleOf(dx, dy)],
  toward: [2, 2, (s, x, y) => angleOf(x - s.x, y - s.y)],
  distance: [2, 2, (s, x, y) => Math.hypot(x - s.x, y - s.y)],
  pick: [1, 1, (s, list) => list[Math.floor(s.world.random() * list.length)], 'list'],
  len: [1, 1, (_, list) => list.length, 'list'],
};

const PLACE = { turn: 0, out: 0, side: 0, scale: 1, boost: 0 };
const SINK = Symbol('sink'); // where `place` sends its result
const COPY = Symbol('copy'); // marks the env of a bullet, which owns copies of outer variables

class Scope {
  constructor(parent = null, names = []) {
    this.parent = parent;
    this.names = new Set(names);
  }
  has(name) {
    return this.names.has(name) || (this.parent?.has(name) ?? false);
  }
  all() {
    return [...this.names, ...(this.parent?.all() ?? [])];
  }
}

const hasOwn = Object.hasOwn;

// The env that an assignment to `name` writes to.
function ownerOf(env, name) {
  let e = env;
  while (!hasOwn(e, name) && !hasOwn(e, COPY)) e = Object.getPrototypeOf(e);
  return e;
}

// Copies all local variables, so a bullet keeps the values from when it was fired.
function snapshot(env, globals) {
  const copy = Object.create(globals);
  for (let e = env; e !== globals; e = Object.getPrototypeOf(e)) {
    for (const key of Object.keys(e)) if (!hasOwn(copy, key)) copy[key] = e[key];
  }
  return copy;
}

export function compile(source) {
  const decls = new Map();
  for (const d of parse(PRELUDE, 'prelude')) decls.set(d.name, d);
  const userDecls = parse(source);
  for (const d of userDecls) {
    const existing = decls.get(d.name);
    if (existing && existing.loc.origin !== 'prelude') fail(`'${d.name}' is already declared on line ${existing.loc.line}.`, d.loc);
    checkName(d.name, d.loc);
    decls.set(d.name, d);
  }

  const lets = userDecls.filter((d) => d.kind === 'let');
  const globals = new Scope();
  for (const d of lets) { // in order, so a constant can only use the ones above it
    d.run = expr(d.value, globals);
    globals.names.add(d.name);
  }

  const signatures = [...decls.values()].filter((d) => d.kind !== 'let');
  for (const d of signatures) {
    d.scope = new Scope(globals);
    for (const p of d.params) {
      checkName(p.name, p.loc);
      p.run = p.fallback && expr(p.fallback, d.scope);
      d.scope.names.add(p.name);
    }
  }
  for (const d of signatures) {
    if (d.kind === 'def') d.run = expr(d.value, d.scope);
    else if (d.kind === 'bullet') {
      d.clauses = propClauses(d.clauses, d.scope);
      d.block = block(d.body, new Scope(d.scope, ['index', 'count']), { kind: 'bullet', loop: null });
    } else d.block = block(d.body, d.scope, { kind: d.kind, loop: null });
  }

  const patterns = userDecls.filter((d) => d.kind === 'pattern');
  if (!patterns.length) fail("There is no pattern to play. Declare one with 'pattern main { ... }'.", { line: 1, col: 1 });
  const main = patterns.find((p) => p.name === 'main') ?? patterns.at(-1);

  return {
    patterns: patterns.map((p) => p.name),
    main: main.name,
    // The patterns that can be played on their own, without arguments.
    playable: patterns.filter((p) => p.params.every((q) => q.fallback)).map((p) => p.name),
    // Options: pattern, seed, difficulty, width, height, player, maxBullets, margin, hitRadius.
    start(options = {}) {
      const name = options.pattern ?? main.name;
      const pattern = patterns.find((p) => p.name === name);
      if (!pattern) throw new HanabiError(`There is no pattern called '${name}'.`);
      const required = pattern.params.find((p) => !p.run);
      if (required) fail(`'${name}' can't be played on its own: parameter '${required.name}' has no default value.`, required.loc);
      const world = new World(options);
      return guard(() => {
        for (const d of lets) world.globals[d.name] = d.run(world.globals, world.boss);
        world.boss.body = { block: pattern.block, env: bind(pattern, [], null)(world.globals, world.boss) };
        const step = world.step.bind(world);
        world.step = () => guard(step);
        return world;
      });
    },
  };

  // --- names and errors ---

  function fail(message, loc) {
    throw new HanabiError(message, loc);
  }

  function checkName(name, loc) {
    if (RESERVED.has(name)) fail(`'${name}' is built in, so it can't be used as a new name.`, loc);
  }

  function find(name, kinds, loc) {
    const d = decls.get(name);
    if (d && kinds.includes(d.kind)) return d;
    if (d) {
      const how = { pattern: `run ${name}()`, bullet: `fire ${name}()`, shape: `fire ${name}(...)`, def: `${name}(...) inside an expression`, let: name }[d.kind];
      fail(`'${name}' is a ${d.kind === 'let' ? 'constant' : d.kind}. Use it as: ${how}`, loc);
    }
    if (hasOwn(FUNCTIONS, name) && !kinds.includes('def')) fail(`'${name}' is a function, so it only works inside an expression.`, loc);
    const known = [...decls.values()].filter((o) => kinds.includes(o.kind)).map((o) => o.name);
    if (kinds.includes('def')) known.push(...Object.keys(FUNCTIONS));
    const what = kinds.includes('def') ? 'function' : kinds.join(' or ');
    return fail(`There is no ${what} called '${name}'.${suggest(name, known)}`, loc);
  }

  // Turns call arguments into (env, self) => the env the callee starts with.
  // Pass scope = null when there are no arguments to compile.
  function bind(decl, args, scope) {
    const given = new Map();
    args.forEach((a, i) => {
      const param = a.name ? decl.params.find((p) => p.name === a.name) : decl.params[i];
      if (!param && a.name) fail(`'${decl.name}' has no parameter '${a.name}'.${suggest(a.name, decl.params.map((p) => p.name))}`, a.loc);
      if (!param) fail(`'${decl.name}' takes ${decl.params.length} argument${decl.params.length === 1 ? '' : 's'}, but got ${args.length}.`, a.loc);
      if (given.has(param)) fail(`'${param.name}' is given twice.`, a.loc);
      given.set(param, expr(a.value, scope));
    });
    return (env, self) => {
      const inner = Object.create(self.world.globals);
      for (const p of decl.params) {
        const arg = given.get(p);
        inner[p.name] = arg ? arg(env, self) : p.run(inner, self);
      }
      return inner;
    };
  }

  function call(decl, node, scope) {
    const bound = bind(decl, node.args, scope);
    const names = new Set(node.args.map((a, i) => a.name ?? decl.params[i].name));
    const missing = decl.params.find((p) => !p.fallback && !names.has(p.name));
    if (missing) fail(`'${decl.name}' needs a value for '${missing.name}'.`, node.loc);
    return bound;
  }

  // --- expressions ---

  function num(node, scope, what) {
    const f = expr(node, scope);
    return (env, self) => {
      const v = f(env, self);
      if (typeof v !== 'number' || Number.isNaN(v)) fail(`${what} needs a number, but got ${typeof v === 'number' ? 'an undefined result' : `a ${typeOf(v)}`}.`, node.loc);
      return v;
    };
  }

  function condition(node, scope) {
    const f = expr(node, scope);
    return (env, self) => {
      const v = f(env, self);
      if (typeof v !== 'boolean') fail(`A condition has to be true or false, but this is a ${typeOf(v)}.`, node.loc);
      return v;
    };
  }

  function expr(node, scope) {
    const { loc } = node;
    switch (node.kind) {
      case 'num':
      case 'bool': {
        const { value } = node;
        return () => value;
      }
      case 'list': {
        const items = node.items.map((i) => expr(i, scope));
        return (env, self) => items.map((f) => f(env, self));
      }
      case 'ternary': {
        const cond = condition(node.cond, scope);
        const then = expr(node.then, scope);
        const other = expr(node.other, scope);
        return (env, self) => (cond(env, self) ? then(env, self) : other(env, self));
      }
      case 'unary': {
        if (node.op === 'not') {
          const f = condition(node.value, scope);
          return (env, self) => !f(env, self);
        }
        const f = num(node.value, scope, "'-'");
        return (env, self) => -f(env, self);
      }
      case 'index': {
        const list = expr(node.list, scope);
        const index = num(node.index, scope, 'A list index');
        return (env, self) => {
          const l = list(env, self);
          if (!Array.isArray(l)) fail(`Only a list can be indexed with [ ], but this is a ${typeOf(l)}.`, loc);
          return l[mod(Math.floor(index(env, self)), l.length)]; // wraps around
        };
      }
      case 'member': {
        const { object, name } = node;
        if (object === 'player' && (name === 'x' || name === 'y')) return (_, self) => self.world.player[name];
        if (object === 'player') fail("The player only has 'player.x' and 'player.y'.", loc);
        if (object !== 'parent') fail(`'.' only works on 'player' and 'parent'.`, loc);
        if (!hasOwn(PROPS, name)) fail(`There is no property 'parent.${name}'.${suggest(name, Object.keys(PROPS))}`, loc);
        const { get } = PROPS[name];
        return (_, self) => get(self.parent ?? self);
      }
      case 'var':
        return variable(node.name, scope, loc);
      case 'binary':
        return binary(node, scope);
      case 'call':
        return callExpr(node, scope);
      default:
        throw new Error(`Unknown expression ${node.kind}`);
    }
  }

  function variable(name, scope, loc) {
    if (hasOwn(PROPS, name)) {
      const { get } = PROPS[name];
      return (_, self) => get(self);
    }
    if (hasOwn(READ_ONLY, name)) {
      const get = READ_ONLY[name];
      return (_, self) => get(self);
    }
    if (scope.has(name)) return (env) => env[name];
    if (hasOwn(CONSTANTS, name)) {
      const value = CONSTANTS[name];
      return () => value;
    }
    if (name === 'player' || name === 'parent') fail(`Write '${name}.x' or '${name}.y'.`, loc);
    if (hasOwn(FUNCTIONS, name) || decls.get(name)?.kind === 'def') fail(`'${name}' is a function: call it with parentheses, ${name}(...).`, loc);
    if (scope.labels?.has(name)) {
      fail(`'${name}' is different for each bullet, but 'name: value' settings are shared by the whole volley. Set it in the block instead: { ... = ... ${name} ... }`, loc);
    }
    const known = [...scope.all(), ...RESERVED, ...Object.keys(CONSTANTS)];
    return fail(`Unknown name '${name}'.${suggest(name, known)}`, loc);
  }

  function binary(node, scope) {
    const { op, loc } = node;
    if (op === 'and' || op === 'or') {
      const a = condition(node.left, scope);
      const b = condition(node.right, scope);
      return op === 'and' ? (e, s) => a(e, s) && b(e, s) : (e, s) => a(e, s) || b(e, s);
    }
    const left = expr(node.left, scope);
    const right = expr(node.right, scope);
    if (op === '==') return (e, s) => left(e, s) === right(e, s);
    if (op === '!=') return (e, s) => left(e, s) !== right(e, s);
    const apply = arithmetic(op, loc);
    return (e, s) => apply(left(e, s), right(e, s), s);
  }

  function arithmetic(op, loc) {
    const f = {
      '+': (a, b) => a + b,
      '-': (a, b) => a - b,
      '*': (a, b) => a * b,
      '/': (a, b) => a / b,
      '%': mod,
      '~': (a, b, self) => a + (self.world.random() * 2 - 1) * b,
      '<': (a, b) => a < b,
      '>': (a, b) => a > b,
      '<=': (a, b) => a <= b,
      '>=': (a, b) => a >= b,
    }[op];
    return (a, b, self) => {
      if (typeof a !== 'number' || typeof b !== 'number') {
        fail(`'${op}' works on numbers, but got a ${typeOf(typeof a !== 'number' ? a : b)}.`, loc);
      }
      return f(a, b, self);
    };
  }

  function callExpr(node, scope) {
    const { name, loc } = node;
    if (decls.has(name) || !hasOwn(FUNCTIONS, name)) {
      const def = find(name, ['def'], loc);
      const bound = call(def, node, scope);
      return (env, self) => {
        self.world.burn(loc);
        return def.run(bound(env, self), self);
      };
    }
    const [least, most, f, type = 'number'] = FUNCTIONS[name];
    const named = node.args.find((a) => a.name);
    if (named) fail(`'${name}' doesn't take named arguments.`, named.loc);
    if (node.args.length < least || node.args.length > most) {
      const range = most === Infinity ? `at least ${least}` : least === most ? least : `${least} to ${most}`;
      fail(`'${name}' takes ${range} argument${range === 1 ? '' : 's'}, but got ${node.args.length}.`, loc);
    }
    const args = node.args.map((a) => expr(a.value, scope));
    return (env, self) => f(self, ...args.map((g, i) => {
      const v = g(env, self);
      if (typeOf(v) !== type) fail(`'${name}' needs a ${type}, but got a ${typeOf(v)}.`, node.args[i].loc);
      return v;
    }));
  }

  // --- statements ---

  // ctx.kind: 'pattern', 'bullet' or 'shape'. ctx.loop: the loop around this code, if any.
  function block(node, parentScope, ctx) {
    const scope = new Scope(parentScope);
    const list = node.body.map((s) => statement(s, scope, ctx));
    const ownsVariables = scope.names.size > 0;
    const sync = list.every((s) => s.sync);
    const result = {
      sync,
      loc: node.loc,
      run: sync && ((env, self) => {
        if (ownsVariables) env = Object.create(env);
        for (const s of list) {
          const signal = s.run(env, self);
          if (signal) return signal;
        }
        return 0;
      }),
      gen: function* (env, self) {
        if (sync) return result.run(env, self);
        if (ownsVariables) env = Object.create(env);
        for (const s of list) {
          const signal = s.sync ? s.run(env, self) : yield* s.gen(env, self);
          if (signal) return signal;
        }
        return 0;
      },
    };
    return result;
  }

  // Properties set with ':' on a fire statement or a bullet declaration.
  function propClauses(clauses, scope) {
    return clauses.map((c) => {
      if (!hasOwn(PROPS, c.name)) fail(`Bullets have no property '${c.name}'.${suggest(c.name, Object.keys(PROPS))}`, c.loc);
      return { name: c.name, loc: c.loc, run: expr(c.value, scope) };
    });
  }

  function statement(node, scope, ctx) {
    const { loc } = node;
    const sync = (run) => ({ sync: true, run });
    const only = (kinds, what) => {
      if (!kinds.includes(ctx.kind)) fail(`${what} can't be used inside a ${ctx.kind}.${ctx.kind === 'shape' ? ' A shape is placed in an instant.' : ''}`, loc);
    };
    switch (node.kind) {
      case 'let': {
        checkName(node.name, loc);
        const value = expr(node.value, scope);
        if (scope.names.has(node.name)) fail(`'${node.name}' already exists here. To change it, drop the 'let'.`, loc);
        scope.names.add(node.name);
        return sync((env, self) => { env[node.name] = value(env, self); });
      }
      case 'assign':
        return assign(node, scope, ctx);
      case 'fire':
        only(['pattern', 'bullet'], "'fire'");
        return sync(fire(node, scope));
      case 'place': {
        only(['shape'], "'place'");
        const list = node.clauses.map((c) => {
          if (!hasOwn(PLACE, c.name)) fail(`'place' has no '${c.name}'. It takes ${Object.keys(PLACE).join(', ')}.${suggest(c.name, Object.keys(PLACE))}`, c.loc);
          return { name: c.name, run: num(c.value, scope, `'${c.name}'`) };
        });
        return sync((env, self) => {
          self.world.burn(loc);
          const placement = { ...PLACE };
          for (const c of list) placement[c.name] = c.run(env, self);
          env[SINK](placement);
        });
      }
      case 'wait': {
        only(['pattern', 'bullet'], "'wait'");
        const time = num(node.time, scope, "'wait'");
        return {
          sync: false,
          * gen(env, self) {
            const t = time(env, self);
            if (t > 0) yield t;
          },
        };
      }
      case 'waitUntil': {
        only(['pattern', 'bullet'], "'wait'");
        const cond = condition(node.cond, scope);
        return {
          sync: false,
          * gen(env, self) {
            while (!cond(env, self)) yield 1;
          },
        };
      }
      case 'repeat':
      case 'while':
      case 'for':
        return loop(node, scope, ctx);
      case 'if': {
        const cond = condition(node.cond, scope);
        const then = block(node.then, scope, ctx);
        const other = node.other && block(node.other, scope, ctx);
        if (then.sync && (!other || other.sync)) {
          return sync((env, self) => (cond(env, self) ? then.run(env, self) : other?.run(env, self)));
        }
        return {
          sync: false,
          * gen(env, self) {
            const branch = cond(env, self) ? then : other;
            return branch ? yield* branch.gen(env, self) : 0;
          },
        };
      }
      case 'run': {
        only(['pattern', 'bullet'], "'run'");
        const pattern = find(node.call.name, ['pattern'], node.call.loc);
        const bound = call(pattern, node.call, scope);
        return {
          sync: false,
          * gen(env, self) {
            self.world.burn(loc);
            return yield* pattern.block.gen(bound(env, self), self);
          },
        };
      }
      case 'start': {
        only(['pattern', 'bullet'], "'start'");
        const body = block(node.body, scope, { ...ctx, loop: null });
        return sync((env, self) => { self.startThread(body, env); });
      }
      case 'together': {
        only(['pattern', 'bullet'], "'together'");
        const parts = node.body.body.map((s) => {
          if (s.kind === 'let') fail("The statements in 'together' all start at once, so a 'let' has to go above it.", s.loc);
          return block({ body: [s], loc: s.loc }, scope, { ...ctx, loop: null });
        });
        return {
          sync: false,
          * gen(env, self) {
            const { thread } = self.world;
            thread.joinWake = 0;
            for (const part of parts) {
              thread.pending++;
              self.startThread(part, env, thread);
            }
            if (parts.length) yield JOIN;
          },
        };
      }
      case 'vanish':
        only(['pattern', 'bullet'], "'vanish'");
        for (let l = ctx.loop; l; l = l.outer) l.canEnd = true;
        return sync(() => VANISH);
      case 'break':
        if (!ctx.loop) fail("'break' only works inside a loop.", loc);
        ctx.loop.canEnd = true;
        return sync(() => BREAK);
      default:
        throw new Error(`Unknown statement ${node.kind}`);
    }
  }

  function loop(node, scope, ctx) {
    const { loc } = node;
    if (node.every && ctx.kind === 'shape') fail("'every' can't be used inside a shape. A shape is placed in an instant.", loc);
    const every = node.every && num(node.every, scope, "'every'");
    const label = node.kind === 'for' ? node.name : node.label;
    if (label) checkName(label, loc);
    const info = { canEnd: false, outer: ctx.loop };
    const body = block(node.body, label ? new Scope(scope, [label]) : scope, { ...ctx, loop: info });
    if (node.kind === 'repeat' && !node.count && !every && body.sync && !info.canEnd) {
      fail("This loop never waits, so it would freeze. Add 'every 5' after 'loop', or a 'wait' inside.", loc);
    }

    // values(env, self) lists what the label takes on each round.
    let values;
    if (node.kind === 'while') {
      const cond = condition(node.cond, scope);
      values = function* (env, self) {
        while (cond(env, self)) yield 0;
      };
    } else if (node.kind === 'repeat') {
      const count = node.count ? num(node.count, scope, "'repeat'") : () => Infinity;
      values = function* (env, self) {
        const n = Math.floor(count(env, self) + 1e-9);
        for (let i = 0; i < n; i++) yield i;
      };
    } else if (node.to) {
      const from = num(node.from, scope, "'for'");
      const to = num(node.to, scope, "'for'");
      const step = node.step && num(node.step, scope, "'step'");
      values = function* (env, self) {
        const a = from(env, self);
        const b = to(env, self);
        const by = step ? step(env, self) : a <= b ? 1 : -1;
        if (by === 0) fail("'step' can't be 0.", loc);
        for (let i = 0, v = a; by > 0 ? v < b - 1e-9 : v > b + 1e-9; v = a + ++i * by) yield v;
      };
    } else {
      const list = expr(node.from, scope);
      values = (env, self) => {
        const l = list(env, self);
        if (!Array.isArray(l)) fail(`'for' needs a range like 0..10 or a list, but got a ${typeOf(l)}.`, loc);
        return l;
      };
    }

    const enter = (env, value) => {
      if (!label) return env;
      const inner = Object.create(env);
      inner[label] = value;
      return inner;
    };
    if (body.sync && !every) {
      return {
        sync: true,
        run(env, self) {
          for (const v of values(env, self)) {
            self.world.burn(loc);
            const signal = body.run(enter(env, v), self);
            if (signal === BREAK) break;
            if (signal) return signal;
          }
          return 0;
        },
      };
    }
    return {
      sync: false,
      * gen(env, self) {
        for (const v of values(env, self)) {
          self.world.burn(loc);
          const inner = enter(env, v);
          const signal = body.sync ? body.run(inner, self) : yield* body.gen(inner, self);
          if (signal === BREAK) break;
          if (signal) return signal;
          if (every) {
            const t = every(env, self);
            if (t > 0) yield t;
          }
        }
        return 0;
      },
    };
  }

  function assign(node, scope, ctx) {
    const { name, op, loc } = node;
    const isProp = hasOwn(PROPS, name);
    if (ctx.kind === 'shape' && isProp) fail(`A shape can't change '${name}'. Use 'place' to position bullets.`, loc);
    if (ctx.kind === 'shape' && node.time) fail("'over' can't be used inside a shape. A shape is placed in an instant.", loc);
    if (!isProp) {
      if (RESERVED.has(name)) fail(`'${name}' can be read but not changed.`, loc);
      if (!scope.has(name)) {
        const known = [...scope.all(), ...Object.keys(PROPS)];
        fail(`Unknown name '${name}'.${suggest(name, known) || ` To create it, write 'let ${name} = ...'.`}`, loc);
      }
      if (isGlobal(name, scope)) fail(`'${name}' is a constant. Copy it into a local 'let' to change it.`, loc);
    }
    const read = variable(name, scope, loc);
    const operand = expr(node.value, scope);
    const apply = op && arithmetic(op, loc);
    const value = apply ? (env, self) => apply(read(env, self), operand(env, self), self) : operand;

    if (!node.time) {
      return {
        sync: true,
        run(env, self) {
          const v = value(env, self);
          const target = isProp ? null : ownerOf(env, name);
          if (self.tweens) self.cancelTween(target, name);
          if (isProp) setProp(self, name, v, loc);
          else target[name] = v;
        },
      };
    }

    if (isProp && PROPS[name].whole) fail(`'${name}' can't change gradually. Drop the 'over'.`, loc);
    const time = num(node.time, scope, "'over'");
    // `dir = x over t` takes the short way round; `dir += x over t` turns by exactly x.
    const shortest = !op;
    return {
      sync: true,
      run(env, self) {
        const from = read(env, self);
        const to = value(env, self);
        const type = typeOf(from);
        if (type !== 'number') fail(`'${name}' is a ${type}, so it can't change gradually. Drop the 'over'.`, loc);
        if (typeOf(to) !== type) fail(`'${name}' is a ${type}, but its new value is a ${typeOf(to)}.`, loc);
        const target = isProp ? null : ownerOf(env, name);
        self.addTween(target, name, from, { value: to, shortest }, Math.max(1, time(env, self)), node.ease ?? 'linear', loc);
      },
    };
  }

  function isGlobal(name, scope) {
    let s = scope;
    while (!s.names.has(name)) s = s.parent;
    return s === globals;
  }

  // --- fire ---

  // The chain `ring(8) as i of stack(3) of Petal(i)` is a set of nested loops:
  // each shape places its bullets relative to every placement of the shape before it.
  function fire(node, scope) {
    const { loc } = node;
    let inner = scope;
    let bullet = null;
    const labels = new Set();
    const shapes = [];
    node.chain.forEach((link, i) => {
      const decl = find(link.name, ['shape', 'bullet'], link.loc);
      if (decl.kind === 'bullet') {
        if (i < node.chain.length - 1) fail(`'${link.name}' is a bullet, so it has to come last in the 'of' chain.`, link.loc);
        if (link.label) fail("'as' only works on shapes. Bullets can read 'index' and 'count'.", link.loc);
        bullet = { decl, bind: call(decl, link, new Scope(inner, ['index', 'count'])) };
        return;
      }
      shapes.push({ decl, bind: call(decl, link, inner), label: link.label, loc: link.loc });
      if (link.label) {
        checkName(link.label, link.loc);
        labels.add(link.label);
        inner = new Scope(inner, [link.label]);
      }
    });
    if (bullet && node.body) fail(`'${bullet.decl.name}' already has a body, so this 'fire' can't add a block.`, node.body.loc);

    // Settings are evaluated once per volley, by the shooter.
    const volleyScope = new Scope(scope);
    volleyScope.labels = new Set([...labels, 'index', 'count']);
    const settings = propClauses(node.clauses, volleyScope);
    const body = node.body && block(node.body, new Scope(inner, ['index', 'count']), { kind: 'bullet', loop: null });

    return (env, self) => {
      const { world } = self;
      const values = settings.map((c) => c.run(env, self));
      const spots = [];
      const visit = (level, here, spot) => {
        if (level === shapes.length) {
          spots.push({ ...spot, env: here });
          return;
        }
        const { decl, bind: bindShape, label, loc: at } = shapes[level];
        const shapeEnv = bindShape(here, self);
        let i = 0;
        shapeEnv[SINK] = (p) => {
          let next = here;
          if (label) {
            next = Object.create(here);
            next[label] = i++;
          }
          const turn = spot.turn + p.turn;
          visit(level + 1, next, {
            side: spot.side + sin(turn) * p.out + cos(turn) * p.side,
            forward: spot.forward + cos(turn) * p.out - sin(turn) * p.side,
            turn,
            scale: spot.scale * p.scale,
            boost: spot.boost * p.scale + p.boost,
          });
        };
        try {
          decl.block.run(shapeEnv, self);
        } catch (e) {
          // Point at the user's code, not at the inside of a built-in shape.
          if (e instanceof HanabiError && e.loc?.origin === 'prelude') fail(`In ${decl.name}(): ${e.message}`, at);
          throw e;
        }
      };
      visit(0, env, { side: 0, forward: 0, turn: 0, scale: 1, boost: 0 });

      const shared = body && snapshot(env, world.globals);
      const count = spots.length;
      for (let index = 0; index < count; index++) {
        const spot = spots[index];
        const b = world.spawn(self, loc);
        if (!b) continue;
        if (bullet) {
          const outer = Object.create(spot.env);
          outer.index = index;
          outer.count = count;
          const own = bullet.bind(outer, self);
          for (const c of bullet.decl.clauses) setProp(b, c.name, c.run(own, self), c.loc);
          const bodyEnv = Object.create(own);
          bodyEnv.index = index;
          bodyEnv.count = count;
          b.body = { block: bullet.decl.block, env: bodyEnv };
        } else if (body) {
          const own = Object.create(shared);
          for (const l of labels) own[l] = spot.env[l];
          own.index = index;
          own.count = count;
          own[COPY] = true;
          b.body = { block: body, env: own };
        }
        settings.forEach((c, i) => setProp(b, c.name, values[i], c.loc));
        const { dir } = b;
        b.x += sin(dir) * spot.forward + cos(dir) * spot.side;
        b.y += -cos(dir) * spot.forward + sin(dir) * spot.side;
        b.dir = dir + spot.turn;
        b.speed = b.speed * spot.scale + spot.boost;
      }
    };
  }
}

// Endless recursion in a pattern or def ends up here as a RangeError.
function guard(action) {
  try {
    return action();
  } catch (e) {
    if (e instanceof RangeError) throw new HanabiError('Something calls itself without end. Check for a pattern that runs itself, or a def that uses itself.');
    throw e;
  }
}
