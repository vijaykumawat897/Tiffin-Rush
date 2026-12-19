using UnityEngine;
using UnityEngine.Rendering.Universal;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Corner minimap. A top-down orthographic camera follows the scooter and turns with it
    /// (your heading is always "up"). The current pickup or drop-off is a coloured dot; when it
    /// is off the map, an arrow on the map edge points the way. Zooms out a little with speed.
    /// Creates its own camera and render texture, so it needs no setup in the scene.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        [Header("Placement (at 1080p, top-right corner)")]
        public float sizeOnScreen = 300f;
        public float margin = 20f;
        public int textureSize = 512;

        [Header("Zoom: metres from centre to edge")]
        public float idleRange = 45f;
        public float fastRange = 75f;
        public float cameraHeight = 150f;

        [Header("Colours")]
        public Color restaurantColor = new Color(1f, 0.55f, 0.1f);
        public Color customerColor = new Color(0.25f, 0.95f, 0.45f);
        public Color playerColor = Color.white;
        public Color fuelColor = new Color(0.3f, 0.6f, 1f);
        public Color frameColor = new Color(0f, 0f, 0f, 0.75f);

        ScooterController scooter;
        Camera mapCamera;
        RenderTexture mapTexture;
        Texture2D dotTexture;
        Texture2D arrowTexture;
        GUIStyle labelStyle;
        GUIStyle northStyle;
        GUIStyle pumpStyle;
        ScooterFuel fuel;
        float range;

        public Camera MapCamera => mapCamera;

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            range = idleRange;
            dotTexture = MakeCircle(32);
            arrowTexture = MakeArrow(32);
            CreateCamera();
        }

        void OnDestroy()
        {
            if (mapCamera) mapCamera.targetTexture = null;
            if (mapTexture) { mapTexture.Release(); Destroy(mapTexture); }
            if (dotTexture) Destroy(dotTexture);
            if (arrowTexture) Destroy(arrowTexture);
        }

        void CreateCamera()
        {
            mapTexture = new RenderTexture(textureSize, textureSize, 16) { name = "Minimap" };
            mapTexture.Create();

            var go = new GameObject("Minimap Camera");
            go.transform.SetParent(transform, false);
            mapCamera = go.AddComponent<Camera>();
            mapCamera.orthographic = true;
            mapCamera.orthographicSize = range;
            mapCamera.nearClipPlane = 1f;
            mapCamera.farClipPlane = cameraHeight + 50f;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(0.35f, 0.55f, 0.28f);
            mapCamera.targetTexture = mapTexture;
            mapCamera.depth = -10f;

            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        void LateUpdate()
        {
            if (!scooter || !mapCamera) return;
            float speedT = Mathf.Clamp01(scooter.SpeedKmh / scooter.maxSpeedKmh);
            range = Mathf.Lerp(range, Mathf.Lerp(idleRange, fastRange, speedT), Time.deltaTime * 1.5f);
            mapCamera.orthographicSize = range;

            // Look straight down, with the scooter's heading as the top of the map.
            Vector3 p = scooter.transform.position;
            mapCamera.transform.SetPositionAndRotation(p + Vector3.up * cameraHeight,
                Quaternion.Euler(90f, scooter.transform.eulerAngles.y, 0f));
        }

        void OnGUI()
        {
            if (!scooter || !mapTexture) return;
            GUI.depth = 1; // draw under the HUD (pause screen covers the map)
            BuildStyles();

            float scale = Screen.height / 1080f;
            Matrix4x4 baseMatrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            GUI.matrix = baseMatrix;
            float screenW = Screen.width / scale;

            var map = new Rect(screenW - sizeOnScreen - margin, margin, sizeOnScreen, sizeOnScreen);
            Vector2 center = map.center;
            float half = sizeOnScreen / 2f;

            // Frame and map
            var oldColor = GUI.color;
            GUI.color = frameColor;
            GUI.DrawTexture(new Rect(map.x - 4, map.y - 4, map.width + 8, map.height + 8), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.DrawTexture(map, mapTexture, ScaleMode.StretchToFill, false);

            // North marker on the map edge
            Vector3 north = scooter.transform.InverseTransformDirection(Vector3.forward);
            Vector2 northPos = ClampToEdge(new Vector2(north.x, -north.z) * 1000f, half - 14f);
            GUI.Label(new Rect(center.x + northPos.x - 12, center.y + northPos.y - 12, 24, 24), "N", northStyle);

            // Fuel pumps: blue squares on the map; when fuel is low, an edge arrow to the nearest one.
            if (!fuel) fuel = scooter.GetComponent<ScooterFuel>();
            FuelStation nearest = null;
            float nearestDist = float.MaxValue;
            foreach (var station in FuelStation.All)
            {
                Vector3 sl = scooter.transform.InverseTransformDirection(station.transform.position - scooter.transform.position);
                Vector2 sp = new Vector2(sl.x, -sl.z) / range * half;
                if (Mathf.Abs(sp.x) <= half - 10f && Mathf.Abs(sp.y) <= half - 10f)
                {
                    GUI.color = fuelColor;
                    GUI.DrawTexture(new Rect(center.x + sp.x - 9, center.y + sp.y - 9, 18, 18), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUI.Label(new Rect(center.x + sp.x - 9, center.y + sp.y - 10, 18, 20), "F", pumpStyle);
                }
                float d = sl.magnitude;
                if (d < nearestDist) { nearestDist = d; nearest = station; }
            }
            if (fuel && fuel.IsLow && nearest)
            {
                Vector3 nl = scooter.transform.InverseTransformDirection(nearest.transform.position - scooter.transform.position);
                Vector2 np = new Vector2(nl.x, -nl.z) / range * half;
                if (Mathf.Abs(np.x) > half - 10f || Mathf.Abs(np.y) > half - 10f)
                {
                    Vector2 edgePos = ClampToEdge(np, half - 14f);
                    Vector2 at = center + edgePos;
                    GUI.color = fuelColor;
                    GUIUtility.RotateAroundPivot(Mathf.Atan2(edgePos.x, -edgePos.y) * Mathf.Rad2Deg, at * scale);
                    GUI.DrawTexture(new Rect(at.x - 12, at.y - 12, 24, 24), arrowTexture);
                    GUI.matrix = baseMatrix;
                    GUI.color = Color.white;
                }
            }

            // Current target
            var manager = DeliveryManager.Instance;
            DeliveryPoint target = manager ? manager.CurrentTargetPoint : null;
            if (target)
            {
                Color c = target.kind == DeliveryPointKind.Restaurant ? restaurantColor : customerColor;
                Vector3 local = scooter.transform.InverseTransformDirection(target.transform.position - scooter.transform.position);
                Vector2 pos = new Vector2(local.x, -local.z) / range * half;
                float edge = half - 14f;
                bool onMap = Mathf.Abs(pos.x) <= edge && Mathf.Abs(pos.y) <= edge;

                GUI.color = c;
                if (onMap)
                {
                    float pulse = 22f + Mathf.Sin(Time.unscaledTime * 6f) * 3f;
                    GUI.DrawTexture(new Rect(center.x + pos.x - pulse / 2, center.y + pos.y - pulse / 2, pulse, pulse), dotTexture);
                }
                else
                {
                    Vector2 edgePos = ClampToEdge(pos, edge);
                    float angle = Mathf.Atan2(edgePos.x, -edgePos.y) * Mathf.Rad2Deg;
                    Vector2 at = center + edgePos;
                    GUIUtility.RotateAroundPivot(angle, at * scale);
                    GUI.DrawTexture(new Rect(at.x - 14, at.y - 14, 28, 28), arrowTexture);
                    GUI.matrix = baseMatrix;
                }

                string what = target.kind == DeliveryPointKind.Restaurant ? "Pick up" : "Deliver";
                GUI.color = Color.white;
                GUI.Box(new Rect(map.x - 4, map.yMax + 6, map.width + 8, 34), GUIContent.none);
                labelStyle.normal.textColor = c;
                GUI.Label(new Rect(map.x, map.yMax + 6, map.width, 34), $"{what}  {manager.DistanceToTarget:0} m", labelStyle);
            }

            // Player marker: always in the centre, pointing up
            GUI.color = playerColor;
            GUI.DrawTexture(new Rect(center.x - 13, center.y - 13, 26, 26), arrowTexture);
            GUI.color = oldColor;
        }

        static Vector2 ClampToEdge(Vector2 v, float edge)
        {
            float m = Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
            return m < 0.0001f ? Vector2.zero : v * (edge / m);
        }

        void BuildStyles()
        {
            if (labelStyle != null) return;
            labelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter
            };
            northStyle = new GUIStyle(labelStyle) { fontSize = 18 };
            northStyle.normal.textColor = Color.white;
            pumpStyle = new GUIStyle(labelStyle) { fontSize = 14 };
            pumpStyle.normal.textColor = Color.white;
        }

        static Texture2D MakeCircle(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float r = size / 2f - 1f;
            var c = new Vector2(size / 2f - 0.5f, size / 2f - 0.5f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), c);
                // white fill with a dark ring, soft edge
                Color col = d < r - 3f ? Color.white : new Color(0.1f, 0.1f, 0.1f, 1f);
                col.a = Mathf.Clamp01(r - d + 0.5f);
                tex.SetPixel(x, y, col);
            }
            tex.Apply();
            return tex;
        }

        /// <summary>Upward-pointing triangle, white fill with a dark outline (tinted by GUI.color).</summary>
        static Texture2D MakeArrow(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            Vector2 tip = new Vector2(size / 2f, size - 2f), left = new Vector2(3f, 3f), right = new Vector2(size - 3f, 3f);
            Vector2 centroid = (tip + left + right) / 3f;
            const float inner = 0.72f;
            Vector2 iTip = centroid + (tip - centroid) * inner, iLeft = centroid + (left - centroid) * inner, iRight = centroid + (right - centroid) * inner;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                Color col = Color.clear;
                if (InTriangle(p, iTip, iLeft, iRight)) col = Color.white;
                else if (InTriangle(p, tip, left, right)) col = new Color(0.1f, 0.1f, 0.1f, 1f);
                tex.SetPixel(x, y, col);
            }
            tex.Apply();
            return tex;
        }

        static bool InTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(p, a, b), d2 = Cross(p, b, c), d3 = Cross(p, c, a);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        static float Cross(Vector2 p, Vector2 a, Vector2 b) => (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
    }
}
