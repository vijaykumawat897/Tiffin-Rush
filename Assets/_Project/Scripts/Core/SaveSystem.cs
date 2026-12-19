using System;
using System.IO;
using UnityEngine;

namespace TiffinRush.Core
{
    /// <summary>Everything that survives between play sessions. Add fields at the end; bump version if meaning changes.</summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int money;
        public int totalXp;
        public int deliveries;
        public float ratingSum;
        public int ratingCount;
        public int shiftNumber = 1;
        public float fuel = 1f;

        // Garage (batch 5). Missing in older saves: the defaults below apply.
        public int[] upgrades = new int[0];
        public float condition = 1f;
        public int paint;
        public int paintsOwned = 1;
        public bool ownsElectric;
        public bool useElectric;
        public float battery = 1f;
    }

    /// <summary>
    /// Reads and writes the save file as JSON in the player's save folder
    /// (Application.persistentDataPath). Writes go to a temp file first, so a crash
    /// mid-save never corrupts the existing save. Steam Cloud can sync this file later.
    /// </summary>
    public static class SaveSystem
    {
        const string FileName = "save.json";

        /// <summary>Tests point this at a temporary file so they never touch the real save.</summary>
        public static string PathOverride;

        public static string SavePath => PathOverride ?? Path.Combine(Application.persistentDataPath, FileName);

        public static void Save(SaveData data)
        {
            try
            {
                string path = SavePath;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonUtility.ToJson(data, true));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveSystem] Could not save: {e.Message}");
            }
        }

        /// <summary>Returns the saved data, or null when there is no save or it cannot be read.</summary>
        public static SaveData Load()
        {
            try
            {
                string path = SavePath;
                if (!File.Exists(path)) return null;
                return JsonUtility.FromJson<SaveData>(File.ReadAllText(path));
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveSystem] Save file unreadable, starting fresh: {e.Message}");
                return null;
            }
        }

        public static void Delete()
        {
            if (File.Exists(SavePath)) File.Delete(SavePath);
        }
    }
}
