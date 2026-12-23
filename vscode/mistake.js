const { HanabiError, compile } = require('./hanabi.js');

// The first mistake in a script, or null: { message, line, start, end }, all counted from 0.
// The language only reports where a mistake starts, so this finds the word to underline.
exports.findMistake = (source) => {
  try {
    compile(source);
    return null;
  } catch (e) {
    if (!(e instanceof HanabiError)) throw e;
    const lines = source.split('\n').map((text) => text.trimEnd());
    let line = e.loc.line - 1;
    let start = e.loc.col - 1;
    if (start >= lines[line].length) { // at the end of the file, so underline the last thing written
      while (line > 0 && !lines[line]) line--;
      start = Math.max(0, lines[line].search(/(\w+|\S)$/));
    }
    const word = /^(\d+(\.\d+)?\w*|\w+|\.\.|[-+*/=!<>]=|.)/.exec(lines[line].slice(start))?.[0] ?? '';
    return { message: e.message, line, start, end: start + word.length };
  }
};
