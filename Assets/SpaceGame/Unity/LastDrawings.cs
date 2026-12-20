using System.IO;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Unity
{
    /// <summary>Keeps the last drawings in a file on this device, so the player can skip the photos next time. Nothing is sent anywhere.</summary>
    public static class LastDrawings
    {
        private static string FilePath => Path.Combine(Application.persistentDataPath, "last-drawings.bin");

        public static GameItems Load()
        {
            try
            {
                if (!File.Exists(FilePath)) return null;
                using (var stream = File.OpenRead(FilePath)) return GameItemsStore.Read(stream);
            }
            catch (System.Exception exception) when (exception is IOException || exception is System.UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not read the last drawings: " + exception.Message);
                return null;
            }
        }

        public static void Save(GameItems items)
        {
            try
            {
                using (var stream = File.Create(FilePath)) GameItemsStore.Write(stream, items);
            }
            catch (System.Exception exception) when (exception is IOException || exception is System.UnauthorizedAccessException)
            {
                Debug.LogWarning("Could not save the last drawings: " + exception.Message);
            }
        }
    }
}
