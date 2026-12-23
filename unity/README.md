# Hanabi for Unity

Plays `.hanabi` bullet patterns in Unity 6.

## Install

In Unity, open **Window > Package Manager**, choose **+ > Install package from disk**, and pick `unity/package.json` in your copy of this repository.

## See it work

1. In the Package Manager, select Hanabi, open **Samples**, and import **Demo**.
2. Make a new 2D scene with an empty object, and add the **Hanabi Demo** component to it. It finds the example scripts by itself.
3. Press Play. The player follows the mouse, and a click goes to the next pattern.

## Start from a small game

Import the **Boss Fight** sample and open its `Boss Fight` scene. You move with the arrow keys, shoot with Space and slow down with Shift. The boss has three phases: `boss.hanabi` says what each one does, and the **Boss** component says in which order they come and how much health they have. The number that the script reads as `difficulty` is on the **Bullet Field**.

## Use it in a game

1. **Assets > Create > Hanabi > Script** makes a `.hanabi` file. Its mistakes appear in the console when you save it.
2. **GameObject > Hanabi > Bullet Field** adds the area that bullets fly in. Give it your player.
3. **GameObject > Hanabi > Emitter** plays a script from an enemy. Saving the script while the game plays restarts it.
4. **Assets > Create > Hanabi > Bullet Types** decides what `type: 1`, `type: 2` and so on look like, and how big their hitboxes are. Give it to the field. Without it, each type is a coloured disc.

The field is measured in pixels, as in the scripts. **Pixels Per Unit** sets how big it is in the scene. Moving the field moves everything in it.

From code:

```csharp
field.PlayerHit.AddListener(bullet => LoseLife());
field.Difficulty = 2;
field.ClearBullets(); // a bomb

boss.Play(script, "Storm"); // the next phase
boss.Finished.AddListener(NextPhase);
```

`field.World` is the simulation itself, for everything else.
