using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>Plays the sounds in Assets/Resources/Sounds for what happened in one game step.</summary>
    public sealed class GameSounds : MonoBehaviour
    {
        private AudioSource source;
        private AudioClip shot, destroyed, hit, gameOver;

        private void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            shot = Load("shot");
            destroyed = Load("enemy-destroyed");
            hit = Load("ship-hit");
            gameOver = Load("game-over");
        }

        private static AudioClip Load(string name)
        {
            var clip = Resources.Load<AudioClip>("Sounds/" + name);
            if (clip == null) Debug.LogWarning("Missing sound: Assets/Resources/Sounds/" + name);
            return clip;
        }

        public void Play(StepResult result)
        {
            if (result.BulletsFired > 0 && shot != null) source.PlayOneShot(shot, 0.5f);
            if (result.EnemiesKilled > 0) source.PlayOneShot(destroyed);
            if (result.ShipHit) source.PlayOneShot(hit);
            if (result.GameOver) source.PlayOneShot(gameOver);
        }
    }
}
