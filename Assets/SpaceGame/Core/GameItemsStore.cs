using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using PaperToWorld.Core;

namespace SpaceGame.Core
{
    /// <summary>
    /// Writes the drawings the game plays with (ship, bullet, enemies) to a stream and reads them back, so the
    /// player can start again without new photos. Pixels are compressed. A damaged or foreign file reads as
    /// "nothing saved" instead of throwing.
    /// </summary>
    public static class GameItemsStore
    {
        private const uint Magic = 0x31475350; // "PSG1"
        private const int MaximumEnemies = 64;

        public static void Write(Stream output, GameItems items)
        {
            if (output == null) throw new ArgumentNullException(nameof(output));
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (!items.IsComplete) throw new ArgumentException("Only a complete set of drawings can be saved.", nameof(items));
            using (var zip = new DeflateStream(output, CompressionLevel.Fastest, leaveOpen: true))
            using (var writer = new BinaryWriter(zip))
            {
                writer.Write(Magic);
                writer.Write(items.Enemies.Count + 2);
                WriteImage(writer, ItemRole.Spaceship, items.Ship);
                WriteImage(writer, ItemRole.Bullet, items.Bullet);
                foreach (var enemy in items.Enemies) WriteImage(writer, ItemRole.Enemy, enemy);
            }
        }

        /// <summary>The saved drawings, or null when the data is missing, damaged or incomplete.</summary>
        public static GameItems Read(Stream input)
        {
            if (input == null) throw new ArgumentNullException(nameof(input));
            try
            {
                using (var zip = new DeflateStream(input, CompressionMode.Decompress, leaveOpen: true))
                using (var reader = new BinaryReader(zip))
                {
                    if (reader.ReadUInt32() != Magic) return null;
                    int count = reader.ReadInt32();
                    if (count < 3 || count > MaximumEnemies + 2) return null;
                    ImageFrame ship = null, bullet = null;
                    var enemies = new List<ImageFrame>();
                    for (int i = 0; i < count; i++)
                    {
                        var role = (ItemRole)reader.ReadByte();
                        var image = ReadImage(reader);
                        if (image == null) return null;
                        if (role == ItemRole.Spaceship && ship == null) ship = image;
                        else if (role == ItemRole.Bullet && bullet == null) bullet = image;
                        else if (role == ItemRole.Enemy) enemies.Add(image);
                        else return null;
                    }
                    var items = GameItems.Create(ship, bullet, enemies);
                    return items.IsComplete ? items : null;
                }
            }
            catch (Exception exception) when (exception is IOException || exception is InvalidDataException || exception is ArgumentException)
            {
                return null;
            }
        }

        private static void WriteImage(BinaryWriter writer, ItemRole role, ImageFrame image)
        {
            writer.Write((byte)role);
            writer.Write(image.Width);
            writer.Write(image.Height);
            var bytes = new byte[image.Width * image.Height * 4];
            var pixels = image.CopyPixels();
            for (int i = 0; i < pixels.Length; i++)
            {
                bytes[i * 4] = pixels[i].R; bytes[i * 4 + 1] = pixels[i].G;
                bytes[i * 4 + 2] = pixels[i].B; bytes[i * 4 + 3] = pixels[i].A;
            }
            writer.Write(bytes);
        }

        private static ImageFrame ReadImage(BinaryReader reader)
        {
            int width = reader.ReadInt32(), height = reader.ReadInt32();
            if (width < 1 || height < 1 || width > ImageFrame.MaximumDimension || height > ImageFrame.MaximumDimension) return null;
            int length = width * height * 4;
            var bytes = reader.ReadBytes(length);
            if (bytes.Length != length) return null;
            var pixels = new RgbaPixel[width * height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new RgbaPixel(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2], bytes[i * 4 + 3]);
            return new ImageFrame(width, height, pixels);
        }
    }
}
