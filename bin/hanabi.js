#!/usr/bin/env node
import { readFileSync } from 'node:fs';
import { parseArgs } from 'node:util';
import { HanabiError, compile } from '../src/index.js';

const USAGE = `Usage:
  hanabi check <file>     report errors without playing the pattern
  hanabi stats <file>     play it without a screen and summarise it
  hanabi trace <file>     print every bullet of every frame, as one JSON line per frame

Options for stats and trace:
  --frames <n>      how long to play (default 600, which is 10 seconds)
  --difficulty <n>  the number that patterns read as 'difficulty' (default 1)
  --seed <n>        random seed (default 1)
  --pattern <name>  which pattern to play (default main, or the last one)`;

function main() {
  const { values, positionals: [command, file] } = parseArgs({
    allowPositionals: true,
    options: {
      frames: { type: 'string', default: '600' },
      difficulty: { type: 'string', default: '1' },
      seed: { type: 'string', default: '1' },
      pattern: { type: 'string' },
    },
  });
  if (!['check', 'stats', 'trace'].includes(command) || !file) {
    console.error(USAGE);
    return 2;
  }
  const options = { pattern: values.pattern };
  for (const key of ['frames', 'seed']) {
    options[key] = Number(values[key]);
    if (!Number.isInteger(options[key]) || options[key] < 0) throw new Error(`--${key} needs a whole number, got '${values[key]}'`);
  }
  options.difficulty = Number(values.difficulty);
  if (!values.difficulty.trim() || !Number.isFinite(options.difficulty)) throw new Error(`--difficulty needs a number, got '${values.difficulty}'`);

  const source = readFileSync(file, 'utf8');
  try {
    const program = compile(source);
    if (command === 'check') {
      console.log(`${file}: ok (${program.patterns.join(', ')})`);
      return 0;
    }
    const world = program.start(options);
    let peak = 0;
    while (world.frame < options.frames && !world.finished) {
      world.step();
      peak = Math.max(peak, world.bullets.length);
      if (command === 'trace') {
        const round = (n) => Math.round(n * 1000) / 1000;
        const bullets = world.bullets.map((b) => ({ x: round(b.x), y: round(b.y), dir: round(b.dir), type: b.type, size: round(b.size), length: round(b.length), armed: b.armed }));
        console.log(JSON.stringify({ frame: world.frame, bullets }));
      }
    }
    if (command === 'stats') {
      console.log(`frames ${world.frame}, bullets now ${world.bullets.length}, most at once ${peak}, dropped ${world.dropped}${world.finished ? ', finished' : ''}`);
    }
    return 0;
  } catch (e) {
    if (!(e instanceof HanabiError)) throw e;
    console.error(`${file}:${e.format(source)}`);
    return 1;
  }
}

try {
  process.exitCode = main();
} catch (e) {
  console.error(e.message);
  process.exitCode = 2;
}
