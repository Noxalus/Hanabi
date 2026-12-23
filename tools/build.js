// Puts the language, the examples and the playground into one HTML file that
// opens with a double click (browsers don't load ES modules from file://).
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { bundle } from './bundle.js';

const root = new URL('../', import.meta.url);
const read = (path) => readFileSync(new URL(path, root), 'utf8');

const examples = readdirSync(new URL('examples/', root)).sort().map((file) => {
  const title = file.replace(/^\d+-|\.hanabi$/g, '').replaceAll('-', ' ');
  return { id: file.replace('.hanabi', ''), title: title[0].toUpperCase() + title.slice(1), code: read(`examples/${file}`).replaceAll('\r\n', '\n') };
});

const parts = {
  STYLE: read('playground/style.css'),
  LANGUAGE: bundle(),
  EXAMPLES: `const EXAMPLES = ${JSON.stringify(examples, null, 1).replaceAll('<', '\\u003c')};`,
  APP: read('playground/app.js'),
};
const html = read('playground/index.html').replace(/\/\*(STYLE|LANGUAGE|EXAMPLES|APP)\*\//g, (_, key) => parts[key]);
writeFileSync(new URL('playground.html', root), html);
console.log(`playground.html: ${Math.round(html.length / 1024)} KB, ${examples.length} examples`);
