using NUnit.Framework;
using UnityEngine;
using TiffinRush.World;

namespace TiffinRush.Tests
{
    /// <summary>Road and area names from the road picker, as the city layout reads them.</summary>
    public class CityNameTests
    {
        // A plus-shaped town: a named east-west road through the middle, an unnamed lane north-south,
        // and one named area covering the south-west quarter.
        static CityLayout MakeTown(bool markers = true)
        {
            var file = new CityFile
            {
                name = "Test", size = 400f, markers = markers,
                nodes = new[]
                {
                    new CityNode { x = 50f, z = 200f }, new CityNode { x = 200f, z = 200f }, new CityNode { x = 350f, z = 200f },
                    new CityNode { x = 200f, z = 50f }, new CityNode { x = 200f, z = 350f },
                },
                edges = new[]
                {
                    new CityEdge { a = 0, b = 1, kind = "main", width = 11f }, new CityEdge { a = 1, b = 2, kind = "main", width = 11f },
                    new CityEdge { a = 3, b = 1, kind = "lane", width = 7f }, new CityEdge { a = 1, b = 4, kind = "lane", width = 7f },
                },
                roadNames = new[] { "Long Road" },
                edgeName = new[] { 0, 0, -1, -1 },
                areas = new[] { new CityArea { name = "South Colony", pts = new[] { 0f, 0f, 195f, 0f, 195f, 195f, 0f, 195f } } },
            };
            return new CityLayout(file);
        }

        [Test]
        public void RoadNames_FollowTheEdges()
        {
            var town = MakeTown();
            Assert.IsTrue(town.HasNames);
            Assert.AreEqual("Long Road", town.RoadName(0));
            Assert.AreEqual("Long Road", town.RoadName(1));
            Assert.IsNull(town.RoadName(2), "The lane has no name");
            Assert.IsNull(town.RoadName(99));
        }

        [Test]
        public void AreaAt_FindsThePointsInsideTheOutline()
        {
            var town = MakeTown();
            Assert.AreEqual("South Colony", town.AreaAt(new Vector2(100f, 100f)));
            Assert.IsNull(town.AreaAt(new Vector2(300f, 300f)));
            Assert.IsNull(town.AreaAt(new Vector2(100f, 250f)));
        }

        [Test]
        public void Labels_OnePerRoadStretch_AndAtTheAreaMiddle()
        {
            var town = MakeTown();
            var roads = town.RoadLabels();
            Assert.AreEqual(1, roads.Count, "Both edges of the road are one stretch");
            Assert.AreEqual("Long Road", roads[0].name);
            Assert.AreEqual(0f, roads[0].along.y, 1e-4f, "The label runs along the road");
            Assert.AreEqual(150f, roads[0].length, 0.01f);
            var areas = town.AreaLabels();
            Assert.AreEqual(1, areas.Count);
            Assert.AreEqual(97.5f, areas[0].at.x, 0.01f);
            Assert.AreEqual(97.5f, areas[0].at.y, 0.01f);
        }

        [Test]
        public void NoNames_InAnOldCityFile()
        {
            var file = new CityFile
            {
                name = "Old", size = 200f,
                nodes = new[] { new CityNode { x = 20f, z = 100f }, new CityNode { x = 180f, z = 100f } },
                edges = new[] { new CityEdge { a = 0, b = 1, kind = "lane", width = 7f } },
            };
            var town = new CityLayout(file);
            Assert.IsFalse(town.HasNames);
            Assert.IsNull(town.RoadName(0));
            Assert.IsNull(town.AreaAt(new Vector2(100f, 100f)));
            Assert.AreEqual(0, town.RoadLabels().Count);
        }
    }
}
