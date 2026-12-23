// Puts the language, the examples and the playground into one HTML file that
// opens with a double click (browsers don't load ES modules from file://).
import { readFileSync, readdirSync, writeFileSync } from 'node:fs';

const root = new URL('../', import.meta.url);
const read = (path) => readFileSync(new URL(path, root), 'utf8');

const modules = ['errors', 'lexer', 'values', 'parser', 'prelude', 'runtime', 'compiler'];
const language = modules
  .map((name) => `// --- src/${name}.js ---\n${read(`src/${name}.js`)}`)
  .join('\n')
  .replace(/^import .*;\r?\n/gm, '')
  .replace(/^export /gm, '');
const library = `const Hanabi = (() => {\n${language}\nreturn { compile, HanabiError, KEYWORDS, sin, cos };\n})();`;
new Function(library); // fails the build if two modules use the same top-level name

const examples = readdirSync(new URL('examples/', root)).sort().map((file) => {
  const title = file.replace(/^\d+-|\.hanabi$/g, '').replaceAll('-', ' ');
  return { id: file.replace('.hanabi', ''), title: title[0].toUpperCase() + title.slice(1), code: read(`examples/${file}`).replaceAll('\r\n', '\n') };
});

const parts = {
  STYLE: read('playground/style.css'),
  LANGUAGE: library,
  EXAMPLES: `const EXAMPLES = ${JSON.stringify(examples, null, 1).replaceAll('<', '\\u003c')};`,
  APP: read('playground/app.js'),
};
const html = read('playground/index.html').replace(/\/\*(STYLE|LANGUAGE|EXAMPLES|APP)\*\//g, (_, key) => parts[key]);
writeFileSync(new URL('playground.html', root), html);
console.log(`playground.html: ${Math.round(html.length / 1024)} KB, ${examples.length} examples`);
