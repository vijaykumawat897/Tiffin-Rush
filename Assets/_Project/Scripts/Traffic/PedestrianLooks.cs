using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TiffinRush.Traffic
{
    /// <summary>
    /// Builds placeholder people out of boxes and spheres: shirt or kurta, trousers or a long
    /// kurta/saree, skin, hair. Colours come from small palettes, with one shared material per
    /// colour so they batch.
    /// </summary>
    public class PedestrianLooks
    {
        static readonly Color[] Tops =
        {
            new Color(0.85f, 0.20f, 0.20f), new Color(0.95f, 0.60f, 0.10f), new Color(0.20f, 0.50f, 0.85f),
            new Color(0.95f, 0.95f, 0.92f), new Color(0.30f, 0.60f, 0.35f), new Color(0.60f, 0.25f, 0.60f),
            new Color(0.95f, 0.80f, 0.20f), new Color(0.90f, 0.45f, 0.60f), new Color(0.35f, 0.35f, 0.40f),
            new Color(0.10f, 0.55f, 0.55f)
        };
        static readonly Color[] Bottoms =
        {
            new Color(0.15f, 0.20f, 0.35f), new Color(0.12f, 0.12f, 0.13f), new Color(0.62f, 0.55f, 0.40f),
            new Color(0.92f, 0.92f, 0.88f), new Color(0.40f, 0.40f, 0.42f)
        };
        static readonly Color[] Skins =
        {
            new Color(0.78f, 0.57f, 0.42f), new Color(0.66f, 0.46f, 0.32f),
            new Color(0.55f, 0.37f, 0.25f), new Color(0.85f, 0.66f, 0.50f)
        };
        static readonly Color[] Hairs =
        {
            new Color(0.07f, 0.06f, 0.05f), new Color(0.07f, 0.06f, 0.05f), new Color(0.18f, 0.12f, 0.08f),
            new Color(0.62f, 0.62f, 0.62f)
        };

        readonly Material source;
        readonly Dictionary<Color, Material> materials = new Dictionary<Color, Material>();
        readonly Mesh cube, sphere;
        readonly int layer;

        public PedestrianLooks(Material baseMaterial)
        {
            source = baseMaterial;
            if (!source)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                source = new Material(shader);
            }
            cube = BuiltIn(PrimitiveType.Cube);
            sphere = BuiltIn(PrimitiveType.Sphere);
            layer = LayerMask.NameToLayer("Vehicles");
        }

        static Mesh BuiltIn(PrimitiveType type)
        {
            var temp = GameObject.CreatePrimitive(type);
            var mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            return mesh;
        }

        Material Tint(Color c)
        {
            if (materials.TryGetValue(c, out var m)) return m;
            m = new Material(source) { name = "Pedestrian " + materials.Count };
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            else m.color = c;
            materials[c] = m;
            return m;
        }

        public Pedestrian Build(Transform parent, int index)
        {
            var root = new GameObject("Pedestrian " + index);
            root.transform.SetParent(parent, false);
            if (layer >= 0) root.layer = layer;
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.radius = 0.28f;
            capsule.height = 1.7f;
            capsule.center = new Vector3(0f, 0.85f, 0f);

            Color top = Tops[Random.Range(0, Tops.Length)];
            Color bottom = Bottoms[Random.Range(0, Bottoms.Length)];
            Color skin = Skins[Random.Range(0, Skins.Length)];
            Color hair = Hairs[Random.Range(0, Hairs.Length)];
            bool longTop = Random.value < 0.4f; // kurta or saree down to the knees
            float scale = Random.Range(0.92f, 1.06f);

            var figure = Node("Figure", root.transform, Vector3.zero);
            figure.localScale = Vector3.one * scale;
            var legL = Node("Leg L", figure, new Vector3(-0.1f, 0.86f, 0f));
            var legR = Node("Leg R", figure, new Vector3(0.1f, 0.86f, 0f));
            Part(cube, legL, new Vector3(0f, -0.43f, 0f), new Vector3(0.14f, 0.86f, 0.16f), Tint(bottom), false);
            Part(cube, legR, new Vector3(0f, -0.43f, 0f), new Vector3(0.14f, 0.86f, 0.16f), Tint(bottom), false);
            if (longTop) Part(cube, figure, new Vector3(0f, 1.0f, 0f), new Vector3(0.42f, 0.92f, 0.26f), Tint(top), true);
            else Part(cube, figure, new Vector3(0f, 1.16f, 0f), new Vector3(0.40f, 0.60f, 0.22f), Tint(top), true);
            Part(sphere, figure, new Vector3(0f, 1.6f, 0f), new Vector3(0.24f, 0.26f, 0.24f), Tint(skin), false);
            Part(sphere, figure, new Vector3(0f, 1.68f, -0.02f), new Vector3(0.25f, 0.15f, 0.25f), Tint(hair), false);
            var armL = Node("Arm L", figure, new Vector3(-0.26f, 1.42f, 0f));
            var armR = Node("Arm R", figure, new Vector3(0.26f, 1.42f, 0f));
            Color sleeve = Random.value < 0.5f ? top : skin;
            Part(cube, armL, new Vector3(0f, -0.3f, 0f), new Vector3(0.1f, 0.6f, 0.12f), Tint(sleeve), false);
            Part(cube, armR, new Vector3(0f, -0.3f, 0f), new Vector3(0.1f, 0.6f, 0.12f), Tint(sleeve), false);

            var person = root.AddComponent<Pedestrian>();
            person.SetParts(figure, legL, legR, armL, armR);
            return person;
        }

        Transform Node(string name, Transform parent, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            if (layer >= 0) t.gameObject.layer = layer;
            return t;
        }

        void Part(Mesh mesh, Transform parent, Vector3 at, Vector3 size, Material material, bool shadow)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.transform.localScale = size;
            if (layer >= 0) go.layer = layer;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = shadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
        }
    }
}
