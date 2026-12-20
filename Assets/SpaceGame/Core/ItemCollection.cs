using System;
using System.Collections.Generic;
using System.Linq;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>One cut-out drawing found in a photo, with the role it will play (which the player may change).</summary>
    public sealed class ItemEntry
    {
        public int Id { get; internal set; }
        /// <summary>Which photo it came from, counting from 1.</summary>
        public int Photo { get; internal set; }
        public ImageFrame Image { get; internal set; }
        public ColorProfile Profile { get; internal set; }
        public ItemRole Role { get; internal set; }
    }

    /// <summary>
    /// Everything found so far, over any number of photos. The game can start when there is a spaceship, a bullet
    /// and an enemy. The player can change a role, turn a drawing a quarter turn (fronts must point up) or remove it.
    /// </summary>
    public sealed class ItemCollection
    {
        private readonly List<ItemEntry> entries = new List<ItemEntry>();
        private int nextId = 1;

        public IReadOnlyList<ItemEntry> Entries => entries;
        public int PhotoCount { get; private set; }
        public bool IsComplete => Count(ItemRole.Spaceship) > 0 && Count(ItemRole.Bullet) > 0 && Count(ItemRole.Enemy) > 0;

        public int Count(ItemRole role) => entries.Count(e => e.Role == role);

        /// <summary>Adds every drawing of one photo, in order. Returns the new entries (also when the photo had no drawings).</summary>
        public IReadOnlyList<ItemEntry> AddPhoto(IEnumerable<ClassifiedDrawing> drawings)
        {
            if (drawings == null) throw new ArgumentNullException(nameof(drawings));
            PhotoCount++;
            var added = new List<ItemEntry>();
            foreach (var drawing in drawings)
                added.Add(new ItemEntry { Id = nextId++, Photo = PhotoCount, Image = drawing.Drawing.Image, Profile = drawing.Profile, Role = drawing.Role });
            entries.AddRange(added);
            return added;
        }

        public void SetRole(ItemEntry entry, ItemRole role) => Owned(entry).Role = role;

        public void Rotate(ItemEntry entry) => Owned(entry).Image = ImageRotation.Clockwise(entry.Image, 1);

        public void Remove(ItemEntry entry) => entries.Remove(Owned(entry));

        public void Clear()
        {
            entries.Clear();
            PhotoCount = 0;
        }

        /// <summary>The largest spaceship and bullet, and every enemy (largest first). Missing roles are reported.</summary>
        public GameItems Build()
        {
            ImageFrame Largest(ItemRole role) => Images(role).FirstOrDefault();
            return GameItems.Create(Largest(ItemRole.Spaceship), Largest(ItemRole.Bullet), Images(ItemRole.Enemy).ToList());
        }

        private IEnumerable<ImageFrame> Images(ItemRole role) =>
            entries.Where(e => e.Role == role).Select(e => e.Image).OrderByDescending(i => (long)i.Width * i.Height);

        private ItemEntry Owned(ItemEntry entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            if (!entries.Contains(entry)) throw new ArgumentException("This entry is not in the collection.");
            return entry;
        }
    }
}
