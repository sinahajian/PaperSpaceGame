using System;

namespace SpaceGame.Core
{
    /// <summary>All numbers of the game in one place. World units; the play area is centered on (0, 0), Y up.</summary>
    public sealed class GameSettings
    {
        public float AreaWidth = 9f;
        public float AreaHeight = 16f;

        public float ShipSpeed = 6f;
        public float ShipRadius = 0.6f;
        public float FireInterval = 0.25f;

        public float BulletSpeed = 14f;
        public float BulletRadius = 0.15f;

        /// <summary>Hit radius of every enemy type (one entry per enemy drawing).</summary>
        public float[] EnemyRadii = { 0.5f };
        public float EnemyStartSpeed = 2.5f;
        public float EnemyMaxSpeed = 6f;
        public float SpawnIntervalStart = 1.4f;
        public float SpawnIntervalMin = 0.45f;
        /// <summary>Seconds until spawning and speed reach their hardest setting.</summary>
        public float DifficultyRampSeconds = 90f;

        public int Lives = 3;
        public int ScorePerEnemy = 10;
        /// <summary>After a hit the ship cannot be hit again for this long.</summary>
        public float InvulnerableSeconds = 1.5f;

        public void Validate()
        {
            Positive(AreaWidth, nameof(AreaWidth)); Positive(AreaHeight, nameof(AreaHeight));
            Positive(ShipSpeed, nameof(ShipSpeed)); Positive(ShipRadius, nameof(ShipRadius));
            Positive(FireInterval, nameof(FireInterval)); Positive(BulletSpeed, nameof(BulletSpeed));
            Positive(BulletRadius, nameof(BulletRadius)); Positive(EnemyStartSpeed, nameof(EnemyStartSpeed));
            Positive(SpawnIntervalStart, nameof(SpawnIntervalStart)); Positive(SpawnIntervalMin, nameof(SpawnIntervalMin));
            Positive(DifficultyRampSeconds, nameof(DifficultyRampSeconds));
            if (EnemyMaxSpeed < EnemyStartSpeed) throw new ArgumentException("EnemyMaxSpeed must not be below EnemyStartSpeed.");
            if (SpawnIntervalMin > SpawnIntervalStart) throw new ArgumentException("SpawnIntervalMin must not be above SpawnIntervalStart.");
            if (Lives < 1) throw new ArgumentException("Lives must be at least 1.");
            if (InvulnerableSeconds < 0f) throw new ArgumentException("InvulnerableSeconds must not be negative.");
            if (EnemyRadii == null || EnemyRadii.Length == 0) throw new ArgumentException("At least one enemy type is needed.");
            foreach (var radius in EnemyRadii) Positive(radius, nameof(EnemyRadii));
            if (ShipRadius * 2 > AreaWidth) throw new ArgumentException("The ship does not fit in the play area.");
        }

        private static void Positive(float value, string name)
        {
            if (!(value > 0f) || float.IsInfinity(value)) throw new ArgumentException(name + " must be a positive number.");
        }
    }
}
