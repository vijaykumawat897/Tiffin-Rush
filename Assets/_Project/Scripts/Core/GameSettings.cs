using System.Collections.Generic;
using UnityEngine;

namespace TiffinRush.Core
{
    /// <summary>
    /// Player settings (sound, display, minimap), stored in PlayerPrefs and applied on start.
    /// </summary>
    public static class GameSettings
    {
        const string Prefix = "TiffinRush.Settings.";

        public static float MasterVolume { get; set; } = 0.8f;
        public static bool Fullscreen { get; set; } = true;
        public static int ResolutionIndex { get; set; } = -1;
        public static int QualityIndex { get; set; } = -1;
        public static bool VSync { get; set; } = true;
        public static bool MinimapNorthUp { get; set; }
        /// <summary>Id of the city to ride in (see CityCatalog).</summary>
        public static string City { get; set; } = "rushtown";

        static bool loaded;

        /// <summary>Distinct screen sizes this display supports, smallest first.</summary>
        public static List<Vector2Int> Resolutions
        {
            get
            {
                var list = new List<Vector2Int>();
                foreach (var r in Screen.resolutions)
                {
                    var size = new Vector2Int(r.width, r.height);
                    if (!list.Contains(size)) list.Add(size);
                }
                var current = new Vector2Int(Screen.width, Screen.height);
                if (list.Count == 0) list.Add(current);
                return list;
            }
        }

        public static void Load()
        {
            MasterVolume = PlayerPrefs.GetFloat(Prefix + "Volume", 0.8f);
            Fullscreen = PlayerPrefs.GetInt(Prefix + "Fullscreen", 1) == 1;
            ResolutionIndex = PlayerPrefs.GetInt(Prefix + "Resolution", -1);
            QualityIndex = PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel());
            VSync = PlayerPrefs.GetInt(Prefix + "VSync", 1) == 1;
            MinimapNorthUp = PlayerPrefs.GetInt(Prefix + "MinimapNorthUp", 0) == 1;
            City = PlayerPrefs.GetString(Prefix + "City", "rushtown");
            loaded = true;
        }

        public static void EnsureLoaded()
        {
            if (!loaded) Load();
        }

        public static void Save()
        {
            PlayerPrefs.SetFloat(Prefix + "Volume", MasterVolume);
            PlayerPrefs.SetInt(Prefix + "Fullscreen", Fullscreen ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "Resolution", ResolutionIndex);
            PlayerPrefs.SetInt(Prefix + "Quality", QualityIndex);
            PlayerPrefs.SetInt(Prefix + "VSync", VSync ? 1 : 0);
            PlayerPrefs.SetInt(Prefix + "MinimapNorthUp", MinimapNorthUp ? 1 : 0);
            PlayerPrefs.SetString(Prefix + "City", City);
            PlayerPrefs.Save();
        }

        public static void Apply()
        {
            AudioListener.volume = MasterVolume;
            if (QualityIndex >= 0 && QualityIndex < QualitySettings.names.Length)
                QualitySettings.SetQualityLevel(QualityIndex, true);
            QualitySettings.vSyncCount = VSync ? 1 : 0;

#if !UNITY_EDITOR
            var sizes = Resolutions;
            var mode = Fullscreen ? FullScreenMode.FullScreenWindow : FullScreenMode.Windowed;
            if (ResolutionIndex >= 0 && ResolutionIndex < sizes.Count)
                Screen.SetResolution(sizes[ResolutionIndex].x, sizes[ResolutionIndex].y, mode);
            else
                Screen.fullScreenMode = mode;
#endif
        }
    }
}
