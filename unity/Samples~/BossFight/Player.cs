using Hanabi.Unity;
using UnityEngine;

namespace BossFight
{
    /// <summary>Moves, shoots and gets hurt.</summary>
    public sealed class Player : MonoBehaviour
    {
        [SerializeField] private HanabiField field;
        [SerializeField] private Boss boss;
        [SerializeField] private Shot shot;
        [SerializeField] private SpriteRenderer picture;

        [Header("In pixels of the field, per second")]
        [SerializeField] private float speed = 240;
        [SerializeField] private float slowSpeed = 110;

        [Header("In seconds")]
        [SerializeField] private float timeBetweenShots = 0.07f;
        [SerializeField] private float safeTimeAfterHit = 2;

        [SerializeField] private int startingLives = 3;

        private const float Edge = 10; // how close the player can get to the edge of the field, in pixels

        private Vector3 start;
        private float nextShot;
        private float safeTime;

        public int Lives { get; private set; }

        private void Awake() => start = transform.position;

        public void Begin()
        {
            gameObject.SetActive(true);
            transform.position = start;
            Lives = startingLives;
            safeTime = 0;
        }

        /// <summary>Loses a life, unless it lost one just before.</summary>
        public void Hurt()
        {
            if (safeTime > 0 || Lives == 0) return;
            Lives--;
            safeTime = safeTimeAfterHit;
            transform.position = start;
            field.ClearBullets();
        }

        private void Update()
        {
            Move();
            nextShot -= Time.deltaTime;
            if (Controls.Shoot && nextShot <= 0)
            {
                nextShot = timeBetweenShots;
                foreach (var side in new[] { -0.12f, 0.12f }) Instantiate(shot, transform.position + new Vector3(side, 0.3f), Quaternion.identity).Launch(field, boss);
            }
            safeTime -= Time.deltaTime;
            picture.enabled = safeTime <= 0 || Mathf.Repeat(safeTime, 0.2f) < 0.1f;
        }

        // The field knows its own size, in pixels with y down, so the player moves in those too.
        private void Move()
        {
            var direction = Vector2.ClampMagnitude(Controls.Move, 1);
            var position = field.ToField(transform.position);
            position += new Vector2(direction.x, -direction.y) * ((Controls.Slow ? slowSpeed : speed) * Time.deltaTime);
            position.x = Mathf.Clamp(position.x, Edge, (float)field.World.Width - Edge);
            position.y = Mathf.Clamp(position.y, Edge, (float)field.World.Height - Edge);
            transform.position = field.ToWorld(position.x, position.y);
        }
    }
}
