using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Traffic;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>People on the footpaths: walking, crossing, the horn, and getting hit.</summary>
    public class PedestrianTests
    {
        [SetUp]
        public void SetUp()
        {
            SaveSystem.PathOverride = Path.Combine(Application.temporaryCachePath, "pedestrian_test_save.json");
            SaveSystem.Delete();
            GameFlow.StartOnMainMenuOverride = false;
            TrafficManager.CountOverride = 0;
            PedestrianManager.CountOverride = 20;
            PedestrianManager.PedestriansHit = 0;
        }

        [TearDown]
        public void TearDown()
        {
            Time.timeScale = 1f;
            SaveSystem.Delete();
            SaveSystem.PathOverride = null;
            GameFlow.StartOnMainMenuOverride = null;
            TrafficManager.CountOverride = null;
            PedestrianManager.CountOverride = null;
        }

        static IEnumerator Load(string scene)
        {
            SceneManager.LoadScene(scene);
            yield return null;
            yield return null;
        }

        static float Lateral(PedestrianManager m, int edge, Vector3 p)
        {
            Vector3 a = m.SidePoint(edge, 1, 0f), b = m.SidePoint(edge, 1, 1f);
            Vector3 dir = b - a;
            dir.y = 0f;
            dir.Normalize();
            Vector3 centre = a - new Vector3(dir.z, 0f, -dir.x) * m.Offset(edge); // back to the road's centre line
            Vector3 to = p - centre;
            to.y = 0f;
            return Vector3.Dot(to, new Vector3(dir.z, 0f, -dir.x));
        }

        // A long straight road with footpaths both sides, and someone in the middle of it.
        static (int edge, float d) LongRoad(PedestrianManager m)
        {
            int best = -1;
            float bestLen = 0f;
            for (int e = 0; e < m.Roads.edges.Count; e++)
            {
                if (!m.Valid(e, 1) || !m.Valid(e, -1)) continue;
                float len = m.EndD(e) - m.StartD(e);
                if (len > bestLen) { best = e; bestLen = len; }
            }
            Assert.GreaterOrEqual(best, 0, "A road with footpaths both sides");
            return (best, (m.StartD(best) + m.EndD(best)) * 0.5f);
        }

        static void ParkScooter(ScooterController scooter, Vector3 at, Quaternion rotation, Vector3 velocity)
        {
            var rb = scooter.GetComponent<Rigidbody>();
            at.y = Mathf.Max(at.y, 0.05f);
            rb.position = at;
            rb.rotation = rotation;
            scooter.transform.SetPositionAndRotation(at, rotation);
            rb.linearVelocity = velocity;
            rb.angularVelocity = Vector3.zero;
        }

        [UnityTest]
        public IEnumerator People_WalkTheFootpaths()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            Assert.IsNotNull(m, "The town has pedestrians");
            Assert.AreEqual(20, m.People.Count);
            var start = new Vector3[m.People.Count];
            for (int i = 0; i < start.Length; i++) start[i] = m.People[i].transform.position;

            yield return new WaitForSeconds(4f);
            int moved = 0, walkers = 0, raised = 0;
            for (int i = 0; i < start.Length; i++)
            {
                var p = m.People[i];
                if (Vector3.Distance(start[i], p.transform.position) > 1.5f) moved++;
                if (!p.Walking) continue;
                walkers++;
                float side = Lateral(m, p.Edge, p.transform.position);
                Assert.AreEqual(m.Offset(p.Edge) * p.Side, side, 0.4f, "Walking down the middle of the footpath");
                if (p.transform.position.y > 0.1f) raised++; // forecourts and driveways cut the footpath at road level
            }
            Assert.GreaterOrEqual(moved, 15, "People are walking");
            Assert.Greater(walkers, 5);
            Assert.GreaterOrEqual(raised, walkers - 1, "Up on the raised footpath, not in the road");

            // How it looks at street level.
            var someone = m.People[0];
            var cam = new GameObject("Street Shot").AddComponent<Camera>();
            cam.transform.position = someone.transform.position - someone.transform.forward * 7f + Vector3.up * 2.2f + someone.transform.right * 2f;
            cam.transform.LookAt(someone.transform.position + Vector3.up * 1f);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, cam, "pedestrians_street.png");
            Object.Destroy(cam.gameObject);
        }

        [UnityTest]
        public IEnumerator Crossing_WaitsForAGap_ThenCrosses()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var (edge, d) = LongRoad(m);
            var p = m.People[0];
            m.Place(p, edge, 1, d, true);

            // A scooter racing down the road towards the crossing: not safe.
            Vector3 here = m.SidePoint(edge, 1, d), there = m.SidePoint(edge, -1, d);
            Vector3 road = m.SidePoint(edge, 1, d + 1f) - here;
            road.y = 0f;
            road.Normalize();
            Vector3 lane = (here + there) * 0.5f - road * 15f;
            ParkScooter(scooter, lane, Quaternion.LookRotation(road), road * 10f);
            Assert.IsFalse(m.ClearToCross(here, there), "A fast scooter heading for the crossing");
            ParkScooter(scooter, lane - road * 60f, Quaternion.LookRotation(road), Vector3.zero);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(m.ClearToCross(here, there), "Nothing coming");

            p.CrossNow();
            float waited = 0f;
            bool wasCrossing = false;
            while (waited < 12f && (p.Side == 1 || !p.Walking))
            {
                wasCrossing |= p.Crossing;
                waited += Time.deltaTime;
                yield return null;
            }
            Assert.IsTrue(wasCrossing, "They walked out onto the road");
            Assert.AreEqual(-1, p.Side, "and reached the far footpath");
            Assert.AreEqual(-m.Offset(edge), Lateral(m, edge, p.transform.position), 0.5f);
        }

        [UnityTest]
        public IEnumerator Horn_HurriesSomeoneAcross()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var (edge, d) = LongRoad(m);
            var p = m.People[0];
            // The rider nearby (people far from the rider are moved to the streets round them).
            ParkScooter(scooter, m.SidePoint(edge, 1, d - 25f), Quaternion.identity, Vector3.zero);
            m.Place(p, edge, 1, d, true);
            p.CrossNow();
            float waited = 0f;
            while (!p.Crossing && waited < 10f) { waited += Time.deltaTime; yield return null; }
            Assert.IsTrue(p.Crossing);
            float walking = p.WalkSpeed;

            m.Honk(p.transform.position - p.transform.forward * 6f, p.transform.forward);
            Assert.IsTrue(p.Hurrying, "The horn hurries them");
            yield return new WaitForFixedUpdate();
            yield return new WaitForFixedUpdate();
            Assert.Greater(p.CurrentSpeed, walking * 1.8f, "They run the rest of the way");
        }

        [UnityTest]
        public IEnumerator Hitting_Someone_KnocksThemDown_WithAFine()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var profile = RiderProfile.Instance;
            var (edge, d) = LongRoad(m);
            var p = m.People[0];
            for (int i = 1; i < m.People.Count; i++) m.People[i].gameObject.SetActive(false); // only the one we mean to hit
            ParkScooter(scooter, m.SidePoint(edge, 1, d - 25f), Quaternion.identity, Vector3.zero);
            m.Place(p, edge, 1, d, true);
            yield return new WaitForFixedUpdate();

            int money = profile.Money, ratings = profile.RatingCount;
            Vector3 heading = p.transform.forward;
            ParkScooter(scooter, p.transform.position - heading * 4f + Vector3.up * 0.05f, Quaternion.LookRotation(heading), heading * 8f);
            float waited = 0f;
            while (!p.IsDown && waited < 2f) { waited += Time.deltaTime; yield return null; }
            Assert.IsTrue(p.IsDown, "Knocked down");
            yield return new WaitForSeconds(0.45f);
            Assert.AreEqual(1, PedestrianManager.PedestriansHit);
            Assert.AreEqual(money - m.hitFine, profile.Money, "A fine");
            Assert.AreEqual(ratings, profile.RatingCount, "No rating penalty, just the fine");
            StringAssert.Contains("pedestrian", DeliveryManager.Instance.Message);

            // They get up once the scooter has gone.
            ParkScooter(scooter, scooter.transform.position + heading * 30f, scooter.transform.rotation, Vector3.zero);
            waited = 0f;
            while (p.IsDown && waited < 8f) { waited += Time.deltaTime; yield return null; }
            Assert.IsFalse(p.IsDown, "Back on their feet");
        }

        [UnityTest]
        public IEnumerator People_StayAroundTheRider()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            foreach (var p in m.People)
                Assert.Less(Flat(p.transform.position - scooter.transform.position), m.activeRadius + 1f, "Everyone starts near the rider");

            // Jump to the far side of town (a tow): the crowd follows.
            Vector3 far = scooter.transform.position;
            foreach (var n in m.Roads.nodes)
                if (Flat(n - scooter.transform.position) > Flat(far - scooter.transform.position)) far = n;
            Assert.Greater(Flat(far - scooter.transform.position), m.despawnRadius * 2f);
            scooter.TeleportTo(far + Vector3.up * 0.1f, scooter.transform.rotation);
            yield return new WaitForSeconds(1.2f);
            foreach (var p in m.People)
                Assert.Less(Flat(p.transform.position - scooter.transform.position), m.despawnRadius, "People reappear round the rider");
        }

        [UnityTest]
        public IEnumerator Walkers_IgnoreTheHorn()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var (edge, d) = LongRoad(m);
            var p = m.People[0];
            ParkScooter(scooter, m.SidePoint(edge, 1, d - 25f), Quaternion.identity, Vector3.zero);
            m.Place(p, edge, 1, d, true);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(p.Walking);
            m.Honk(p.transform.position - p.transform.forward * 6f, p.transform.forward);
            Assert.IsFalse(p.Hurrying, "Someone walking along the footpath carries on");
        }

        [UnityTest]
        public IEnumerator Riding_Straight_KeepsPeopleComingUpAhead()
        {
            yield return Load("Prototype");
            var m = PedestrianManager.Instance;
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var rb = scooter.GetComponent<Rigidbody>();
            // An inner road (footpaths both sides; the ring road has a wall outside), from its start.
            var (edge, _) = LongRoad(m);
            Vector3 heading = m.SidePoint(edge, 1, 1f) - m.SidePoint(edge, 1, 0f);
            heading.y = 0f;
            heading.Normalize();
            Vector3 onRoad = m.Roads.nodes[m.Roads.edges[edge].x];
            Vector3 start = onRoad;
            foreach (var n in m.Roads.nodes)
            {
                Vector3 off = n - onRoad;
                off.y = 0f;
                if (Mathf.Abs(Vector3.Dot(off, new Vector3(heading.z, 0f, -heading.x))) < 1f && Vector3.Dot(n - start, heading) < 0f) start = n;
            }
            ParkScooter(scooter, start + heading * 5f, Quaternion.LookRotation(heading), Vector3.zero);
            yield return new WaitForSeconds(1f); // the crowd gathers round the new spot
            // Ride straight down it at 54 km/h, stopping with 130 m of road still ahead (room to spawn).
            float roadEnd = 0f;
            foreach (var n in m.Roads.nodes)
            {
                Vector3 off = n - start;
                off.y = 0f;
                if (Mathf.Abs(Vector3.Dot(off, new Vector3(heading.z, 0f, -heading.x))) < 1f) roadEnd = Mathf.Max(roadEnd, Vector3.Dot(off, heading));
            }
            Assert.Greater(roadEnd, 200f, "A long straight road to ride");
            float ridden = 0f;
            while (Vector3.Dot(scooter.transform.position - start, heading) < roadEnd - 130f && ridden < 30f)
            {
                rb.linearVelocity = heading * 15f;
                scooter.transform.rotation = Quaternion.LookRotation(heading);
                yield return new WaitForFixedUpdate();
                ridden += Time.fixedDeltaTime;
            }
            Assert.Greater(Vector3.Dot(scooter.transform.position - start, heading), 60f, "Rode a good way");
            int ahead = 0, sideA = 0, sideB = 0;
            Vector3 right = new Vector3(heading.z, 0f, -heading.x);
            foreach (var p in m.People)
            {
                Vector3 to = p.transform.position - scooter.transform.position;
                to.y = 0f;
                float along = Vector3.Dot(to, heading), across = Vector3.Dot(to, right);
                if (along < 10f || to.magnitude > m.activeRadius) continue;
                ahead++;
                if (Mathf.Abs(across) < 18f) { if (across > 0f) sideA++; else sideB++; }
            }
            Assert.GreaterOrEqual(ahead, 8, "Most of the crowd is ahead of a moving rider");
            int busiest = 0;
            foreach (var a in m.People)
            {
                int near = 0;
                foreach (var b in m.People) if (Flat(a.transform.position - b.transform.position) < 10f) near++;
                busiest = Mathf.Max(busiest, near);
            }
            Assert.LessOrEqual(busiest, 4, "No crowd bunched up in one spot");
            Assert.Greater(sideA, 0, "People on the footpath on one side of the road ahead...");
            Assert.Greater(sideB, 0, "...and on the other");
        }

        static float Flat(Vector3 v)
        {
            v.y = 0f;
            return v.magnitude;
        }

        [UnityTest]
        public IEnumerator Jaipur_SignalPolesStandOnTheFootpath()
        {
            PedestrianManager.CountOverride = 0;
            yield return Load("Jaipur");
            var roads = TiffinRush.Routing.RoadNetwork.Instance;
            // Corners with a short side road that bends right after (they used to come out sharp).
            var cam = new GameObject("Corner Cam").AddComponent<Camera>();
            int[] corners = { 287, 388 };
            for (int k = 0; k < corners.Length; k++)
            {
                if (corners[k] >= roads.nodes.Count) continue;
                Vector3 n = roads.nodes[corners[k]];
                cam.transform.position = n + new Vector3(0f, 45f, -12f);
                cam.transform.LookAt(n);
                yield return null;
                UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, cam, $"jaipur_corner_{k + 1}.png");
            }
            Object.Destroy(cam.gameObject);
            int poles = 0;
            foreach (var signal in Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None))
            foreach (Transform approach in signal.transform)
            {
                var pole = approach.Find("Pole");
                if (!pole) continue;
                poles++;
                Vector3 at = pole.position;
                for (int e = 0; e < roads.edges.Count; e++)
                {
                    Vector3 a = roads.nodes[roads.edges[e].x], b = roads.nodes[roads.edges[e].y];
                    Vector3 ab = b - a, ap = at - a;
                    ab.y = 0f;
                    ap.y = 0f;
                    float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                    float off = (ap - ab * t).magnitude;
                    Assert.GreaterOrEqual(off, roads.WidthOf(e) * 0.5f + 0.2f, $"{signal.name} pole stands in road {e}");
                }
            }
            Assert.Greater(poles, 20);

            // Each pole stands ahead of its stop line, so it's in view from the line; dividers stop
            // just past the line, leaving the junction open.
            foreach (var signal in Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None))
            {
                Vector3 c = signal.transform.position;
                for (int i = 0; i < signal.approaches.Length; i++)
                {
                    var approach = signal.transform.Find($"Approach {signal.approaches[i]}");
                    var pole = approach ? approach.Find("Pole") : null;
                    if (!pole) continue;
                    Vector3 d = pole.position - c;
                    d.y = 0f;
                    float along = Vector3.Dot(d, approach.forward);
                    Assert.Less(along, signal.StopAt(i) - 0.9f, $"{signal.name}: the pole is in front of a rider at the stop line");
                    Assert.Greater(along, signal.StopAt(i) - 3f, $"{signal.name}: and close enough to read");
                }
                var dividers = GameObject.Find("Divider Colliders");
                if (!dividers) continue;
                foreach (var col in dividers.GetComponentsInChildren<Collider>())
                {
                    Vector3 q = col.ClosestPoint(c) - c;
                    q.y = 0f;
                    float nearest = float.MaxValue;
                    for (int i = 0; i < signal.approaches.Length; i++) nearest = Mathf.Min(nearest, signal.StopAt(i));
                    Assert.GreaterOrEqual(q.magnitude, nearest - 0.3f, $"{signal.name}: divider reaches past a stop line");
                }
            }

        }

        [UnityTest]
        public IEnumerator Jaipur_PeopleWalkClearOfBuildings()
        {
            PedestrianManager.CountOverride = 60;
            yield return Load("Jaipur");
            var m = PedestrianManager.Instance;
            Assert.IsNotNull(m);
            Assert.AreEqual(60, m.People.Count);
            yield return new WaitForSeconds(3f);
            int clear = 0;
            foreach (var p in m.People)
            {
                bool inBuilding = false;
                foreach (var c in Physics.OverlapSphere(p.transform.position + Vector3.up, 0.2f, ~0, QueryTriggerInteraction.Ignore))
                    if (c.name == "Building") inBuilding = true;
                if (!inBuilding) clear++;
            }
            Assert.GreaterOrEqual(clear, 57, "Footpaths run clear of the buildings");

            // A busy corner.
            Pedestrian someone = m.People[0];
            var cam = new GameObject("Jaipur Street Shot").AddComponent<Camera>();
            cam.transform.position = someone.transform.position - someone.transform.forward * 9f + Vector3.up * 3f + someone.transform.right * 3f;
            cam.transform.LookAt(someone.transform.position + Vector3.up * 1f);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, cam, "pedestrians_jaipur.png");

            // A signalled junction: people round the kerb curves, poles on the footpath.
            var signal = Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None)[0];
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            Vector3 junction = signal.transform.position;
            Vector3 approach = (signal.transform.GetChild(0).position - junction);
            approach.y = 0f;
            approach.Normalize();
            scooter.TeleportTo(junction + approach * 30f + Vector3.up * 0.1f, Quaternion.LookRotation(-approach));
            yield return new WaitForSeconds(6f);
            cam.transform.position = junction + approach * 26f + Vector3.up * 6f;
            cam.transform.LookAt(junction);
            UIScreenshotTests.Capture(TiffinRush.UI.GameUI.Instance, cam, "pedestrians_junction.png");
            Object.Destroy(cam.gameObject);
        }
    }
}
