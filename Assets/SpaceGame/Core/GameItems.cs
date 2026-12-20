using System;
using System.Collections.Generic;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>The drawings the game plays with: one ship, one bullet, and every enemy type. Made by <see cref="ItemCollection.Build"/>.</summary>
    public sealed class GameItems
    {
        public ImageFrame Ship { get; }
        public ImageFrame Bullet { get; }
        public IReadOnlyList<ImageFrame> Enemies { get; }
        /// <summary>Roles that still have no drawing. Empty when the game can start.</summary>
        public IReadOnlyList<ItemRole> Missing { get; }
        public bool IsComplete => Missing.Count == 0;

        /// <summary>Roles without an image are reported in <see cref="Missing"/>.</summary>
        public static GameItems Create(ImageFrame ship, ImageFrame bullet, IReadOnlyList<ImageFrame> enemies) =>
            new GameItems(ship, bullet, enemies ?? throw new ArgumentNullException(nameof(enemies)));

        private GameItems(ImageFrame ship, ImageFrame bullet, IReadOnlyList<ImageFrame> enemies)
        {
            Ship = ship;
            Bullet = bullet;
            Enemies = enemies;
            var missing = new List<ItemRole>();
            if (ship == null) missing.Add(ItemRole.Spaceship);
            if (bullet == null) missing.Add(ItemRole.Bullet);
            if (enemies.Count == 0) missing.Add(ItemRole.Enemy);
            Missing = missing;
        }
    }
}
