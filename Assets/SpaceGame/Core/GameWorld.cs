using System;
using System.Collections.Generic;

namespace SpaceGame.Core
{
    public enum GameState { Playing, GameOver }

    /// <summary>What the player does in one moment.</summary>
    public readonly struct GameInput
    {
        /// <summary>Wanted direction. Longer than 1 is cut to 1, so diagonals are not faster.</summary>
        public Vec2 Move { get; }
        public bool Fire { get; }
        public GameInput(Vec2 move, bool fire) { Move = move; Fire = fire; }
    }

    public sealed class Bullet
    {
        internal Vec2 PreviousPosition;
        public Vec2 Position { get; internal set; }
        public bool Alive { get; internal set; } = true;
    }

    public sealed class Enemy
    {
        /// <summary>Index into <see cref="GameSettings.EnemyRadii"/>: which enemy drawing this one uses.</summary>
        public int Type { get; internal set; }
        public Vec2 Position { get; internal set; }
        public float Radius { get; internal set; }
        public bool Alive { get; internal set; } = true;
        internal Vec2 PreviousPosition;
        internal float BaseX, Speed, SwayAmplitude, SwayRate, SwayPhase, Age;
    }

    /// <summary>What happened during one <see cref="GameWorld.Step"/>, for sounds and effects.</summary>
    public readonly struct StepResult
    {
        public int BulletsFired { get; }
        public int EnemiesKilled { get; }
        public bool ShipHit { get; }
        public bool GameOver { get; }
        public StepResult(int bulletsFired, int enemiesKilled, bool shipHit, bool gameOver)
        { BulletsFired = bulletsFired; EnemiesKilled = enemiesKilled; ShipHit = shipHit; GameOver = gameOver; }
    }

    /// <summary>
    /// The whole game without Unity: a ship that moves and fires, bullets that fly up, enemies that come down
    /// from the top and get harder with time. Call <see cref="Step"/> every frame and draw the lists.
    /// A seed makes the enemy pattern repeatable.
    /// </summary>
    public sealed class GameWorld
    {
        private const float MaxSubStep = 0.05f;
        private readonly GameSettings settings;
        private readonly Random random;
        private readonly List<Bullet> bullets = new List<Bullet>();
        private readonly List<Enemy> enemies = new List<Enemy>();
        private readonly List<Vec2> impacts = new List<Vec2>();
        private float fireCooldown, spawnTimer;

        public GameWorld(GameSettings settings, int seed = 1)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            this.settings = settings;
            random = new Random(seed);
            Lives = settings.Lives;
            ShipPosition = new Vec2(0f, -settings.AreaHeight * 0.35f);
            spawnTimer = settings.SpawnIntervalStart;
        }

        public GameState State { get; private set; } = GameState.Playing;
        public Vec2 ShipPosition { get; private set; }
        public int Score { get; private set; }
        public int Lives { get; private set; }
        public float ElapsedSeconds { get; private set; }
        /// <summary>Seconds left in which the ship cannot be hit.</summary>
        public float InvulnerableSeconds { get; private set; }
        public IReadOnlyList<Bullet> Bullets => bullets;
        public IReadOnlyList<Enemy> Enemies => enemies;
        public IReadOnlyList<Vec2> ImpactPositions => impacts;
        /// <summary>0 at the start, 1 once the game is as hard as it gets.</summary>
        public float Difficulty => Math.Min(1f, ElapsedSeconds / settings.DifficultyRampSeconds);

        public StepResult Step(float seconds, GameInput input)
        {
            if (seconds < 0f || float.IsNaN(seconds) || float.IsInfinity(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
            impacts.Clear();
            int fired = 0, killed = 0;
            bool hit = false;
            // Small sub-steps keep fast bullets from jumping over enemies on a slow frame.
            while (seconds > 0f && State == GameState.Playing)
            {
                float h = Math.Min(seconds, MaxSubStep);
                seconds -= h;
                SubStep(h, input, ref fired, ref killed, ref hit);
            }
            return new StepResult(fired, killed, hit, State == GameState.GameOver);
        }

        private void SubStep(float h, GameInput input, ref int fired, ref int killed, ref bool hit)
        {
            ElapsedSeconds += h;
            InvulnerableSeconds = Math.Max(0f, InvulnerableSeconds - h);
            MoveShip(h, input.Move);
            fireCooldown = Math.Max(-h, fireCooldown - h);
            while (input.Fire && fireCooldown <= 0f)
            {
                bullets.Add(new Bullet { Position = new Vec2(ShipPosition.X, ShipPosition.Y + settings.ShipRadius) });
                fireCooldown += settings.FireInterval;
                fired++;
            }
            spawnTimer -= h;
            if (spawnTimer <= 0f)
            {
                Spawn();
                spawnTimer += Lerp(settings.SpawnIntervalStart, settings.SpawnIntervalMin, Difficulty);
            }
            float top = settings.AreaHeight / 2f, bottom = -top;
            foreach (var bullet in bullets)
            {
                bullet.PreviousPosition = bullet.Position;
                bullet.Position = new Vec2(bullet.Position.X, bullet.Position.Y + settings.BulletSpeed * h);

            }
            foreach (var enemy in enemies)
            {
                enemy.PreviousPosition = enemy.Position;
                enemy.Age += h;
                float room = Math.Max(0f, settings.AreaWidth / 2f - enemy.Radius);   // an enemy wider than the area stays centered
                float x = Clamp(enemy.BaseX + enemy.SwayAmplitude * (float)Math.Sin(enemy.Age * enemy.SwayRate + enemy.SwayPhase), -room, room);
                enemy.Position = new Vec2(x, enemy.Position.Y - enemy.Speed * h);

            }
            killed += ResolveBulletHits();
            hit |= ResolveShipHits();
            foreach (var bullet in bullets)
                if (bullet.Position.Y - settings.BulletRadius > top) bullet.Alive = false;
            foreach (var enemy in enemies)
                if (enemy.Position.Y + enemy.Radius < bottom) enemy.Alive = false;
            bullets.RemoveAll(b => !b.Alive);
            enemies.RemoveAll(e => !e.Alive);
        }

        private void MoveShip(float h, Vec2 move)
        {
            float length = move.Length;
            if (float.IsNaN(length) || length < 1e-6f) return;
            if (length > 1f) move = move * (1f / length);
            float halfWidth = settings.AreaWidth / 2f - settings.ShipRadius, halfHeight = settings.AreaHeight / 2f - settings.ShipRadius;
            ShipPosition = new Vec2(Clamp(ShipPosition.X + move.X * settings.ShipSpeed * h, -halfWidth, halfWidth),
                Clamp(ShipPosition.Y + move.Y * settings.ShipSpeed * h, -halfHeight, halfHeight));
        }

        private void Spawn()
        {
            int type = random.Next(settings.EnemyRadii.Length);
            float radius = settings.EnemyRadii[type];
            float room = Math.Max(0f, settings.AreaWidth / 2f - radius);
            float amplitude = Math.Min(0.8f, room * 0.3f);
            float baseX = Lerp(-room + amplitude, room - amplitude, (float)random.NextDouble());
            if (room - amplitude < -room + amplitude) baseX = 0f;
            enemies.Add(new Enemy
            {
                Type = type,
                Radius = radius,
                BaseX = baseX,
                Position = new Vec2(baseX, settings.AreaHeight / 2f + radius),
                Speed = Lerp(settings.EnemyStartSpeed, settings.EnemyMaxSpeed, Difficulty) * Lerp(0.85f, 1.15f, (float)random.NextDouble()),
                SwayAmplitude = amplitude,
                SwayRate = Lerp(1f, 2.5f, (float)random.NextDouble()),
                SwayPhase = (float)(random.NextDouble() * Math.PI * 2)
            });
        }

        private int ResolveBulletHits()
        {
            int killed = 0;
            foreach (var bullet in bullets)
            {
                if (!bullet.Alive) continue;
                Enemy target = null;
                float nearest = float.PositiveInfinity;
                foreach (var enemy in enemies)
                {
                    if (!enemy.Alive) continue;
                    // Sweep in relative space, so both a fast bullet and a moving enemy are covered.
                    float time = HitTime(bullet.PreviousPosition - enemy.PreviousPosition,
                        bullet.Position - enemy.Position, settings.BulletRadius + enemy.Radius);
                    if (time < nearest) { nearest = time; target = enemy; }
                }
                if (target == null) continue;
                bullet.Alive = false;
                target.Alive = false;
                impacts.Add(target.PreviousPosition + (target.Position - target.PreviousPosition) * nearest);
                Score += settings.ScorePerEnemy;
                killed++;
            }
            return killed;
        }

        private bool ResolveShipHits()
        {
            bool hit = false;
            foreach (var enemy in enemies)
            {
                if (!enemy.Alive || !Touching(ShipPosition, settings.ShipRadius, enemy.Position, enemy.Radius)) continue;
                enemy.Alive = false;                       // the enemy crashes into the ship
                if (InvulnerableSeconds > 0f) continue;
                hit = true;
                Lives--;
                InvulnerableSeconds = settings.InvulnerableSeconds;
                if (Lives <= 0) { Lives = 0; State = GameState.GameOver; }
            }
            return hit;
        }

        private static float HitTime(Vec2 from, Vec2 to, float radius)
        {
            float c = from.X * from.X + from.Y * from.Y - radius * radius;
            if (c <= 0f) return 0f;
            var delta = to - from;
            float a = delta.X * delta.X + delta.Y * delta.Y;
            if (a < 1e-12f) return float.PositiveInfinity;
            float b = from.X * delta.X + from.Y * delta.Y;
            float discriminant = b * b - a * c;
            if (discriminant < 0f) return float.PositiveInfinity;
            float time = (-b - (float)Math.Sqrt(discriminant)) / a;
            return time >= 0f && time <= 1f ? time : float.PositiveInfinity;
        }

        private static bool Touching(Vec2 a, float radiusA, Vec2 b, float radiusB)
        {
            float dx = a.X - b.X, dy = a.Y - b.Y, r = radiusA + radiusB;
            return dx * dx + dy * dy <= r * r;
        }

        private static float Lerp(float a, float b, float t) => a + (b - a) * t;
        private static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    }
}
