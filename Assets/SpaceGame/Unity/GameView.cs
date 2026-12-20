using System;
using System.Collections.Generic;
using PaperToWorld.Core;
using PaperToWorld.Unity;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>
    /// Draws a <see cref="GameWorld"/> with the player's drawings. Sprites are made once and shared; bullets and
    /// enemies reuse a pool of renderers. Destroy it to release every texture and sprite.
    /// </summary>
    public sealed class GameView : IDisposable
    {
        private readonly GameObject root = new GameObject("Game view");
        private readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
        private readonly Sprite bulletSprite;
        private readonly Sprite[] enemySprites;
        private readonly SpriteRenderer ship;
        private readonly List<SpriteRenderer> bullets = new List<SpriteRenderer>();
        private readonly List<SpriteRenderer> enemies = new List<SpriteRenderer>();

        private readonly List<Spark> sparks = new List<Spark>();
        private readonly Sprite sparkSprite;
        private readonly SpriteRenderer muzzle;
        private float flash;
        private Vec2 lastShip;
        private bool positioned;
        private sealed class Spark
        {
            public SpriteRenderer Renderer;
            public Vector3 Velocity;
            public float Remaining;
            public Color Tint;
        }

        public GameView(GameItems items, float shipHeight, float bulletHeight, float enemyHeight)
        {
            var shipSprite = MakeSprite(items.Ship, shipHeight);
            bulletSprite = MakeSprite(items.Bullet, bulletHeight);
            enemySprites = new Sprite[items.Enemies.Count];
            for (int i = 0; i < enemySprites.Length; i++) enemySprites[i] = MakeSprite(items.Enemies[i], enemyHeight);
            ship = NewRenderer("Ship", shipSprite, 10);
            var dot = new Texture2D(32, 32, TextureFormat.RGBA32, false);
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                {
                    float distance = new Vector2(x - 15.5f, y - 15.5f).magnitude;
                    dot.SetPixel(x, y, new Color(1, 1, 1, Mathf.Clamp01(15.5f - distance)));
                }
            dot.Apply();
            sparkSprite = Sprite.Create(dot, new Rect(0, 0, 32, 32), new Vector2(.5f, .5f), 32);
            owned.Add(dot); owned.Add(sparkSprite);
            muzzle = NewRenderer("Muzzle flash", sparkSprite, 9);
            muzzle.enabled = false;
        }

        private Sprite MakeSprite(ImageFrame image, float height)
        {
            var texture = TextureFrameConverter.Write(image);
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f),
                texture.height / height, 0, SpriteMeshType.FullRect);
            owned.Add(texture);
            owned.Add(sprite);
            return sprite;
        }

        private SpriteRenderer NewRenderer(string name, Sprite sprite, int order)
        {
            var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(root.transform, false);
            renderer.sprite = sprite;
            renderer.sortingOrder = order;
            return renderer;
        }

        public void Sync(GameWorld world, StepResult result = default)
        {
            float dt = Mathf.Min(Time.deltaTime, .1f);
            if (result.BulletsFired > 0) flash = .085f;
            else flash = Mathf.Max(0, flash - dt);
            float bank = positioned && dt > 0 ? (world.ShipPosition.X - lastShip.X) / dt * -2.5f : 0;
            ship.transform.rotation = Quaternion.Lerp(ship.transform.rotation, Quaternion.Euler(0, 0, bank), 1 - Mathf.Exp(-18 * dt));
            ship.transform.position = new Vector3(world.ShipPosition.X, world.ShipPosition.Y - flash * .7f, 0f);
            lastShip = world.ShipPosition; positioned = true;
            muzzle.enabled = flash > 0;
            muzzle.transform.position = new Vector3(world.ShipPosition.X, world.ShipPosition.Y + .85f, 0);
            muzzle.transform.localScale = new Vector3(.26f + flash * 3, .45f + flash * 4, 1);
            muzzle.color = new Color(1f, .55f, .18f, flash / .085f);
            if (result.EnemiesKilled > 0) foreach (var point in world.ImpactPositions) Burst(point, new Color(.15f, .65f, .38f), 12);
            if (result.ShipHit) Burst(world.ShipPosition, new Color(.2f, .45f, .9f), 18);
            foreach (var spark in sparks)
            {
                if (spark.Remaining <= 0) continue;
                spark.Remaining -= dt;
                spark.Renderer.enabled = spark.Remaining > 0;
                spark.Renderer.transform.position += spark.Velocity * dt;
                spark.Velocity *= Mathf.Exp(-4 * dt);
                var tint = spark.Tint; tint.a = Mathf.Clamp01(spark.Remaining / .45f);
                spark.Renderer.color = tint;
                spark.Renderer.transform.localScale = Vector3.one * (.06f + .18f * tint.a);
            }
            // Blink while the ship is protected after a hit.
            ship.enabled = world.InvulnerableSeconds <= 0f || ((int)(Time.unscaledTime * 12f) & 1) == 0;
            Fill(bullets, world.Bullets.Count, "Bullet", bulletSprite, 5);
            for (int i = 0; i < world.Bullets.Count; i++)
                bullets[i].transform.position = new Vector3(world.Bullets[i].Position.X, world.Bullets[i].Position.Y, 0f);
            Fill(enemies, world.Enemies.Count, "Enemy", null, 7);
            for (int i = 0; i < world.Enemies.Count; i++)
            {
                var enemy = world.Enemies[i];
                enemies[i].sprite = enemySprites[enemy.Type];
                enemies[i].transform.position = new Vector3(enemy.Position.X, enemy.Position.Y, 0f);
            }
        }

        public void ResetEffects()
        {
            flash = 0;
            positioned = false;
            ship.transform.rotation = Quaternion.identity;
            muzzle.enabled = false;
            foreach (var spark in sparks) { spark.Remaining = 0; spark.Renderer.enabled = false; }
        }

        private void Burst(Vec2 point, Color tint, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Spark spark = sparks.Find(s => s.Remaining <= 0);
                if (spark == null)
                {
                    if (sparks.Count >= 160) break;
                    spark = new Spark { Renderer = NewRenderer("Ink spark", sparkSprite, 15) };
                    sparks.Add(spark);
                }
                float angle = i * Mathf.PI * 2 / count;
                spark.Renderer.transform.position = new Vector3(point.X, point.Y, 0);
                spark.Velocity = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0) * (2 + i % 3);
                spark.Remaining = .45f;
                spark.Tint = tint;
                spark.Renderer.enabled = true;
            }
        }

        private void Fill(List<SpriteRenderer> pool, int needed, string name, Sprite sprite, int order)
        {
            while (pool.Count < needed) pool.Add(NewRenderer(name, sprite, order));
            for (int i = 0; i < pool.Count; i++) pool[i].gameObject.SetActive(i < needed);
        }

        public void Dispose()
        {
            if (root != null) UnityEngine.Object.Destroy(root);
            foreach (var item in owned) if (item != null) UnityEngine.Object.Destroy(item);
            owned.Clear();
        }
    }
}
