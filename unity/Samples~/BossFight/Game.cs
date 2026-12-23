using Hanabi.Unity;
using UnityEngine;

namespace BossFight
{
    /// <summary>The rules: when the fight starts, who won, and what the screen says about it.</summary>
    public sealed class Game : MonoBehaviour
    {
        [SerializeField] private HanabiField field;
        [SerializeField] private Player player;
        [SerializeField] private Boss boss;

        [Header("Screen")]
        [SerializeField] private Transform healthBar;
        [SerializeField] private TextMesh phase;
        [SerializeField] private TextMesh lives;
        [SerializeField] private TextMesh message;

        private bool playing;

        private void Start()
        {
            field.PlayerHit.AddListener(_ => player.Hurt());
            Begin();
        }

        private void Begin()
        {
            field.ClearBullets();
            player.Begin();
            boss.Begin();
            message.text = "";
            playing = true;
        }

        private void Update()
        {
            if (playing && boss.IsDefeated) End("You win!");
            else if (playing && player.Lives == 0) End("Game over");
            else if (!playing && Controls.Restart) Begin();

            healthBar.localScale = new Vector3(boss.Health, 1, 1);
            phase.text = boss.PhaseName;
            lives.text = $"Lives {player.Lives}";
        }

        private void End(string result)
        {
            playing = false;
            boss.gameObject.SetActive(false);
            player.gameObject.SetActive(false);
            field.ClearBullets();
            message.text = $"{result}\nPress Enter to play again";
        }
    }
}
