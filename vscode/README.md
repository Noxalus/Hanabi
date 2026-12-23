# Hanabi for VS Code

Colours `.hanabi` files and underlines mistakes as you type, with the same messages as the game engines and the [playground](https://noxalus.github.io/Hanabi/).

## Install

1. Download [hanabi.vsix](https://noxalus.github.io/Hanabi/hanabi.vsix).
2. In VS Code, open the Extensions view (`Ctrl+Shift+X`), click the `…` menu at its top and choose **Install from VSIX…**.
3. Pick the file, then open any `.hanabi` file.

It doesn't update itself. To get a newer version, do the same again.

## What it checks

Everything that is checked before a pattern plays: spelling, names, arguments, and loops that never wait. It shows one mistake at a time, so fixing one can reveal the next.

A few mistakes only show when a pattern plays, such as adding a number to a list. Try the pattern in the playground or your game to find those.

## Working on it

The extension uses the language's own compiler, from `src`. In the root folder of the repository, `npm run vsix` builds `vscode/hanabi.vsix`.
