using UnityEngine;
using UnityEngine.SceneManagement;

namespace TiffinRush.Core
{
    /// <summary>The cities a rider can work in. Each is its own scene; progress is shared.</summary>
    public static class CityCatalog
    {
        public struct City
        {
            public string id;
            public string name;
            public string scene;
            public string blurb;
        }

        public static readonly City[] All =
        {
            new City { id = "rushtown", name = "Rush Town", scene = "Prototype", blurb = "A small grid town. Easy to learn." },
            new City { id = "jaipur", name = "Jaipur", scene = "Jaipur", blurb = "Real streets from OpenStreetMap: colony lanes and main roads." }
        };

        public static int IndexOf(string id)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].id == id) return i;
            return 0;
        }

        public static int IndexOfScene(string scene)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].scene == scene) return i;
            return -1;
        }

        /// <summary>The city whose scene is loaded now (the first one if the scene is not a city).</summary>
        public static City Current
        {
            get
            {
                int i = IndexOfScene(SceneManager.GetActiveScene().name);
                return All[i < 0 ? 0 : i];
            }
        }

        /// <summary>The city the player picked last (saved in settings).</summary>
        public static City Chosen => All[IndexOf(GameSettings.City)];

        /// <summary>True if this city's scene is in the build (a city can exist in code before its scene is built).</summary>
        public static bool IsAvailable(City city) => Application.CanStreamedLevelBeLoaded(city.scene);
    }
}
