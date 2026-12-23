import { HanabiError } from './errors.js';

export const KEYWORDS = new Set([
  'pattern', 'bullet', 'shape', 'def', 'let',
  'fire', 'of', 'as', 'place', 'wait', 'until', 'repeat', 'loop', 'every', 'while', 'for', 'in',
  'if', 'else', 'run', 'start', 'together', 'vanish', 'break', 'over', 'ease',
  'and', 'or', 'not', 'true', 'false',
]);

const OPERATORS = [
  '..', '==', '!=', '<=', '>=', '+=', '-=', '*=', '/=',
  '+', '-', '*', '/', '%', '~', '<', '>', '=', '?', ':', ',', ';', '.', '(', ')', '[', ']', '{', '}',
];

// Frames per second. "1.5s" in source is this many frames times 1.5.
export const FPS = 60;

// Tokens: { type: 'num' | 'name' | 'kw' | 'op' | 'eof', value, raw, line, col }. `raw` is the text as written.
// `origin` tags tokens that come from the built-in prelude.
export function tokenize(source, origin) {
  const tokens = [];
  let i = 0;
  let line = 1;
  let lineStart = 0;
  const match = (re) => {
    re.lastIndex = i;
    return re.exec(source)?.[0];
  };
  while (i < source.length) {
    const ch = source[i];
    if (ch === '\n') {
      i++;
      line++;
      lineStart = i;
      continue;
    }
    if (/\s/.test(ch) || ch === '\uFEFF') {
      i++;
      continue;
    }
    if (source.startsWith('//', i)) {
      while (i < source.length && source[i] !== '\n') i++;
      continue;
    }
    const loc = { line, col: i - lineStart + 1, origin };
    const push = (type, value, length) => {
      tokens.push({ type, value, raw: source.slice(i, i + length), ...loc });
      i += length;
    };
    let text;
    if ((text = match(/(\d+(\.\d+)?|\.\d+)/y))) {
      const rest = source.slice(i + text.length);
      if (/^s(?!\w)/.test(rest)) push('num', Number(text) * FPS, text.length + 1);
      else if (/^[A-Za-z_]/.test(rest)) {
        const word = text + /^\w+/.exec(rest)[0];
        throw new HanabiError(`'${word}' is not a number. The only unit is 's' for seconds, as in 1.5s.`, loc);
      } else push('num', Number(text), text.length);
    } else if ((text = match(/[A-Za-z_]\w*/y))) {
      push(KEYWORDS.has(text) ? 'kw' : 'name', text, text.length);
    } else {
      const op = OPERATORS.find((o) => source.startsWith(o, i));
      if (!op) throw new HanabiError(`Unexpected character '${ch}'.`, loc);
      push('op', op, op.length);
    }
  }
  tokens.push({ type: 'eof', value: 'end of file', line, col: i - lineStart + 1, origin });
  return tokens;
}
