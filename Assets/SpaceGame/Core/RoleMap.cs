using System;

namespace SpaceGame.Core
{
    /// <summary>What a drawing is used for in the game.</summary>
    public enum ItemRole
    {
        /// <summary>Not used: unclear color, mixed colors, or a color without a role.</summary>
        None,
        /// <summary>The player's ship.</summary>
        Spaceship,
        /// <summary>The bullets the ship fires.</summary>
        Bullet,
        /// <summary>The things the player shoots at.</summary>
        Enemy
    }

    /// <summary>Which color family plays which role. The three families must be different.</summary>
    public sealed class RoleMap
    {
        /// <summary>Blue ship, red bullets, green enemies.</summary>
        public static RoleMap Default { get; } = new RoleMap(ColorFamily.Blue, ColorFamily.Red, ColorFamily.Green);

        public ColorFamily Spaceship { get; }
        public ColorFamily Bullet { get; }
        public ColorFamily Enemy { get; }

        public RoleMap(ColorFamily spaceship, ColorFamily bullet, ColorFamily enemy)
        {
            if (spaceship == ColorFamily.None || bullet == ColorFamily.None || enemy == ColorFamily.None)
                throw new ArgumentException("Every role needs a real color family.");
            if (spaceship == bullet || spaceship == enemy || bullet == enemy)
                throw new ArgumentException("Spaceship, bullet and enemy need three different color families.");
            Spaceship = spaceship;
            Bullet = bullet;
            Enemy = enemy;
        }

        public ItemRole RoleOf(ColorFamily family)
        {
            if (family == ColorFamily.None) return ItemRole.None;
            if (family == Spaceship) return ItemRole.Spaceship;
            if (family == Bullet) return ItemRole.Bullet;
            if (family == Enemy) return ItemRole.Enemy;
            return ItemRole.None;
        }
    }
}
