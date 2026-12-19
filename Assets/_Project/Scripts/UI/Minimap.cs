using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Corner minimap. A top-down orthographic camera follows the scooter. By default the map
    /// turns with you (your heading is "up"); Settings can switch it to north-up. The current
    /// pickup or drop-off is a coloured dot, or an arrow on the edge when it is off the map.
    /// Fuel pumps are blue "F" squares; when fuel is low a blue arrow points to the nearest one.
    /// The HUD calls BuildView to place it on screen.
    /// </summary>
    public class Minimap : MonoBehaviour
    {
        [Header("Placement (1080p reference)")]
        public float sizeOnScreen = 300f;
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

        ScooterController scooter;
        ScooterFuel fuel;
        Camera mapCamera;
        RenderTexture mapTexture;
        float range;

        // view
        RectTransform view;
        RectTransform player, targetDot, targetArrow, fuelArrow, north;
        Image targetDotImage, targetArrowImage;
        TextMeshProUGUI label;
        Image labelBack;
        readonly List<RectTransform> pumps = new List<RectTransform>();

        public Camera MapCamera => mapCamera;
        public RectTransform View => view;

        bool NorthUp => GameSettings.MinimapNorthUp;
        float Half => sizeOnScreen / 2f;

        void Start()
        {
            scooter = FindFirstObjectByType<ScooterController>();
            fuel = scooter ? scooter.GetComponent<ScooterFuel>() : null;
            range = idleRange;
            CreateCamera();
            if (view) view.GetComponentInChildren<RawImage>().texture = mapTexture;
        }

        void OnDestroy()
        {
            if (mapCamera) mapCamera.targetTexture = null;
            if (mapTexture) { mapTexture.Release(); Destroy(mapTexture); }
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
            mapCamera.cullingMask &= ~(1 << 5); // never draw UI

            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        /// <summary>Creates the on-screen map in the top-right corner of the given HUD.</summary>
        public void BuildView(RectTransform parent)
        {
            float s = sizeOnScreen;
            view = UIFactory.Rect(parent, "Minimap").Place(UIFactory.TopRight, new Vector2(-24f, -24f), new Vector2(s, s + 48f));

            var frame = UIFactory.Panel(view, "Frame", new Color(0f, 0f, 0f, 0.8f), UIFactory.RoundedSmall);
            frame.rectTransform.Place(UIFactory.TopCenter, new Vector2(0f, 4f), new Vector2(s + 8f, s + 8f));

            var mapArea = UIFactory.Rect(view, "Map").Place(UIFactory.TopCenter, Vector2.zero, new Vector2(s, s));
            mapArea.gameObject.AddComponent<RectMask2D>();
            var raw = mapArea.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = false;
            raw.texture = mapTexture;

            for (int i = 0; i < 6; i++)
            {
                var pump = UIFactory.Panel(mapArea, "Pump", fuelColor, UIFactory.RoundedSmall);
                pump.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(20f, 20f));
                var f = UIFactory.Text(pump.transform, "F", "F", 15f, Color.white, TextAlignmentOptions.Center, true);
                f.rectTransform.Stretch();
                pumps.Add(pump.rectTransform);
            }

            targetDotImage = Marker(mapArea, "Target", UIFactory.Circle, 24f, out targetDot);
            targetArrowImage = Marker(mapArea, "Target Arrow", UIFactory.Arrow, 30f, out targetArrow);
            Marker(mapArea, "Fuel Arrow", UIFactory.Arrow, 24f, out fuelArrow).color = fuelColor;
            Marker(mapArea, "Player", UIFactory.Arrow, 26f, out player).color = playerColor;

            var n = UIFactory.Text(mapArea, "North", "N", 20f, Color.white, TextAlignmentOptions.Center, true);
            n.outlineWidth = 0.25f;
            n.outlineColor = Color.black;
            north = n.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(26f, 26f));

            labelBack = UIFactory.Panel(view, "Label", UIPalette.Panel, UIFactory.RoundedSmall);
            labelBack.rectTransform.Place(UIFactory.BottomCenter, Vector2.zero, new Vector2(s + 8f, 38f));
            label = UIFactory.Text(labelBack.transform, "Text", "", 22f, Color.white, TextAlignmentOptions.Center, true);
            label.rectTransform.Stretch();

            if (mapTexture) raw.texture = mapTexture;
        }

        static Image Marker(Transform parent, string name, Sprite sprite, float size, out RectTransform rt)
        {
            var img = UIFactory.Solid(parent, name, Color.white);
            img.sprite = sprite;
            rt = img.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(size, size));
            return img;
        }

        void LateUpdate()
        {
            if (!scooter || !mapCamera) return;
            float speedT = Mathf.Clamp01(scooter.SpeedKmh / scooter.maxSpeedKmh);
            range = Mathf.Lerp(range, Mathf.Lerp(idleRange, fastRange, speedT), Time.deltaTime * 1.5f);
            mapCamera.orthographicSize = range;

            Vector3 p = scooter.transform.position;
            float yaw = NorthUp ? 0f : scooter.transform.eulerAngles.y;
            mapCamera.transform.SetPositionAndRotation(p + Vector3.up * cameraHeight, Quaternion.Euler(90f, yaw, 0f));

            if (view) UpdateView(p);
        }

        /// <summary>World position to map pixels from the centre (y up).</summary>
        Vector2 ToMap(Vector3 world, Vector3 from)
        {
            Vector3 d = world - from;
            if (!NorthUp) d = Quaternion.Euler(0f, -scooter.transform.eulerAngles.y, 0f) * d;
            return new Vector2(d.x, d.z) / range * Half;
        }

        void UpdateView(Vector3 p)
        {
            float edge = Half - 14f;
            player.localEulerAngles = new Vector3(0f, 0f, NorthUp ? -scooter.transform.eulerAngles.y : 0f);

            north.anchoredPosition = ClampToEdge(ToMap(p + Vector3.forward * 1000f, p), edge);

            // Pumps, and the nearest one for the low-fuel arrow.
            var stations = FuelStation.All;
            FuelStation nearest = null;
            float nearestDist = float.MaxValue;
            for (int i = 0; i < pumps.Count; i++)
            {
                bool shown = false;
                if (i < stations.Count)
                {
                    Vector2 sp = ToMap(stations[i].transform.position, p);
                    shown = Mathf.Abs(sp.x) <= Half - 10f && Mathf.Abs(sp.y) <= Half - 10f;
                    pumps[i].anchoredPosition = sp;
                }
                pumps[i].gameObject.SetActive(shown);
            }
            foreach (var station in stations)
            {
                float d = (station.transform.position - p).sqrMagnitude;
                if (d < nearestDist) { nearestDist = d; nearest = station; }
            }
            bool fuelArrowOn = false;
            if (fuel && fuel.IsLow && nearest)
            {
                Vector2 np = ToMap(nearest.transform.position, p);
                if (Mathf.Abs(np.x) > Half - 10f || Mathf.Abs(np.y) > Half - 10f)
                {
                    PointArrow(fuelArrow, ClampToEdge(np, edge));
                    fuelArrowOn = true;
                }
            }
            fuelArrow.gameObject.SetActive(fuelArrowOn);

            // Current target
            var manager = DeliveryManager.Instance;
            DeliveryPoint target = manager ? manager.CurrentTargetPoint : null;
            targetDot.gameObject.SetActive(false);
            targetArrow.gameObject.SetActive(false);
            labelBack.gameObject.SetActive(target);
            if (!target) return;

            Color c = target.kind == DeliveryPointKind.Restaurant ? restaurantColor : customerColor;
            Vector2 pos = ToMap(target.transform.position, p);
            if (Mathf.Abs(pos.x) <= edge && Mathf.Abs(pos.y) <= edge)
            {
                float pulse = 24f + Mathf.Sin(Time.unscaledTime * 6f) * 3f;
                targetDot.gameObject.SetActive(true);
                targetDot.anchoredPosition = pos;
                targetDot.sizeDelta = new Vector2(pulse, pulse);
                targetDotImage.color = c;
            }
            else
            {
                targetArrow.gameObject.SetActive(true);
                PointArrow(targetArrow, ClampToEdge(pos, edge));
                targetArrowImage.color = c;
            }

            string what = target.kind == DeliveryPointKind.Restaurant ? "Pick up" : "Deliver";
            label.text = $"{what}  {UIFormat.Distance(manager.DistanceToTarget)}";
            label.color = c;
        }

        static void PointArrow(RectTransform arrow, Vector2 at)
        {
            arrow.anchoredPosition = at;
            arrow.localEulerAngles = new Vector3(0f, 0f, -Mathf.Atan2(at.x, at.y) * Mathf.Rad2Deg);
        }

        static Vector2 ClampToEdge(Vector2 v, float edge)
        {
            float m = Mathf.Max(Mathf.Abs(v.x), Mathf.Abs(v.y));
            return m < 0.0001f ? Vector2.zero : v * (edge / m);
        }
    }
}
