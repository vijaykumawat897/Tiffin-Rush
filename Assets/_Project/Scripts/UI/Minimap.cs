using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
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
        public Color garageColor = new Color(0.55f, 0.35f, 0.85f);
        public Color waypointColor = new Color(1f, 0.92f, 0.35f);
        public Color routeColor = new Color(0.25f, 0.62f, 1f);
        public float routeWidth = 7f;

        ScooterController scooter;
        ScooterFuel fuel;
        Camera mapCamera;
        RenderTexture mapTexture;
        float range;

        // view
        RectTransform view;
        RectTransform player, targetDot, targetArrow, fuelArrow, north, orderDot;
        Image targetDotImage, targetArrowImage;
        TextMeshProUGUI label;
        Image labelBack;
        readonly List<RectTransform> pumps = new List<RectTransform>();
        RectTransform garageMarker;
        readonly List<RectTransform> routeSegments = new List<RectTransform>();
        readonly List<RectTransform> routeJoints = new List<RectTransform>();
        RectTransform routeLayer;
        Image turnBack;
        TextMeshProUGUI turnText;
        const int MaxRouteSegments = 40;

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
            MapCameraFog.KeepClear(mapCamera);
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(0.35f, 0.55f, 0.28f);
            mapCamera.targetTexture = mapTexture;
            mapCamera.depth = -10f;
            mapCamera.cullingMask &= ~(1 << 5); // never draw UI
            int vehicles = LayerMask.NameToLayer("Vehicles");
            if (vehicles >= 0) mapCamera.cullingMask &= ~(1 << vehicles); // a map, not a radar: no cars, no scooter

            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        /// <summary>Creates the on-screen map in the top-right corner of the given HUD.</summary>
        public void BuildView(RectTransform parent)
        {
            float s = sizeOnScreen;
            view = UIFactory.Rect(parent, "Minimap").Place(UIFactory.TopRight, new Vector2(-24f, -24f), new Vector2(s, s + 92f));

            var frame = UIFactory.Panel(view, "Frame", new Color(0f, 0f, 0f, 0.8f), UIFactory.RoundedSmall);
            frame.rectTransform.Place(UIFactory.TopCenter, new Vector2(0f, 4f), new Vector2(s + 8f, s + 8f));

            var mapArea = UIFactory.Rect(view, "Map").Place(UIFactory.TopCenter, Vector2.zero, new Vector2(s, s));
            mapArea.gameObject.AddComponent<RectMask2D>();
            var raw = mapArea.gameObject.AddComponent<RawImage>();
            raw.raycastTarget = true; // click to open the city map
            raw.texture = mapTexture;
            var open = mapArea.gameObject.AddComponent<Button>();
            open.transition = Selectable.Transition.None;
            open.navigation = new Navigation { mode = Navigation.Mode.None };
            open.onClick.AddListener(() => GameFlow.Instance?.OpenMap());

            // GPS route, under all markers.
            routeLayer = UIFactory.Rect(mapArea, "Route").Place(UIFactory.Center, Vector2.zero, Vector2.zero);
            for (int i = 0; i < MaxRouteSegments; i++)
            {
                var seg = UIFactory.Solid(routeLayer, "Segment", routeColor).rectTransform;
                seg.pivot = new Vector2(0f, 0.5f);
                seg.anchorMin = seg.anchorMax = new Vector2(0.5f, 0.5f);
                routeSegments.Add(seg);
                var joint = UIFactory.Solid(routeLayer, "Joint", routeColor);
                joint.sprite = UIFactory.Circle;
                joint.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(routeWidth, routeWidth));
                routeJoints.Add(joint.rectTransform);
            }

            for (int i = 0; i < 6; i++)
            {
                var pump = UIFactory.Panel(mapArea, "Pump", fuelColor, UIFactory.RoundedSmall);
                pump.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(20f, 20f));
                var f = UIFactory.Text(pump.transform, "F", "F", 15f, Color.white, TextAlignmentOptions.Center, true);
                f.rectTransform.Stretch();
                pumps.Add(pump.rectTransform);
            }

            var garage = UIFactory.Panel(mapArea, "Garage", garageColor, UIFactory.RoundedSmall);
            garage.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(22f, 22f));
            var g = UIFactory.Text(garage.transform, "G", "G", 15f, Color.white, TextAlignmentOptions.Center, true);
            g.rectTransform.Stretch();
            garageMarker = garage.rectTransform;

            targetDotImage = Marker(mapArea, "Target", UIFactory.Circle, 24f, out targetDot);
            targetArrowImage = Marker(mapArea, "Target Arrow", UIFactory.Arrow, 30f, out targetArrow);
            Marker(mapArea, "Order Dot", UIFactory.Circle, 16f, out orderDot);
            Marker(mapArea, "Fuel Arrow", UIFactory.Arrow, 24f, out fuelArrow).color = fuelColor;
            Marker(mapArea, "Player", UIFactory.Arrow, 26f, out player).color = playerColor;

            var n = UIFactory.Text(mapArea, "North", "N", 20f, Color.white, TextAlignmentOptions.Center, true);
            n.outlineWidth = 0.25f;
            n.outlineColor = Color.black;
            north = n.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(26f, 26f));

            labelBack = UIFactory.Panel(view, "Label", UIPalette.Panel, UIFactory.RoundedSmall);
            labelBack.rectTransform.Place(UIFactory.TopCenter, new Vector2(0f, -s - 6f), new Vector2(s + 8f, 38f));
            labelBack.gameObject.SetActive(false); // the distance lives on the phone and the order card
            label = UIFactory.Text(labelBack.transform, "Text", "", 22f, Color.white, TextAlignmentOptions.Center, true);
            label.rectTransform.Stretch();

            turnBack = UIFactory.Panel(view, "Turn", UIPalette.Panel, UIFactory.RoundedSmall);
            turnBack.rectTransform.Place(UIFactory.TopCenter, new Vector2(0f, -s - 6f), new Vector2(s + 8f, 40f));
            turnText = UIFactory.Text(turnBack.transform, "Text", "", 22f, Color.white, TextAlignmentOptions.Center, true);
            turnText.rectTransform.Stretch(10f, 0f, 10f, 0f);

            var hint = UIFactory.Panel(mapArea, "Map Hint", new Color(0f, 0f, 0f, 0.6f), UIFactory.RoundedSmall);
            hint.rectTransform.Place(UIFactory.BottomLeft, new Vector2(6f, 6f), new Vector2(96f, 26f));
            var hintText = UIFactory.Text(hint.transform, "Text", UIFormat.Colored("M", UIPalette.Yellow) + "  Map", 16f, Color.white, TextAlignmentOptions.Center, true);
            hintText.rectTransform.Stretch();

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

            if (garageMarker)
            {
                bool shown = false;
                if (GarageZone.Instance)
                {
                    Vector2 gp = ToMap(GarageZone.Instance.transform.position, p);
                    shown = Mathf.Abs(gp.x) <= Half - 10f && Mathf.Abs(gp.y) <= Half - 10f;
                    garageMarker.anchoredPosition = gp;
                }
                garageMarker.gameObject.SetActive(shown);
            }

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

            // Where the GPS is heading: a waypoint from the city map, or the order.
            var manager = DeliveryManager.Instance;
            var gps = GpsNavigator.Instance;
            DeliveryPoint target = manager ? manager.CurrentTargetPoint : null;
            bool waypoint = gps && gps.HasWaypoint;
            bool hasNav = waypoint || target;
            Vector3 navPos = waypoint ? gps.WaypointPosition : target ? target.transform.position : p;
            Color orderColor = target && target.kind == DeliveryPointKind.Restaurant ? restaurantColor : customerColor;

            targetDot.gameObject.SetActive(false);
            targetArrow.gameObject.SetActive(false);
            UpdateRoute(p, hasNav, navPos);

            // While a waypoint leads, the order still shows as a small dot when on screen.
            bool orderOn = false;
            if (waypoint && target)
            {
                Vector2 op = ToMap(target.transform.position, p);
                orderOn = Mathf.Abs(op.x) <= edge && Mathf.Abs(op.y) <= edge;
                orderDot.anchoredPosition = op;
                orderDot.GetComponent<Image>().color = orderColor;
            }
            orderDot.gameObject.SetActive(orderOn);
            if (!hasNav) return;

            Color c = waypoint ? waypointColor : orderColor;
            Vector2 pos = ToMap(navPos, p);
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

            if (waypoint)
            {
                float d = gps.RouteDistance >= 0f ? gps.RouteDistance : Vector3.Distance(p, navPos);
                label.text = $"To {gps.WaypointName}  {UIFormat.Distance(d)}";
            }
            else
            {
                string what = target.kind == DeliveryPointKind.Restaurant ? "Pick up" : "Deliver";
                label.text = $"{what}  {UIFormat.Distance(GpsNavigator.DistanceOr(manager.DistanceToTarget))}";
            }
            label.color = c;
        }

        void UpdateRoute(Vector3 p, bool hasTarget, Vector3 end)
        {
            var gps = GpsNavigator.Instance;
            bool show = hasTarget && gps && gps.HasRoute;
            int used = 0;
            if (show)
            {
                var route = gps.Route;
                // Start the line at the scooter, then follow the road points, then hop to the address.
                Vector2 prev = Vector2.zero;
                for (int i = 0; i <= route.Count && used < MaxRouteSegments; i++)
                {
                    Vector2 next = i < route.Count ? ToMap(route[i], p) : ToMap(end, p);
                    Vector2 d = next - prev;
                    float len = d.magnitude;
                    if (len > 0.5f)
                    {
                        var seg = routeSegments[used];
                        seg.gameObject.SetActive(true);
                        seg.anchoredPosition = prev;
                        seg.sizeDelta = new Vector2(len, routeWidth);
                        seg.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
                        routeJoints[used].gameObject.SetActive(true);
                        routeJoints[used].anchoredPosition = next;
                        used++;
                    }
                    prev = next;
                }
            }
            for (int i = used; i < MaxRouteSegments; i++)
            {
                routeSegments[i].gameObject.SetActive(false);
                routeJoints[i].gameObject.SetActive(false);
            }

            var hint = show ? gps.NextTurn : default;
            turnBack.gameObject.SetActive(show && hint.kind != TurnKind.None);
            if (!turnBack.gameObject.activeSelf) return;
            string distance = UIFormat.Distance(Mathf.Max(0f, hint.distance));
            switch (hint.kind)
            {
                case TurnKind.Left: turnText.text = hint.distance < 8f ? "Turn left now" : $"Turn left in {distance}"; break;
                case TurnKind.Right: turnText.text = hint.distance < 8f ? "Turn right now" : $"Turn right in {distance}"; break;
                case TurnKind.TurnAround: turnText.text = UIFormat.Colored("Turn around", UIPalette.Yellow); break;
                case TurnKind.Arrive: turnText.text = $"Arrive in {distance}"; break;
                default: turnText.text = $"Straight {distance}"; break;
            }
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
