using Godot;

namespace HanabiGodot
{
    /// <summary>What one bullet type looks like, and how easily it hits.</summary>
    [Tool, GlobalClass]
    public partial class HanabiBulletType : Resource
    {
        /// <summary>Drawn pointing up. For a laser, it is stretched along its length.</summary>
        [Export] public Texture2D Texture { get; set; }

        [Export] public Color Color { get; set; } = Colors.White;

        /// <summary>Scale of the picture. It doesn't change the hitbox.</summary>
        [Export] public float Scale { get; set; } = 1;

        /// <summary>Radius of the hitbox, in pixels of the field.</summary>
        [Export] public float HitRadius { get; set; } = 4;

        /// <summary>Turn the picture towards where the bullet goes.</summary>
        [Export] public bool FacesDirection { get; set; } = true;
    }
}
