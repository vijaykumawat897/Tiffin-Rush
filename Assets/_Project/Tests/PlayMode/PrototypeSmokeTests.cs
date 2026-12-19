using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.Tests
{
    /// <summary>
    /// Loads the prototype scene in Play mode and checks the basics work.
    /// Run from Window > General > Test Runner > PlayMode.
    /// </summary>
    public class PrototypeSmokeTests
    {
        const string SceneName = "Prototype";

        IEnumerator LoadScene()
        {
            SceneManager.LoadScene(SceneName);
            yield return null;
            yield return null;
        }

        [UnityTest]
        public IEnumerator Scene_Loads_WithScooterAndDeliveryPoints()
        {
            yield return LoadScene();
            Assert.IsNotNull(Object.FindFirstObjectByType<ScooterController>(), "No scooter in scene");
            Assert.IsNotNull(DeliveryManager.Instance, "No DeliveryManager in scene");
            var points = Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None);
            int restaurants = System.Array.FindAll(points, p => p.kind == DeliveryPointKind.Restaurant).Length;
            Assert.AreEqual(4, restaurants, "Expected 4 restaurants");
            Assert.GreaterOrEqual(points.Length - restaurants, 10, "Expected at least 10 customer addresses");
        }

        [UnityTest]
        public IEnumerator Order_IsOffered_WithinTenSeconds()
        {
            yield return LoadScene();
            var manager = DeliveryManager.Instance;
            float t = 0f;
            while (manager.CurrentState == DeliveryManager.State.WaitingForOrder && t < 10f)
            {
                t += Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(DeliveryManager.State.OrderOffered, manager.CurrentState);
            var order = manager.CurrentOrder;
            Assert.IsNotNull(order.restaurant);
            Assert.IsNotNull(order.customer);
            Assert.Greater(order.pay, 0);
            Assert.Greater(order.timeLimit, 0f);
        }

        [UnityTest]
        public IEnumerator Scooter_RestsOnGround()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            yield return new WaitForSeconds(1f);
            Assert.IsTrue(scooter.IsGrounded, "Scooter should be on the ground");
            Assert.That(scooter.transform.position.y, Is.InRange(-0.1f, 0.3f));
            Assert.Less(scooter.SpeedKmh, 1f, "Scooter should not creep without input");
        }

        [UnityTest]
        public IEnumerator Scooter_Coasts_StraightAndSlowsGently()
        {
            yield return LoadScene();
            var scooter = Object.FindFirstObjectByType<ScooterController>();
            var rb = scooter.GetComponent<Rigidbody>();
            yield return new WaitForFixedUpdate();

            // Push it forward at 36 km/h with a sideways slide, then let go.
            Vector3 startPos = scooter.transform.position;
            rb.linearVelocity = scooter.transform.forward * 10f + scooter.transform.right * 2f;
            for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate(); // ~1 s

            float forward = Vector3.Dot(rb.linearVelocity, scooter.transform.forward);
            float sideways = Mathf.Abs(Vector3.Dot(rb.linearVelocity, scooter.transform.right));
            Assert.That(forward, Is.InRange(7.5f, 10f), "Coasting should lose speed slowly");
            Assert.Less(sideways, 0.2f, "Grip should remove sideways sliding");
            Assert.Greater(Vector3.Distance(startPos, scooter.transform.position), 7f, "Scooter should have moved");
            Assert.IsTrue(scooter.IsGrounded);
        }
    }
}
