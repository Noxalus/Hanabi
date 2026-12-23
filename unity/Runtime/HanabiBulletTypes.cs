using System;
using System.Collections.Generic;
using UnityEngine;

namespace Hanabi.Unity
{
    /// <summary>What one bullet type looks like, and how easily it hits.</summary>
    [Serializable]
    public sealed class HanabiBulletType
    {
        [Tooltip("Drawn pointing up. For a laser, it is stretched along its length.")]
        public Sprite sprite;

        public Color color = Color.white;

        [Tooltip("Scale of the picture. It doesn't change the hitbox.")]
        public float scale = 1;

        [Tooltip("Radius of the hitbox, in pixels of the field.")]
        public float hitRadius = 4;

        [Tooltip("Turn the picture towards where the bullet goes.")]
        public bool facesDirection = true;
    }

    /// <summary>What the numbers in `type: 3` mean in this game.</summary>
    [CreateAssetMenu(menuName = "Hanabi/Bullet Types", fileName = "Bullet Types")]
    public sealed class HanabiBulletTypes : ScriptableObject
    {
        [Tooltip("The first one is type 1. Types that share a texture are drawn faster, and later textures are drawn on top.")]
        public List<HanabiBulletType> types = new List<HanabiBulletType> { new HanabiBulletType() };

        /// <summary>The bullet type with this number, or null if there is none.</summary>
        public HanabiBulletType Find(int type) => type >= 1 && type <= types.Count ? types[type - 1] : null;
    }
}
