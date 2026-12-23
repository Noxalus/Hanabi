# Hanabi for Godot

Plays `.hanabi` bullet patterns in Godot 4, with its **.NET edition**. Tested with Godot 4.8. Godot can't export C# games to the web.

## See it work

This folder is a Godot project with a demo.

1. Run `dotnet build` in this folder. Do this before opening the project: Godot needs the compiled addon to import `.hanabi` files.
2. Open the folder in Godot and press Play. The player follows the mouse, and a click goes to the next pattern.

## Start from a small game

Open `boss_fight/boss_fight.tscn` and press F6. You move with the arrow keys, shoot with Space and slow down with Shift. The boss has three phases: `boss.hanabi` says what each one does, and the **Boss** node says in which order they come and how much health they have. The number that the script reads as `difficulty` is on the **Field** node.

The boss inherits from `HanabiEmitter`, and everything else is in the four short C# files next to the scene.

## Use it in a game

1. Copy `addons/hanabi` into the `addons` folder of your project, and build the project.
2. Turn on **Hanabi** in **Project > Project Settings > Plugins**, and reload the project. `.hanabi` files are now imported, and their mistakes appear in the output panel.
3. Add a **HanabiField** node, the area that bullets fly in. Its top left corner is at the node. Give it your player.
4. Add a **HanabiEmitter** node to an enemy, and choose its **Pattern File**. Saving the file while the game plays from the editor restarts it.
5. Add a **HanabiBulletType** to the **Bullet Types** of the field for `type: 1`, then one for `type: 2` and so on. They decide what bullets look like, and how big their hitboxes are. A type without one is a coloured disc.

From code:

```csharp
using HanabiGodot;

field.PlayerHit += bulletType => LoseLife();
field.Difficulty = 2;
field.ClearBullets(); // a bomb

boss.Play(file, "Storm"); // the next phase
boss.Finished += NextPhase;
```

`field.World` is the simulation itself, for everything else. GDScript can use the nodes, their signals and their methods, but not `field.World`.
