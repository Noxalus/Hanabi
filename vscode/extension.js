const vscode = require('vscode');
const { findMistake } = require('./mistake.js');

exports.activate = (context) => {
  const problems = vscode.languages.createDiagnosticCollection('hanabi');

  const check = (document) => {
    if (document.languageId !== 'hanabi') return;
    const mistake = findMistake(document.getText());
    if (!mistake) return problems.delete(document.uri);
    const range = new vscode.Range(mistake.line, mistake.start, mistake.line, mistake.end);
    const problem = new vscode.Diagnostic(range, mistake.message);
    problem.source = 'Hanabi';
    problems.set(document.uri, [problem]);
  };

  context.subscriptions.push(
    problems,
    vscode.workspace.onDidOpenTextDocument(check),
    vscode.workspace.onDidChangeTextDocument((event) => check(event.document)),
    vscode.workspace.onDidCloseTextDocument((document) => problems.delete(document.uri)),
  );
  vscode.workspace.textDocuments.forEach(check);
};
