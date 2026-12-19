using System.Collections.Generic;
using UnityEngine;
using TiffinRush.Core;
using TiffinRush.Vehicle;

namespace TiffinRush.EditorTools
{
    /// <summary>The garage (near the start, so new riders see it) and the scooter's garage parts.</summary>
    public static partial class PrototypeSceneBuilder
    {
        static void BuildGarage(List<Vector3> used)
        {
            // West edge road, just north of the spawn point, on the rider's right.
            const int i = 0, j = 0, side = 2;
            float along = 14f;
            Vector3 pos = EdgePoint(i, j, side, along, 2.5f);
            while (used.Exists(u => Vector3.Distance(u, pos) < 15f) && along < 18f)
            {
                along += 2f;
                pos = EdgePoint(i, j, side, along, 2.5f);
            }
            used.Add(pos);
            BuildGarageAt(pos, Quaternion.LookRotation(-SideNormal(side)));
        }

        /// <summary>The garage by the road (forward = away from the road, towards the plot).</summary>
        static void BuildGarageAt(Vector3 pos, Quaternion rotation)
        {
            var purple = Mat("Garage Purple", new Color(0.45f, 0.28f, 0.75f));
            var grey = Mat("Garage Grey", new Color(0.55f, 0.56f, 0.6f));
            var door = Mat("Garage Door", new Color(0.32f, 0.33f, 0.37f));
            var tyre = Mat("Tyre", new Color(0.08f, 0.08f, 0.08f));
            var ringMat = Mat("Garage Ring", new Color(0.7f, 0.5f, 1f), unlit: true);
            var pole = Mat("Sign Pole", new Color(0.2f, 0.2f, 0.2f));

            var go = new GameObject("Garage - Rush Garage");
            go.transform.SetPositionAndRotation(pos, rotation);
            var t = go.transform;

            var trigger = go.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(8f, 3f, 5f);
            trigger.center = new Vector3(0f, 1.5f, 0f);
            go.AddComponent<GarageZone>().displayName = "Rush Garage";

            // Workshop front on the footpath (forward = towards the block).
            Box("Workshop", t, new Vector3(0f, CurbHeight + 2.6f, 7.2f), new Vector3(11f, 5.2f, 4f), grey);
            Box("Roller Door", t, new Vector3(0f, CurbHeight + 1.9f, 5.17f), new Vector3(7f, 3.8f, 0.06f), door, collider: false);
            for (int k = 0; k < 6; k++)
                Box("Door Slat", t, new Vector3(0f, CurbHeight + 0.5f + k * 0.6f, 5.13f), new Vector3(7f, 0.05f, 0.03f), grey, collider: false);
            Box("Awning", t, new Vector3(0f, 4.2f, 2.6f), new Vector3(11f, 0.3f, 5.2f), purple, collider: false);
            Box("Pillar L", t, new Vector3(-5.2f, 2.1f, 0.4f), new Vector3(0.3f, 4.2f, 0.3f), grey);
            Box("Pillar R", t, new Vector3(5.2f, 2.1f, 0.4f), new Vector3(0.3f, 4.2f, 0.3f), grey);

            // Stack of tyres and a tool cabinet by the door.
            for (int k = 0; k < 4; k++)
                Part(PrimitiveType.Cylinder, "Tyre Stack", t, new Vector3(4.3f, CurbHeight + 0.13f + k * 0.26f, 4.2f), new Vector3(0.9f, 0.12f, 0.9f), tyre);
            Box("Tool Cabinet", t, new Vector3(-4.4f, CurbHeight + 0.75f, 4.4f), new Vector3(1.2f, 1.5f, 0.6f), purple);

            var ring = Prim(PrimitiveType.Cylinder, "Ring", t, new Vector3(0f, 0.02f, 0f), new Vector3(4.5f, 0.01f, 4.5f), ringMat);
            Object.DestroyImmediate(ring.GetComponent<Collider>());

            // Sign board above the awning.
            Box("Sign Board", t, new Vector3(0f, 5.4f, 5.1f), new Vector3(7.5f, 1.3f, 0.2f), purple, collider: false);
            var textGo = new GameObject("Sign Text");
            textGo.transform.SetParent(t, false);
            textGo.transform.localPosition = new Vector3(0f, 5.4f, 4.98f);
            var text = textGo.AddComponent<TextMesh>();
            text.text = "RUSH GARAGE";
            text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 64;
            text.characterSize = 0.1f;
            text.fontStyle = FontStyle.Bold;
            text.color = Color.white;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.font = font;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            Box("Sign Pole", t, new Vector3(-6.2f, 3f, 0.8f), new Vector3(0.2f, 6f, 0.2f), pole);
        }

        /// <summary>Paintable panels and the electric scooter's trim, wired into ScooterSetup.</summary>
        static void AddScooterGarageParts(GameObject root, Transform visual)
        {
            var setup = root.AddComponent<ScooterSetup>();
            var painted = new List<Renderer>();
            foreach (var name in new[] { "Body", "Front Shield" })
            {
                var part = visual.Find(name);
                if (part) painted.Add(part.GetComponent<Renderer>());
            }
            setup.paintedParts = painted.ToArray();

            var trim = new GameObject("Electric Trim").transform;
            trim.SetParent(visual, false);
            var green = Mat("Electric Green", new Color(0.2f, 1f, 0.55f), unlit: true);
            var battery = Mat("Battery Grey", new Color(0.25f, 0.27f, 0.3f));
            Part(PrimitiveType.Cube, "Stripe L", trim, new Vector3(-0.215f, 0.55f, -0.25f), new Vector3(0.02f, 0.08f, 0.86f), green);
            Part(PrimitiveType.Cube, "Stripe R", trim, new Vector3(0.215f, 0.55f, -0.25f), new Vector3(0.02f, 0.08f, 0.86f), green);
            Part(PrimitiveType.Cube, "Battery", trim, new Vector3(0f, 0.3f, -0.15f), new Vector3(0.3f, 0.14f, 0.5f), battery);
            Part(PrimitiveType.Cube, "Shield Bolt", trim, new Vector3(0f, 0.78f, 0.62f), new Vector3(0.1f, 0.22f, 0.02f), green, Quaternion.Euler(-15f, 0f, 20f));
            setup.electricTrim = trim.gameObject;
            trim.gameObject.SetActive(false);
        }
    }
}
