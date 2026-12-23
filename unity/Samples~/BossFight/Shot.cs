using Hanabi.Unity;
using UnityEngine;

namespace BossFight
{
    /// <summary>What the player shoots. It flies up until it hits the boss or leaves the field.</summary>
    public sealed class Shot : MonoBehaviour
    {
        [Tooltip("In units of the scene, per second.")]
        [SerializeField] private float speed = 15;
        [SerializeField] private int damage = 1;

        private HanabiField field;
        private Boss boss;

        public void Launch(HanabiField field, Boss boss)
        {
            this.field = field;
            this.boss = boss;
        }

        private void Update()
        {
            transform.position += Vector3.up * (speed * Time.deltaTime);
            if (boss.IsAt(transform.position))
            {
                boss.Damage(damage);
                Destroy(gameObject);
            }
            else if (field.ToField(transform.position).y < 0)
            {
                Destroy(gameObject);
            }
        }
    }
}
