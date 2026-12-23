import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { test } from 'node:test';
import { KEYWORDS } from '../src/lexer.js';
import { PROPS } from '../src/runtime.js';
import '../tools/vscode.js'; // writes vscode/hanabi.js

const { findMistake } = createRequire(import.meta.url)('../vscode/mistake.js');

const underlined = (source) => {
  const { line, start, end } = findMistake(source);
  return source.split('\n')[line].slice(start, end);
};

test('the extension underlines the word where the mistake is', () => {
  assert.equal(findMistake('pattern main { fire ring(8) }'), null);
  assert.deepEqual(findMistake('pattern main {\r\n  fire rng(8)\r\n}'), { message: "There is no shape or bullet called 'rng'. Did you mean 'ring'?", line: 1, start: 7, end: 10 });
  assert.equal(underlined('pattern main { wait 1.5m }'), '1.5m');
  assert.equal(underlined('pattern main { wait @ }'), '@');
  assert.equal(underlined('pattern main { let a == 5 }'), '==');
});

test('the extension underlines the last word when the file ends too early', () => {
  assert.equal(underlined('pattern main { }\npattern\n\n'), 'pattern');
  assert.equal(underlined('pattern main { }\nlet a = 5 *'), '*');
  assert.equal(findMistake('').line, 0);
  assert.equal(findMistake('\n\n// nothing yet\n').line, 0);
});

test('the extension colours every keyword and property', () => {
  const words = new Set(readFileSync('vscode/grammar.json', 'utf8').replaceAll('\\\\b', ' ').match(/\w+/g));
  assert.deepEqual([...KEYWORDS, ...Object.keys(PROPS)].filter((word) => !words.has(word)), []);
});
