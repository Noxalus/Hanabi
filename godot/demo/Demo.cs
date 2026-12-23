using Godot;
using HanabiGodot;

// A boss that plays every example. The player follows the mouse. Click for the next pattern.
public partial class Demo : Node2D
{
    [Export] private Godot.Collections.Array<HanabiScript> files = new();
    [Export] private HanabiField field;
    [Export] private HanabiEmitter boss;
    [Export] private Node2D player;
    [Export] private Label label;

    private Vector2 bossStart;
    private int current;
    private int hits;

    public override void _Ready()
    {
        bossStart = boss.Position;
        field.PlayerHit += _ => hits++;
        boss.Play(files[0]);
    }

    public override void _PhysicsProcess(double delta)
    {
        player.Position = GetGlobalMousePosition();
        label.Text = $"{files[current].ResourcePath.GetFile()}\n{field.BulletCount} bullets, hit {hits} times\nClick for the next pattern";
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) PlayNext();
    }

    private void PlayNext()
    {
        current = (current + 1) % files.Count;
        field.ClearBullets();
        boss.Position = bossStart;
        boss.Play(files[current]);
    }
}
