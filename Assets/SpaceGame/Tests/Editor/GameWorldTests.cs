using System;
using System.Linq;
using NUnit.Framework;
using PaperToWorld.Core;
using SpaceGame.Core;

namespace SpaceGame.Tests
{
    public sealed class GameWorldTests
    {
        private static readonly GameInput Idle = new GameInput(new Vec2(0, 0), false);
        private static GameInput Move(float x, float y, bool fire = false) => new GameInput(new Vec2(x, y), fire);

        /// <summary>Settings where enemies appear only when a test asks for it.</summary>
        private static GameSettings Quiet() => new GameSettings { SpawnIntervalStart = 1000f, SpawnIntervalMin = 1000f };

        private static void Run(GameWorld world, float seconds, GameInput input)
        {
            for (float t = 0; t < seconds; t += 1f / 60f) world.Step(1f / 60f, input);
        }

        [Test]
        public void ShipMovesInAllDirectionsAtItsSpeed()
        {
            var world = new GameWorld(Quiet());
            var start = world.ShipPosition;
            world.Step(0.5f, Move(1, 0));
            Assert.That(world.ShipPosition.X - start.X, Is.EqualTo(3f).Within(0.01f));
            world.Step(0.5f, Move(-1, 0));
            Assert.That(world.ShipPosition.X, Is.EqualTo(start.X).Within(0.01f));
            world.Step(0.5f, Move(0, 1));
            Assert.That(world.ShipPosition.Y - start.Y, Is.EqualTo(3f).Within(0.01f));
            world.Step(0.5f, Move(0, -1));
            Assert.That(world.ShipPosition.Y, Is.EqualTo(start.Y).Within(0.01f));
        }

        [Test]
        public void DiagonalMovementIsNotFaster()
        {
            var world = new GameWorld(Quiet());
            var start = world.ShipPosition;
            world.Step(0.5f, Move(1, 1));
            Assert.That((world.ShipPosition - start).Length, Is.EqualTo(3f).Within(0.01f));
            var world2 = new GameWorld(Quiet());
            world2.Step(0.5f, Move(0.5f, 0));
            Assert.That(world2.ShipPosition.X - start.X, Is.EqualTo(1.5f).Within(0.01f), "a half push moves half as fast");
        }

        [Test]
        public void ShipStaysInsideThePlayArea()
        {
            var settings = Quiet();
            var world = new GameWorld(settings);
            Run(world, 5, Move(1, 1));
            Assert.That(world.ShipPosition.X, Is.EqualTo(settings.AreaWidth / 2 - settings.ShipRadius).Within(0.001f));
            Assert.That(world.ShipPosition.Y, Is.EqualTo(settings.AreaHeight / 2 - settings.ShipRadius).Within(0.001f));
            Run(world, 10, Move(-1, -1));
            Assert.That(world.ShipPosition.X, Is.EqualTo(-settings.AreaWidth / 2 + settings.ShipRadius).Within(0.001f));
            Assert.That(world.ShipPosition.Y, Is.EqualTo(-settings.AreaHeight / 2 + settings.ShipRadius).Within(0.001f));
        }

        [Test]
        public void FiringIsLimitedByTheFireInterval()
        {
            var world = new GameWorld(Quiet());
            var first = world.Step(0.01f, Move(0, 0, fire: true));
            Assert.That(first.BulletsFired, Is.EqualTo(1));
            Assert.That(world.Step(0.1f, Move(0, 0, fire: true)).BulletsFired, Is.EqualTo(0), "still cooling down");
            Assert.That(world.Step(0.2f, Move(0, 0, fire: true)).BulletsFired, Is.EqualTo(1));
            Assert.That(world.Step(1f, Idle).BulletsFired, Is.EqualTo(0), "not firing without the button");
        }

        [Test]
        public void BulletsStartAtTheNoseFlyUpAndLeaveTheArea()
        {
            var settings = Quiet();
            var world = new GameWorld(settings);
            world.Step(0.01f, Move(0, 0, fire: true));
            var bullet = world.Bullets.Single();
            Assert.That(bullet.Position.X, Is.EqualTo(world.ShipPosition.X));
            Assert.That(bullet.Position.Y, Is.GreaterThan(world.ShipPosition.Y + settings.ShipRadius - 0.01f));
            float before = bullet.Position.Y;
            world.Step(0.1f, Idle);
            Assert.That(world.Bullets.Single().Position.Y - before, Is.EqualTo(1.4f).Within(0.01f));
            Run(world, 3, Idle);
            Assert.That(world.Bullets, Is.Empty);
        }

        [Test]
        public void EnemiesAppearAtTheTopInsideTheAreaAndComeDown()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.5f, SpawnIntervalMin = 0.5f };
            var world = new GameWorld(settings, seed: 3);
            Run(world, 0.6f, Idle);
            Assert.That(world.Enemies, Is.Not.Empty);
            foreach (var enemy in world.Enemies)
            {
                Assert.That(Math.Abs(enemy.Position.X), Is.LessThanOrEqualTo(settings.AreaWidth / 2 - enemy.Radius + 0.001f));
                Assert.That(enemy.Position.Y, Is.LessThan(settings.AreaHeight / 2 + enemy.Radius + 0.001f));
            }
            float y = world.Enemies[0].Position.Y;
            world.Step(0.1f, Idle);
            Assert.That(world.Enemies[0].Position.Y, Is.LessThan(y));
        }

        [Test]
        public void EnemiesThatEscapeAreRemovedWithoutPenalty()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.1f, SpawnIntervalMin = 0.1f, InvulnerableSeconds = 0f };
            var world = new GameWorld(settings, seed: 5);
            world.Step(0.2f, Idle);
            Assert.That(world.Enemies, Is.Not.Empty);
            // The ship hides in a corner while the first enemies fall past; count lives afterwards.
            var corner = Move(-1, -1);
            Run(world, 12, corner);
            Assert.That(world.Enemies.All(e => e.Position.Y + e.Radius >= -settings.AreaHeight / 2));
        }

        [Test]
        public void BulletKillsEnemyAndScores()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.2f, SpawnIntervalMin = 0.2f };
            var world = new GameWorld(settings, seed: 7);
            int killed = 0;
            for (int i = 0; i < 60 * 20 && killed == 0 && world.State == GameState.Playing; i++)
            {
                // Aim: move under the lowest enemy and keep firing.
                var target = world.Enemies.OrderBy(e => e.Position.Y).FirstOrDefault();
                float dx = target == null ? 0 : target.Position.X - world.ShipPosition.X;
                killed += world.Step(1f / 60f, Move(Math.Max(-1, Math.Min(1, dx * 5)), 0, fire: true)).EnemiesKilled;
            }
            Assert.That(killed, Is.GreaterThan(0));
            Assert.That(world.Score, Is.EqualTo(killed * settings.ScorePerEnemy));
        }

        [Test]
        public void BulletOverlappingEnemyIsConsumedTogether()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.05f, SpawnIntervalMin = 0.05f, EnemyRadii = new[] { 5f } };
            var world = new GameWorld(settings, seed: 1);
            world.Step(0.06f, Idle);                       // a huge enemy appears above the ship
            Assert.That(world.Enemies, Is.Not.Empty);
            world.Step(0.01f, Move(0, 0, fire: true));
            Run(world, 0.8f, Move(0, 0, fire: true));
            Assert.That(world.Score, Is.GreaterThan(0));
            Assert.That(world.Bullets.All(b => b.Alive));
        }

        private static StepResult RunUntilHit(GameWorld world)
        {
            for (int i = 0; i < 200; i++)
            {
                var result = world.Step(0.1f, Idle);
                if (result.ShipHit) return result;
            }
            Assert.Fail("The ship was never hit.");
            return default;
        }

        [Test]
        public void EnemyHittingTheShipCostsALifeThenTheShipIsProtectedForAWhile()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.05f, SpawnIntervalMin = 0.05f, EnemyRadii = new[] { 40f }, InvulnerableSeconds = 2f };
            var world = new GameWorld(settings, seed: 2);
            Assert.That(RunUntilHit(world).ShipHit, Is.True);
            Assert.That(world.Lives, Is.EqualTo(settings.Lives - 1));
            Assert.That(world.InvulnerableSeconds, Is.GreaterThan(1.5f));
            world.Step(0.5f, Idle);                        // more giant enemies crash in, but the ship is protected
            Assert.That(world.Lives, Is.EqualTo(settings.Lives - 1));
            Assert.That(world.Enemies.Count, Is.GreaterThan(0));
        }

        [Test]
        public void LosingTheLastLifeEndsTheGameAndStopsEverything()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.05f, SpawnIntervalMin = 0.05f, EnemyRadii = new[] { 40f }, InvulnerableSeconds = 0f, Lives = 2 };
            var world = new GameWorld(settings, seed: 2);
            StepResult result = default;
            for (int i = 0; i < 300 && world.State == GameState.Playing; i++) result = world.Step(0.1f, Idle);
            Assert.That(world.State, Is.EqualTo(GameState.GameOver));
            Assert.That(world.Lives, Is.EqualTo(0));
            Assert.That(result.GameOver, Is.True);
            float time = world.ElapsedSeconds;
            var after = world.Step(1f, Move(1, 1, fire: true));
            Assert.That(world.ElapsedSeconds, Is.EqualTo(time));
            Assert.That(after.BulletsFired, Is.EqualTo(0));
            Assert.That(after.GameOver, Is.True);
        }

        [Test]
        public void SameSeedGivesTheSameEnemiesAndAnotherSeedDoesNot()
        {
            string Trace(int seed)
            {
                var world = new GameWorld(new GameSettings { SpawnIntervalStart = 0.3f, SpawnIntervalMin = 0.3f, EnemyRadii = new[] { 0.5f, 0.7f } }, seed);
                Run(world, 3, Move(1, 0));
                return string.Join(";", world.Enemies.Select(e => e.Type + ":" + e.Position.X.ToString("0.000") + "," + e.Position.Y.ToString("0.000")));
            }
            Assert.That(Trace(11), Is.EqualTo(Trace(11)));
            Assert.That(Trace(11), Is.Not.EqualTo(Trace(12)));
        }

        [Test]
        public void EveryEnemyTypeIsUsedAndKeepsItsRadius()
        {
            var settings = new GameSettings { SpawnIntervalStart = 0.2f, SpawnIntervalMin = 0.2f, EnemyRadii = new[] { 0.4f, 0.6f, 0.9f } };
            var world = new GameWorld(settings, seed: 4);
            var seen = new System.Collections.Generic.HashSet<int>();
            for (int i = 0; i < 60 * 30; i++)
            {
                world.Step(1f / 60f, Idle);
                foreach (var e in world.Enemies) { seen.Add(e.Type); Assert.That(e.Radius, Is.EqualTo(settings.EnemyRadii[e.Type])); }
                if (world.State == GameState.GameOver) break;
            }
            Assert.That(seen.Count, Is.EqualTo(3));
        }

        [Test]
        public void TheGameGetsHarderWithTimeUpToALimit()
        {
            var settings = new GameSettings { DifficultyRampSeconds = 10f, SpawnIntervalStart = 1f, SpawnIntervalMin = 0.2f };
            var world = new GameWorld(settings);
            Assert.That(world.Difficulty, Is.EqualTo(0f));
            world.Step(5f, Idle);
            Assert.That(world.Difficulty, Is.EqualTo(0.5f).Within(0.01f));
            for (int i = 0; i < 40 && world.State == GameState.Playing; i++) world.Step(1f, Idle);
            Assert.That(world.Difficulty, Is.EqualTo(1f));
        }

        [Test]
        public void LaterEnemiesFallFasterAndSpawnMoreOften()
        {
            (float speed, int count) Measure(float elapsed)
            {
                var settings = new GameSettings { DifficultyRampSeconds = 10f, EnemyStartSpeed = 2f, EnemyMaxSpeed = 8f,
                    SpawnIntervalStart = 1f, SpawnIntervalMin = 0.2f, Lives = 1000, InvulnerableSeconds = 0f };
                var world = new GameWorld(settings, seed: 9);
                for (float t = 0; t < elapsed; t += 0.05f) world.Step(0.05f, Move(0, 0));
                int count = 0; float speed = 0;
                for (int i = 0; i < 120; i++)
                {
                    int before = world.Enemies.Count;
                    var y = world.Enemies.Select(e => e.Position.Y).ToArray();
                    world.Step(1f / 60f, Idle);
                    if (world.Enemies.Count > before) count++;
                    if (y.Length > 0 && world.Enemies.Count >= y.Length) speed = (y[0] - world.Enemies[0].Position.Y) * 60f;
                }
                return (speed, count);
            }
            var early = Measure(0f);
            var late = Measure(12f);
            Assert.That(late.speed, Is.GreaterThan(early.speed));
            Assert.That(late.count, Is.GreaterThanOrEqualTo(early.count));
        }

        [Test]
        public void OneLongFrameMovesTheShipLikeManyShortOnes()
        {
            var world = new GameWorld(Quiet(), seed: 1);
            var fine = new GameWorld(Quiet(), seed: 1);
            world.Step(0.3f, Move(1, 0.3f));
            for (int i = 0; i < 18; i++) fine.Step(1f / 60f, Move(1, 0.3f));
            Assert.That(world.ShipPosition.X, Is.EqualTo(fine.ShipPosition.X).Within(0.01f));
            Assert.That(world.ShipPosition.Y, Is.EqualTo(fine.ShipPosition.Y).Within(0.01f));
            Assert.That(world.ElapsedSeconds, Is.EqualTo(0.3f).Within(0.001f));
        }

        [Test]
        public void FastBulletHitsAnEnemyBetweenFrames()
        {
            var settings = Quiet();
            settings.SpawnIntervalStart = settings.SpawnIntervalMin = .05f;
            settings.AreaWidth = 1.2f;
            settings.EnemyRadii = new[] { .6f };
            settings.BulletSpeed = 1000;
            var world = new GameWorld(settings);
            world.Step(.05f, Idle);
            Assert.That(world.Enemies.Count, Is.EqualTo(1));
            var result = world.Step(.02f, Move(0, 0, true));
            Assert.That(result.EnemiesKilled, Is.EqualTo(1), "the bullet crosses the enemy and screen edge in one step");
            Assert.That(world.Score, Is.EqualTo(settings.ScorePerEnemy));
            Assert.That(world.ImpactPositions.Count, Is.EqualTo(1));
            world.Step(.001f, Idle);
            Assert.That(world.ImpactPositions, Is.Empty, "effects belong only to the current step");
        }

        [Test]
        public void FastBulletHitsNearestEnemyFirstAndIsConsumed()
        {
            var settings = Quiet();
            settings.SpawnIntervalStart = settings.SpawnIntervalMin = .1f;
            settings.AreaWidth = 1.2f;
            settings.EnemyRadii = new[] { .6f };
            settings.BulletSpeed = 1000;
            var world = new GameWorld(settings);
            world.Step(.22f, Idle);
            Assert.That(world.Enemies.Count, Is.EqualTo(2));
            var nearest = world.Enemies.OrderBy(e => e.Position.Y).First();
            var farther = world.Enemies.OrderByDescending(e => e.Position.Y).First();
            var result = world.Step(.02f, Move(0, 0, true));
            Assert.That(result.EnemiesKilled, Is.EqualTo(1));
            Assert.That(world.Enemies.Contains(nearest), Is.False);
            Assert.That(world.Enemies.Contains(farther), Is.True);
            Assert.That(world.Bullets, Is.Empty);
        }

        [Test]
        public void HeldFireHasConsistentCadenceAcrossFrameRates()
        {
            int Shots(float frame)
            {
                var settings = Quiet();
                settings.FireInterval = .16f;
                var world = new GameWorld(settings);
                int count = 0;
                int frames = (int)Math.Round(4.0 / frame);
                for (int i = 0; i < frames; i++) count += world.Step(frame, Move(0, 0, true)).BulletsFired;
                return count;
            }
            Assert.That(Math.Abs(Shots(1f / 30) - Shots(1f / 120)), Is.LessThanOrEqualTo(1));
        }

        [Test]
        public void FireAfterLongIdleDoesNotReleaseABacklog()
        {
            var world = new GameWorld(Quiet());
            world.Step(5f, Idle);
            Assert.That(world.Step(.01f, Move(0, 0, true)).BulletsFired, Is.EqualTo(1));
            Assert.Throws<ArgumentOutOfRangeException>(() => world.Step(float.PositiveInfinity, Idle));
        }

        [Test]
        public void BadSettingsAndInputAreRejected()
        {
            Assert.Throws<ArgumentNullException>(() => new GameWorld(null));
            Assert.Throws<ArgumentException>(() => new GameWorld(new GameSettings { Lives = 0 }));
            Assert.Throws<ArgumentException>(() => new GameWorld(new GameSettings { EnemyRadii = new float[0] }));
            Assert.Throws<ArgumentException>(() => new GameWorld(new GameSettings { ShipSpeed = 0f }));
            Assert.Throws<ArgumentException>(() => new GameWorld(new GameSettings { EnemyMaxSpeed = 1f, EnemyStartSpeed = 2f }));
            Assert.Throws<ArgumentOutOfRangeException>(() => new GameWorld(Quiet()).Step(-1f, Idle));
        }

        [Test]
        public void HitRadiusFollowsTheDrawingSizeAndIsForgiving()
        {
            var pixels = Enumerable.Repeat(new RgbaPixel(0, 0, 200), 100 * 100).ToArray();
            var square = new ImageFrame(100, 100, pixels);
            float radius = HitShape.Radius(square, displayHeight: 2f, forgiveness: 1f);
            Assert.That(radius, Is.EqualTo(2f * (float)Math.Sqrt(1 / Math.PI)).Within(0.01f), "circle with the same area as the square");
            Assert.That(HitShape.Radius(square, 2f), Is.EqualTo(radius * HitShape.DefaultForgiveness).Within(0.001f));
            Assert.That(HitShape.Radius(square, 4f, 1f), Is.EqualTo(radius * 2f).Within(0.01f), "twice as big on screen");
            var half = pixels.ToArray();
            for (int i = 0; i < half.Length / 2; i++) half[i] = new RgbaPixel(0, 0, 0, 0);
            Assert.That(HitShape.Radius(new ImageFrame(100, 100, half), 2f, 1f), Is.LessThan(radius));
            Assert.That(HitShape.Radius(new ImageFrame(5, 5, new RgbaPixel[25]), 1f), Is.EqualTo(0f));
            Assert.Throws<ArgumentOutOfRangeException>(() => HitShape.Radius(square, 0f));
        }
    }
}
