// Records what the JavaScript version does, in dotnet/Hanabi.Tests/reference.json, so that the C# version
// can be checked against it. `npm run record` after a change to the language; `npm test` tells when it is needed.
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { HanabiError, compile } from '../src/index.js';

const root = new URL('../', import.meta.url);
const read = (path) => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n');
export const REFERENCE = new URL('dotnet/Hanabi.Tests/reference.json', root);

const round = (n) => Number(n.toFixed(6)) + 0;
const state = (e) => [e.x, e.y, e.dir, e.speed, e.type, e.size, e.length, e.armed ? 1 : 0].map(round);

// Plays a script and describes some of its frames, with at most 12 bullets of each.
// The player zigzags, in a way that is easy to repeat elsewhere.
function record({ name, source, frames, every, ...options }) {
  const world = compile(source).start(options);
  const samples = [];
  while (world.frame < frames) {
    world.player.x = 92 + ((world.frame * 3) % 200);
    world.player.y = 380 - (world.frame % 50);
    world.step();
    if (world.frame % every) continue;
    const { length } = world.bullets;
    const bullets = [];
    for (let i = 0; i < Math.min(12, length); i++) bullets.push(state(world.bullets[Math.floor(i * length / Math.min(12, length))]));
    samples.push({ frame: world.frame, count: length, boss: state(world.boss), bullets });
  }
  return { name, source, frames, ...options, samples };
}

function recordError(source) {
  try {
    const world = compile(source).start();
    for (let i = 0; i < 5; i++) world.step();
  } catch (e) {
    if (e instanceof HanabiError) return { source, message: e.message, line: e.loc?.line ?? 0, column: e.loc?.col ?? 0 };
    throw e;
  }
  throw new Error(`This script should fail: ${source}`);
}

export function recordAll() {
  const plays = [];
  for (const file of readdirSync(new URL('examples', root)).sort()) {
    for (const [difficulty, seed] of [[0, 1], [1.5, 42], [3, 4000000000]]) {
      plays.push(record({ name: `${file} at difficulty ${difficulty}`, source: read(`examples/${file}`), difficulty, seed, frames: 900, every: 90 }));
    }
  }
  const cases = JSON.parse(read('test/cases.json'));
  for (const body of cases.play) {
    const source = /pattern (main|first)\b/.test(body) ? body : `pattern main { ${body} }`;
    plays.push(record({ name: body, source, difficulty: 1, seed: 7, frames: 30, every: 5 }));
  }
  return `${JSON.stringify({ plays, errors: cases.fail.map(recordError) })
    .replaceAll('{"name"', '\n{"name"').replaceAll('{"frame"', '\n  {"frame"').replaceAll('{"source"', '\n{"source"')}\n`;
}

if (process.argv[1] === fileURLToPath(import.meta.url)) writeFileSync(REFERENCE, recordAll());
