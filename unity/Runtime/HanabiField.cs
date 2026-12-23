using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Hanabi.Unity
{
    /// <summary>
    /// The area that bullets fly in, centred on this object. It runs the patterns 60 times per second, draws the
    /// bullets and checks if they hit the player.
    /// </summary>
    [AddComponentMenu("Hanabi/Hanabi Field")]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    [DefaultExecutionOrder(100)] // after the player and the enemies have moved
    public sealed class HanabiField : MonoBehaviour
    {
        private const int StepsPerSecond = 60;
        private const int MaxStepsPerFrame = 4; // slows the game down rather than freezing it

        [Serializable]
        public sealed class HitEvent : UnityEvent<Bullet> { }

        [Header("Field")]
        [Tooltip("In pixels, the unit of the scripts.")]
        [SerializeField] private Vector2 size = new Vector2(384, 448);

        [Tooltip("How many pixels of the field make one unit of the scene.")]
        [SerializeField, Min(0.01f)] private float pixelsPerUnit = 50;

        [Tooltip("What scripts read as 'difficulty'.")]
        [SerializeField] private float difficulty = 1;

        [Tooltip("The same seed gives the same bullets, if the player moves the same way. 0: different every time.")]
        [SerializeField, Min(0)] private int seed;

        [SerializeField, Min(1)] private int maxBullets = 10000;

        [Header("Player")]
        [SerializeField] private Transform player;

        [Tooltip("Radius of the player's hitbox, in pixels of the field.")]
        [SerializeField, Min(0)] private float playerRadius = 2.5f;

        [SerializeField] private bool removeBulletThatHits = true;

        [Tooltip("Called when a bullet touches the player.")]
        [SerializeField] private HitEvent playerHit = new HitEvent();

        [Header("Look")]
        [Tooltip("Empty: a coloured disc for each type.")]
        [SerializeField] private HanabiBulletTypes bulletTypes;

        [Tooltip("Empty: the default sprite material. Use another one for effects such as glowing bullets.")]
        [SerializeField] private Material material;

        [SerializeField] private string sortingLayer = "Default";
        [SerializeField] private int sortingOrder;

        private readonly List<HanabiEmitter> emitters = new List<HanabiEmitter>();
        private World world;
        private BulletMesh mesh;
        private float time; // in steps

        /// <summary>The field that emitters use when they don't name one.</summary>
        public static HanabiField Active { get; private set; }

        /// <summary>The simulation behind this field.</summary>
        public World World => world ??= CreateWorld();

        /// <summary>What bullets aim at.</summary>
        public Transform Player
        {
            get => player;
            set => player = value;
        }

        /// <summary>Called when a bullet touches the player.</summary>
        public HitEvent PlayerHit => playerHit;

        /// <summary>What scripts read as `difficulty`. It can change at any time.</summary>
        public float Difficulty
        {
            get => difficulty;
            set
            {
                difficulty = value;
                World.Difficulty = value;
            }
        }

        /// <summary>From a position in the scene to one in the field: pixels, from its top left, with y down.</summary>
        public Vector2 ToField(Vector3 position)
        {
            var local = transform.InverseTransformPoint(position) * pixelsPerUnit;
            return new Vector2(local.x + size.x / 2, size.y / 2 - local.y);
        }

        /// <summary>From a position in the field to one in the scene.</summary>
        public Vector3 ToWorld(double x, double y) =>
            transform.TransformPoint(new Vector3((float)x - size.x / 2, size.y / 2 - (float)y) / pixelsPerUnit);

        /// <summary>
        /// Plays a pattern at a position of the scene, without a <see cref="HanabiEmitter"/>.
        /// Without a name, it plays main, or the last pattern.
        /// </summary>
        public Emitter Play(HanabiProgram program, string pattern, Vector3 position)
        {
            var at = ToField(position);
            return World.Play(program, string.IsNullOrEmpty(pattern) ? null : pattern, at.x, at.y);
        }

        /// <summary>Removes every bullet, for a bomb or the end of a phase. Patterns keep playing.</summary>
        public void ClearBullets() => World.ClearBullets();

        /// <summary>Removes every bullet and plays all patterns from their beginning.</summary>
        public void Restart() => Restart(null);

        private void Restart(HanabiProgram except)
        {
            world = null;
            time = 0;
            var playing = emitters.ToArray();
            emitters.Clear();
            foreach (var e in playing) e.OnFieldReset(except == null || !e.Plays(except));
        }

        internal void Add(HanabiEmitter emitter) => emitters.Add(emitter);
        internal void Remove(HanabiEmitter emitter) => emitters.Remove(emitter);

        private World CreateWorld() => new World(new WorldOptions
        {
            Width = size.x,
            Height = size.y,
            Difficulty = difficulty,
            Seed = seed == 0 ? unchecked((uint)Environment.TickCount) : (uint)seed,
            MaxBullets = maxBullets,
            HitRadius = HitRadius,
        });

        private double HitRadius(int type)
        {
            var known = bulletTypes != null ? bulletTypes.Find(type) : null;
            return known != null ? known.hitRadius : 4;
        }

        private void OnEnable()
        {
            if (Active == null) Active = this;
        }

        private void OnDisable()
        {
            if (Active == this) Active = null;
        }

        private void Start()
        {
            mesh = new BulletMesh(bulletTypes, material, pixelsPerUnit);
            mesh.Bounds = new Bounds(Vector3.zero, new Vector3(size.x + 256, size.y + 256, 1) / pixelsPerUnit);
            GetComponent<MeshFilter>().sharedMesh = mesh.Mesh;
            var meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterials = mesh.Materials;
            meshRenderer.sortingLayerName = sortingLayer;
            meshRenderer.sortingOrder = sortingOrder;
            meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        private void OnDestroy() => mesh?.Dispose();

        private void Update()
        {
            var steps = Time.deltaTime * StepsPerSecond;
            // On a 60 Hz screen, small differences between frames would make some of them play 0 or 2 steps.
            var whole = Mathf.Round(steps);
            if (whole > 0 && Mathf.Abs(steps - whole) < 0.02f) steps = whole;
            time = Mathf.Min(time + steps, MaxStepsPerFrame);
            while (time >= 1)
            {
                time--;
                if (!Step()) break;
            }
            mesh.Draw(World.Bullets, size);
        }

        private bool Step()
        {
            if (player != null)
            {
                var position = ToField(player.position);
                World.PlayerX = position.x;
                World.PlayerY = position.y;
            }
            foreach (var e in emitters) e.BeforeStep();
            try
            {
                World.Step();
            }
            catch (HanabiException e)
            {
                // A world can't go on after a failure. The other patterns start again, and this one does when its file is fixed.
                Debug.LogError($"A Hanabi script failed. {e.Format(e.Program.Source)}", this);
                Restart(e.Program);
                return false;
            }
            // Backwards, because an emitter that is finished leaves the list. Its event could remove others too.
            for (var i = emitters.Count - 1; i >= 0; i--)
            {
                if (i < emitters.Count) emitters[i].AfterStep();
            }
            CheckHit();
            return true;
        }

        private void CheckHit()
        {
            if (player == null) return;
            var hit = World.HitTest(World.PlayerX, World.PlayerY, playerRadius);
            if (hit == null) return;
            if (removeBulletThatHits) hit.Remove();
            playerHit.Invoke(hit);
        }

        private void OnValidate()
        {
            if (world != null) world.Difficulty = difficulty;
        }

        private void OnDrawGizmos()
        {
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = new Color(1, 0.6f, 0.2f);
            Gizmos.DrawWireCube(Vector3.zero, size / pixelsPerUnit);
        }
    }
}
