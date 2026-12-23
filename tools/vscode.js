// Gives the VS Code extension its own copy of the language.
import { copyFileSync, writeFileSync } from 'node:fs';
import { bundle } from './bundle.js';

const to = (path) => new URL(`../vscode/${path}`, import.meta.url);
writeFileSync(to('hanabi.js'), `// Generated from src by tools/vscode.js.\n${bundle()}\nmodule.exports = Hanabi;\n`);
copyFileSync(new URL('../LICENSE', import.meta.url), to('LICENSE'));
