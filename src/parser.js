import { HanabiError } from './errors.js';
import { tokenize } from './lexer.js';

// Recursive descent parser. Line breaks carry no meaning: every statement starts
// with a keyword or with `name =`, so statements never need a separator.
export function parse(source, origin) {
  const tokens = tokenize(source, origin);
  let pos = 0;

  const peek = (n = 0) => tokens[Math.min(pos + n, tokens.length - 1)];
  const next = () => tokens[pos < tokens.length - 1 ? pos++ : pos];
  const locOf = (t) => ({ line: t.line, col: t.col, origin: t.origin });
  const fail = (message, t = peek()) => {
    throw new HanabiError(message, locOf(t));
  };
  const show = (t) => (t.type === 'eof' ? 'the end of the file' : `'${t.value}'`);
  const is = (value, n = 0) => {
    const t = peek(n);
    return (t.type === 'op' || t.type === 'kw') && t.value === value;
  };
  const accept = (value) => (is(value) ? next() : null);
  const expect = (value, where) => accept(value) ?? fail(`Expected '${value}' ${where}, found ${show(peek())}.`);
  const name = (what) => {
    const t = peek();
    if (t.type === 'name') return next();
    return fail(t.type === 'kw' ? `'${t.value}' is a keyword, so it can't be ${what}.` : `Expected ${what}, found ${show(t)}.`);
  };

  // --- expressions, loosest binding first ---

  function expr() {
    const cond = or();
    const q = accept('?');
    if (!q) return cond;
    const then = expr();
    expect(':', "between the two results of '?'");
    return { kind: 'ternary', cond, then, other: expr(), loc: locOf(q) };
  }

  const binary = (operators, operand) => () => {
    let left = operand();
    while (operators.some((o) => is(o))) {
      const t = next();
      left = { kind: 'binary', op: t.value, left, right: operand(), loc: locOf(t) };
    }
    return left;
  };

  function not() {
    const t = accept('not');
    return t ? { kind: 'unary', op: 'not', value: not(), loc: locOf(t) } : comparison();
  }
  function unary() {
    const t = accept('-');
    return t ? { kind: 'unary', op: '-', value: unary(), loc: locOf(t) } : postfix();
  }
  const term = binary(['*', '/', '%'], unary);
  const sum = binary(['+', '-', '~'], term);
  const comparison = binary(['==', '!=', '<=', '>=', '<', '>'], sum);
  const and = binary(['and'], not);
  const or = binary(['or'], and);

  function postfix() {
    let value = primary();
    while (is('[')) {
      const t = next();
      const index = expr();
      expect(']', 'after the index');
      value = { kind: 'index', list: value, index, loc: locOf(t) };
    }
    return value;
  }

  function primary() {
    const t = peek();
    const loc = locOf(t);
    if (t.type === 'num') return next(), { kind: 'num', value: t.value, loc };
    if (accept('true')) return { kind: 'bool', value: true, loc };
    if (accept('false')) return { kind: 'bool', value: false, loc };
    if (accept('(')) {
      const inner = expr();
      expect(')', "to close '('");
      return inner;
    }
    if (accept('[')) {
      const items = [];
      while (!is(']')) {
        items.push(expr());
        if (!accept(',')) break;
      }
      expect(']', 'to close the list');
      if (!items.length) fail('A list needs at least one item.', t);
      return { kind: 'list', items, loc };
    }
    if (t.type === 'name') {
      next();
      if (is('(')) return { kind: 'call', name: t.value, args: args(), loc };
      if (accept('.')) return { kind: 'member', object: t.value, name: name('a property name').value, loc };
      return { kind: 'var', name: t.value, loc };
    }
    return fail(`Expected a value, found ${show(t)}.`);
  }

  // Positional arguments first, then `name: value` ones.
  function args() {
    expect('(', 'before the arguments');
    const list = [];
    while (!is(')')) {
      const t = peek();
      if (t.type === 'name' && is(':', 1)) {
        next();
        next();
        list.push({ name: t.value, value: expr(), loc: locOf(t) });
      } else {
        if (list.some((a) => a.name)) fail('Unnamed arguments have to come before named ones.');
        list.push({ name: null, value: expr(), loc: locOf(t) });
      }
      if (!accept(',')) break;
    }
    expect(')', 'to close the arguments');
    return list;
  }

  // --- pieces shared by statements and declarations ---

  function params() {
    const list = [];
    if (!accept('(')) return list;
    while (!is(')')) {
      const t = name('a parameter name');
      if (list.some((p) => p.name === t.value)) fail(`Parameter '${t.value}' is listed twice.`, t);
      list.push({ name: t.value, fallback: accept('=') ? expr() : null, loc: locOf(t) });
      if (!accept(',')) break;
    }
    expect(')', 'to close the parameters');
    return list;
  }

  // `dir: aim speed: 3, type: 2`. Commas are optional.
  function clauses() {
    const list = [];
    while (peek().type === 'name' && is(':', 1)) {
      const t = next();
      next();
      if (list.some((c) => c.name === t.value)) fail(`'${t.value}' is given twice.`, t);
      list.push({ name: t.value, value: expr(), loc: locOf(t) });
      accept(',');
    }
    return list;
  }

  function block(where) {
    const open = expect('{', where);
    const body = [];
    while (!is('}')) {
      if (peek().type === 'eof') fail("This '{' is never closed.", open);
      if (accept(';')) continue;
      body.push(statement());
    }
    next();
    return { body, loc: locOf(open) };
  }

  const invocation = (what) => {
    const t = name(what);
    if (!is('(')) fail(`Expected '(' after '${t.value}'. ${what[0].toUpperCase()}${what.slice(1)} is always written with parentheses: ${t.value}().`);
    return { name: t.value, args: args(), loc: locOf(t) };
  };

  const label = () => (accept('as') ? name("a variable name after 'as'").value : null);
  const every = () => (accept('every') ? expr() : null);

  // What tokens `from` to `to` look like in the source, on one line and without comments.
  const written = (from, to) => tokens.slice(from, to).map((t, i, all) => {
    const before = all[i - 1];
    const apart = before && (t.line !== before.line || t.col !== before.col + before.raw.length);
    return (apart ? ' ' : '') + t.raw;
  }).join('');
  const onSameLine = () => peek().line === tokens[pos - 1].line;

  // --- statements ---

  function chain() {
    const list = [];
    do list.push({ ...invocation('a shape or bullet'), label: label() });
    while (accept('of'));
    return list;
  }

  function fire(loc) {
    const start = pos;
    const links = peek().type === 'name' && !is(':', 1) && !is('=', 1) && !/^[-+*/]=$/.test(peek(1).value) ? chain() : [];
    const middle = pos;
    const list = clauses();
    if (list.length && (is('of') || (peek().type === 'name' && is('(', 1) && onSameLine()))) { // fire dir: up of Shell()
      const wrong = peek();
      const settings = written(middle, pos).replace(/,$/, '');
      const before = links.length ? `${written(start, middle)} of ` : '';
      accept('of');
      const late = pos;
      chain();
      fail(`Shapes and bullets go before the settings: fire ${before}${written(late, pos)} ${settings}`, wrong);
    }
    if (!is('{')) return { kind: 'fire', chain: links, clauses: list, body: null, loc };
    const end = pos;
    const body = block('');
    if (peek().type === 'name' && is(':', 1) && onSameLine()) { // fire ring(3) { ... } speed: 2
      const wrong = peek();
      const late = pos;
      clauses();
      fail(`The settings go before the block: ${written(start - 1, end)} ${written(late, pos).replace(/,$/, '')} { ... }`, wrong);
    }
    return { kind: 'fire', chain: links, clauses: list, body, loc };
  }

  function statement() {
    const t = peek();
    const loc = locOf(t);
    if (t.type === 'name') return assignment();
    if (t.type !== 'kw') fail(`Expected a statement, found ${show(t)}.`);
    next();
    switch (t.value) {
      case 'let': {
        const n = name('a variable name');
        expect('=', `after 'let ${n.value}'`);
        return { kind: 'let', name: n.value, value: expr(), loc: locOf(n) };
      }
      case 'fire':
        return fire(loc);
      case 'place':
        return { kind: 'place', clauses: clauses(), loc };
      case 'wait':
        if (accept('until')) return { kind: 'waitUntil', cond: expr(), loc };
        return { kind: 'wait', time: expr(), loc };
      case 'repeat': {
        const count = expr();
        return { kind: 'repeat', count, label: label(), every: every(), body: block("to start the 'repeat' block"), loc };
      }
      case 'loop':
        return { kind: 'repeat', count: null, label: label(), every: every(), body: block("to start the 'loop' block"), loc };
      case 'while': {
        const cond = expr();
        return { kind: 'while', cond, every: every(), body: block("to start the 'while' block"), loc };
      }
      case 'for': {
        const n = name("a variable name after 'for'").value;
        expect('in', `after 'for ${n}'`);
        const from = expr();
        const to = accept('..') ? expr() : null;
        // 'step' is only special here, so shapes can have a parameter called step.
        const step = to && peek().type === 'name' && peek().value === 'step' ? (next(), expr()) : null;
        return { kind: 'for', name: n, from, to, step, every: every(), body: block("to start the 'for' block"), loc };
      }
      case 'if': {
        const cond = expr();
        const then = block("to start the 'if' block");
        let other = null;
        if (accept('else')) other = is('if') ? { body: [statement()], loc: locOf(peek()) } : block("after 'else'");
        return { kind: 'if', cond, then, other, loc };
      }
      case 'run':
        return { kind: 'run', call: invocation('a pattern'), loc };
      case 'start':
        if (is('{')) return { kind: 'start', body: block(''), loc };
        if (['loop', 'repeat', 'while', 'for'].some((k) => is(k))) return { kind: 'start', body: { body: [statement()], loc }, loc };
        return { kind: 'start', body: { body: [{ kind: 'run', call: invocation('a pattern'), loc }], loc }, loc };
      case 'together':
        return { kind: 'together', body: block("after 'together'"), loc };
      case 'vanish':
      case 'break':
        return { kind: t.value, loc };
      case 'pattern': case 'bullet': case 'shape': case 'def':
        return fail(`'${t.value}' can only be declared at the top level. Is a '}' missing above?`, t);
      default:
        return fail(`A statement can't start with '${t.value}'.`, t);
    }
  }

  function assignment() {
    const t = next();
    const op = peek();
    if (op.type !== 'op' || !/^([-+*/]?)=$/.test(op.value)) {
      if (is('(')) fail(`To use '${t.value}(...)', put 'run', 'start' or 'fire' in front of it.`, t);
      if (is(':')) fail(`To change '${t.value}', write '${t.value} = ...'. The ':' form belongs to 'fire'.`, op);
      fail(`Expected '=' after '${t.value}', found ${show(op)}.`);
    }
    next();
    const value = expr();
    let time = null;
    let ease = null;
    if (accept('over')) {
      time = expr();
      if (accept('ease')) ease = accept('in') ? 'in' : name('an easing name').value;
      if (ease && !['in', 'out', 'inout', 'linear'].includes(ease)) {
        fail(`Unknown easing '${ease}'. Use linear, in, out or inout.`, tokens[pos - 1]);
      }
    }
    return { kind: 'assign', name: t.value, op: op.value === '=' ? null : op.value[0], value, time, ease, loc: locOf(t) };
  }

  // --- top level ---

  const decls = [];
  while (peek().type !== 'eof') {
    if (accept(';')) continue;
    const t = next();
    if (t.type !== 'kw' || !['pattern', 'bullet', 'shape', 'def', 'let'].includes(t.value)) {
      fail(`Expected 'pattern', 'bullet', 'shape', 'def' or 'let' at the top level, found ${show(t)}.`, t);
    }
    const n = name(`a name for this ${t.value}`);
    const decl = { kind: t.value, name: n.value, loc: locOf(n), params: [] };
    if (t.value === 'let') {
      expect('=', `after 'let ${n.value}'`);
      decl.value = expr();
    } else {
      decl.params = params();
      if (t.value === 'def') {
        expect('=', `before the body of '${n.value}'`);
        decl.value = expr();
      } else {
        if (t.value === 'bullet') decl.clauses = clauses();
        if (t.value === 'bullet' && !is('{')) decl.body = { body: [], loc: decl.loc };
        else decl.body = block(`to start the body of '${n.value}'`);
      }
    }
    decls.push(decl);
  }
  return decls;
}
