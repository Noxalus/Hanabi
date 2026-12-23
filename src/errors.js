// Every error the language reports, at compile time or while a pattern runs.
export class HanabiError extends Error {
  constructor(message, loc) {
    super(message);
    this.name = 'HanabiError';
    this.loc = loc ?? null;
  }

  // "3:7: message", followed by the source line and a caret.
  format(source) {
    if (!this.loc) return this.message;
    const { line, col } = this.loc;
    const text = source.split(/\r?\n/)[line - 1] ?? '';
    const pad = text.slice(0, col - 1).replace(/[^\t]/g, ' ');
    return `${line}:${col}: ${this.message}\n  ${text}\n  ${pad}^`;
  }
}

// Number of typing slips between two words. Swapping two neighbouring letters counts as one.
function editDistance(a, b) {
  const d = Array.from({ length: a.length + 1 }, (_, i) => [i]);
  for (let j = 1; j <= b.length; j++) d[0][j] = j;
  for (let i = 1; i <= a.length; i++) {
    for (let j = 1; j <= b.length; j++) {
      d[i][j] = Math.min(d[i - 1][j] + 1, d[i][j - 1] + 1, d[i - 1][j - 1] + (a[i - 1] === b[j - 1] ? 0 : 1));
      if (i > 1 && j > 1 && a[i - 1] === b[j - 2] && a[i - 2] === b[j - 1]) d[i][j] = Math.min(d[i][j], d[i - 2][j - 2] + 1);
    }
  }
  return d[a.length][b.length];
}

// " Did you mean 'x'?" when a known name is close enough, otherwise "".
export function suggest(name, candidates) {
  let best = null;
  let bestDistance = Math.max(1, Math.floor(name.length / 3)) + 1;
  for (const c of candidates) {
    const d = editDistance(name.toLowerCase(), c.toLowerCase());
    if (d < bestDistance) [best, bestDistance] = [c, d];
  }
  return best ? ` Did you mean '${best}'?` : '';
}
