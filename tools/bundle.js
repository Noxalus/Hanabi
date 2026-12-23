// Joins the modules of the language into one script that defines `Hanabi`.
import { readFileSync } from 'node:fs';

const modules = ['errors', 'lexer', 'values', 'parser', 'prelude', 'runtime', 'compiler'];

export function bundle() {
  const language = modules
    .map((name) => `// --- src/${name}.js ---\n${readFileSync(new URL(`../src/${name}.js`, import.meta.url), 'utf8')}`)
    .join('\n')
    .replace(/^import .*;\r?\n/gm, '')
    .replace(/^export /gm, '');
  const library = `const Hanabi = (() => {\n${language}\nreturn { compile, HanabiError, KEYWORDS, sin, cos };\n})();`;
  new Function(library); // fails the build if two modules use the same top-level name
  return library;
}
