using System;
using Hanabi.Unity;
using UnityEngine;

namespace BossFight
{
    /// <summary>Health and phases. What each phase does is written in boss.hanabi.</summary>
    [RequireComponent(typeof(HanabiEmitter))]
    public sealed class Boss : MonoBehaviour
    {
        [Serializable]
        private struct Phase
        {
            [Tooltip("The name of a pattern in the script.")]
            public string pattern;
            public int health;
        }

        [SerializeField] private HanabiField field;
        [SerializeField] private HanabiScript script;
        [SerializeField] private Phase[] phases;

        [Tooltip("In units of the scene.")]
        [SerializeField] private float hitRadius = 0.45f;

        private Vector3 start;
        private int current;
        private int health;

        public bool IsDefeated => current == phases.Length;
        public string PhaseName => IsDefeated ? "" : phases[current].pattern;

        /// <summary>What is left of this phase, from 1 to 0.</summary>
        public float Health => IsDefeated ? 0 : (float)health / phases[current].health;

        private void Awake() => start = transform.position;

        public void Begin()
        {
            gameObject.SetActive(true);
            transform.position = start;
            StartPhase(0);
        }

        /// <summary>Whether something at this position touches the boss.</summary>
        public bool IsAt(Vector2 position) => isActiveAndEnabled && Vector2.Distance(position, transform.position) < hitRadius;

        public void Damage(int amount)
        {
            if (IsDefeated) return;
            health -= amount;
            if (health > 0) return;
            field.ClearBullets();
            StartPhase(current + 1);
        }

        private void StartPhase(int index)
        {
            current = index;
            var emitter = GetComponent<HanabiEmitter>();
            if (IsDefeated)
            {
                emitter.Stop();
                return;
            }
            health = phases[current].health;
            emitter.Play(script, phases[current].pattern);
        }
    }
}
