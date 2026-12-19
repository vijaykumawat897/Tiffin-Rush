using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using TiffinRush.Core;
using TiffinRush.Delivery;
using TiffinRush.Routing;
using TiffinRush.Vehicle;

namespace TiffinRush.UI
{
    /// <summary>
    /// Full-screen city map (M, or click the minimap). Shows the whole town north-up with
    /// restaurants, pumps and the garage. Pick a place from the list or click the map (a place
    /// or any road) and the GPS routes there; right-click or "Clear route" goes back to the order.
    /// </summary>
    public class CityMapView
    {
        public readonly UIScreen Screen;
        public Selectable FirstButton => placeButtons.Count > 0 ? placeButtons[0] : backButton;

        public const float MapSize = 900f;
        const int MaxRouteSegments = 120;

        /// <summary>A named spot the rider can navigate to.</summary>
        public struct Place
        {
            public string name;
            public string kind;   // "Restaurant", "Fuel", "Garage"
            public Vector3 position;
            public Color color;
        }

        static readonly Color RestaurantColor = new Color(1f, 0.6f, 0.15f);
        static readonly Color FuelColor = new Color(0.3f, 0.6f, 1f);
        static readonly Color GarageColor = new Color(0.55f, 0.35f, 0.85f);
        static readonly Color PinColor = new Color(1f, 0.92f, 0.35f);

        readonly RectTransform mapRect, markerLayer, routeLayer, listColumn;
        readonly RawImage mapImage;
        readonly TextMeshProUGUI routeInfo, orderInfo;
        readonly Button clearButton, backButton;
        readonly RectTransform playerArrow, pin, orderDot;
        readonly Image orderDotImage;
        readonly List<RectTransform> routeSegments = new List<RectTransform>();
        readonly List<RectTransform> routeJoints = new List<RectTransform>();
        readonly List<Button> placeButtons = new List<Button>();
        readonly List<GameObject> placeMarkers = new List<GameObject>();
        readonly List<Place> places = new List<Place>();
        readonly List<Vector3> scratchRoute = new List<Vector3>();

        Camera mapCamera;
        RenderTexture texture;
        Vector3 center;
        float half = 160f;

        public IReadOnlyList<Place> Places => places;

        public CityMapView(RectTransform parent)
        {
            Screen = MenuParts.Overlay(parent, "City Map", new Color(0f, 0f, 0f, 0.75f), out var root);
            var card = MenuParts.Card(root, new Vector2(1680f, 1000f));

            // Map on the left.
            var frame = UIFactory.Panel(card, "Map Frame", Color.black, UIFactory.RoundedSmall).rectTransform;
            frame.Place(UIFactory.TopLeft, new Vector2(46f, -46f), new Vector2(MapSize + 8f, MapSize + 8f));
            mapRect = UIFactory.Rect(card, "Map").Place(UIFactory.TopLeft, new Vector2(50f, -50f), new Vector2(MapSize, MapSize));
            mapRect.gameObject.AddComponent<RectMask2D>();
            mapImage = mapRect.gameObject.AddComponent<RawImage>();
            mapImage.color = Color.white;
            mapImage.raycastTarget = true;
            mapRect.gameObject.AddComponent<MapClickHandler>().Clicked = ClickMap;

            routeLayer = UIFactory.Rect(mapRect, "Route").Place(UIFactory.Center, Vector2.zero, Vector2.zero);
            for (int i = 0; i < MaxRouteSegments; i++)
            {
                var seg = UIFactory.Solid(routeLayer, "Segment", new Color(0.25f, 0.62f, 1f)).rectTransform;
                seg.pivot = new Vector2(0f, 0.5f);
                seg.anchorMin = seg.anchorMax = new Vector2(0.5f, 0.5f);
                routeSegments.Add(seg);
                var joint = UIFactory.Solid(routeLayer, "Joint", new Color(0.25f, 0.62f, 1f));
                joint.sprite = UIFactory.Circle;
                joint.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(9f, 9f));
                routeJoints.Add(joint.rectTransform);
            }
            markerLayer = UIFactory.Rect(mapRect, "Markers").Place(UIFactory.Center, Vector2.zero, Vector2.zero);

            orderDotImage = UIFactory.Solid(mapRect, "Order", Color.white);
            orderDotImage.sprite = UIFactory.Circle;
            orderDot = orderDotImage.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(26f, 26f));

            var pinImage = UIFactory.Solid(mapRect, "Pin", PinColor);
            pinImage.sprite = UIFactory.MakeCircleSprite(64, true);
            pin = pinImage.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(40f, 40f));

            var arrow = UIFactory.Solid(mapRect, "Player", Color.white);
            arrow.sprite = UIFactory.Arrow;
            playerArrow = arrow.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(30f, 30f));

            var nBack = UIFactory.Panel(mapRect, "North", new Color(0f, 0f, 0f, 0.6f), UIFactory.RoundedSmall);
            nBack.rectTransform.Place(UIFactory.TopLeft, new Vector2(12f, -12f), new Vector2(36f, 36f));
            var n = UIFactory.Text(nBack.transform, "N", "N", 24f, Color.white, TextAlignmentOptions.Center, true);
            n.rectTransform.Stretch();

            // Side panel on the right.
            const float sideX = 1000f;
            var title = UIFactory.Text(card, "Title", "CITY MAP", 44f, UIPalette.Text, bold: true);
            title.rectTransform.TopStrip(40f, 54f, sideX, 40f);
            var help = UIFactory.Text(card, "Help",
                "Pick a place, or click any road on the map.\nRight-click clears the route.", 20f, UIPalette.TextDim);
            help.textWrappingMode = TextWrappingModes.Normal;
            help.rectTransform.TopStrip(100f, 56f, sideX + 2f, 40f);

            orderInfo = UIFactory.Text(card, "Order", "", 20f, UIPalette.Text);
            orderInfo.rectTransform.TopStrip(166f, 28f, sideX + 2f, 40f);

            var listHead = UIFactory.Text(card, "Places", "PLACES", 18f, UIPalette.TextDim, bold: true);
            listHead.rectTransform.TopStrip(212f, 26f, sideX + 2f, 40f);
            listColumn = UIFactory.Rect(card, "List").Place(UIFactory.TopLeft, new Vector2(sideX, -244f), new Vector2(640f, 0f));
            UIFactory.Column(listColumn, 8f);
            listColumn.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            routeInfo = UIFactory.Text(card, "Route", "", 22f, PinColor, bold: true);
            routeInfo.textWrappingMode = TextWrappingModes.Normal;
            routeInfo.rectTransform.Place(UIFactory.BottomLeft, new Vector2(sideX + 2f, 118f), new Vector2(640f, 60f));

            clearButton = UIFactory.Button(card, "Clear route", ClearRoute, 22f);
            clearButton.GetComponent<RectTransform>().Place(UIFactory.BottomLeft, new Vector2(sideX, 46f), new Vector2(240f, 60f));
            backButton = UIFactory.Button(card, "Ride  (M / Esc)", () => GameFlow.Instance?.CloseMap(), 24f, true);
            backButton.GetComponent<RectTransform>().Place(UIFactory.BottomLeft, new Vector2(sideX + 256f, 46f), new Vector2(384f, 60f));
        }

        // ------------------------------------------------------------------ Open / close

        public void Open()
        {
            EnsureCamera();
            if (mapCamera) mapCamera.enabled = true;
            CollectPlaces();
            BuildPlaceWidgets();
            Tick();
        }

        public void Close()
        {
            if (mapCamera) mapCamera.enabled = false;
        }

        void EnsureCamera()
        {
            var roads = RoadNetwork.Instance;
            if (roads && roads.nodes.Count > 0)
            {
                Vector3 min = roads.nodes[0], max = roads.nodes[0];
                foreach (var node in roads.nodes)
                {
                    min = Vector3.Min(min, node);
                    max = Vector3.Max(max, node);
                }
                center = (min + max) * 0.5f;
                half = Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f + 18f;
            }
            if (mapCamera) return;

            texture = new RenderTexture(1024, 1024, 16) { name = "City Map" };
            texture.Create();
            var go = new GameObject("City Map Camera");
            mapCamera = go.AddComponent<Camera>();
            mapCamera.orthographic = true;
            mapCamera.orthographicSize = half;
            mapCamera.nearClipPlane = 1f;
            mapCamera.farClipPlane = 400f;
            mapCamera.clearFlags = CameraClearFlags.SolidColor;
            mapCamera.backgroundColor = new Color(0.35f, 0.55f, 0.28f);
            mapCamera.targetTexture = texture;
            mapCamera.depth = -11f;
            mapCamera.cullingMask &= ~(1 << 5);
            int vehicles = LayerMask.NameToLayer("Vehicles");
            if (vehicles >= 0) mapCamera.cullingMask &= ~(1 << vehicles);
            var data = go.AddComponent<UniversalAdditionalCameraData>();
            data.renderShadows = false;
            data.renderPostProcessing = false;
            go.transform.SetPositionAndRotation(center + Vector3.up * 300f, Quaternion.Euler(90f, 0f, 0f));
            mapCamera.enabled = false;
            mapImage.texture = texture;
        }

        void CollectPlaces()
        {
            places.Clear();
            var points = UnityEngine.Object.FindObjectsByType<DeliveryPoint>(FindObjectsSortMode.None);
            var restaurants = new List<DeliveryPoint>();
            foreach (var p in points)
                if (p.kind == DeliveryPointKind.Restaurant) restaurants.Add(p);
            restaurants.Sort((a, b) => string.CompareOrdinal(a.displayName, b.displayName));
            foreach (var r in restaurants)
                places.Add(new Place { name = r.displayName, kind = "Restaurant", position = r.transform.position, color = RestaurantColor });
            foreach (var f in FuelStation.All)
                places.Add(new Place { name = f.displayName, kind = "Fuel", position = f.transform.position, color = FuelColor });
            if (GarageZone.Instance)
                places.Add(new Place { name = GarageZone.Instance.displayName, kind = "Garage", position = GarageZone.Instance.transform.position, color = GarageColor });
        }

        void BuildPlaceWidgets()
        {
            foreach (var b in placeButtons) UnityEngine.Object.Destroy(b.gameObject);
            foreach (var m in placeMarkers) UnityEngine.Object.Destroy(m);
            placeButtons.Clear();
            placeMarkers.Clear();

            var scooter = UnityEngine.Object.FindFirstObjectByType<ScooterController>();
            var roads = RoadNetwork.Instance;
            // Rows shrink to fit bigger cities (the list has about 578 px above the route line).
            float rowHeight = Mathf.Clamp(586f / Mathf.Max(1, places.Count) - 8f, 36f, 54f);
            bool compact = rowHeight < 46f;
            // Map labels: every marker first, then name tags placed where they overlap nothing.
            var taken = new List<Rect>();
            foreach (var p in places) taken.Add(new Rect(ToMap(p.position) - new Vector2(13f, 13f), new Vector2(26f, 26f)));
            for (int i = 0; i < places.Count; i++)
            {
                var place = places[i];
                int index = i;

                // List entry with road distance.
                string distance = "";
                if (scooter && roads)
                {
                    float d = roads.Plan(scooter.transform.position, place.position, scratchRoute);
                    if (d >= 0f) distance = UIFormat.Distance(d);
                }
                string kindLabel = place.kind == "Restaurant" ? "Food" : place.kind;
                var button = MenuParts.AddButton(listColumn, "", () => NavigateTo(index), false, rowHeight);
                var label = button.Label();
                label.alignment = TextAlignmentOptions.Left;
                label.fontSize = compact ? 18f : 21f;
                label.text = $"{place.name}   {UIFormat.Colored(kindLabel, UIPalette.TextDim)}";
                label.rectTransform.Stretch(46f, 0f, 120f, 0f);
                var swatch = UIFactory.Panel(button.transform, "Swatch", place.color, UIFactory.RoundedSmall);
                swatch.rectTransform.Place(new Vector2(0f, 0.5f), new Vector2(16f, 0f), new Vector2(18f, 18f));
                var dist = UIFactory.Text(button.transform, "Distance", distance, compact ? 17f : 20f, UIPalette.TextDim, TextAlignmentOptions.Right);
                dist.rectTransform.Stretch(12f, 0f, 16f, 0f);
                placeButtons.Add(button);

                // Marker and name on the map.
                var marker = UIFactory.Panel(markerLayer, place.name, place.color, UIFactory.RoundedSmall);
                marker.rectTransform.Place(UIFactory.Center, ToMap(place.position), new Vector2(24f, 24f));
                string letter = place.kind == "Fuel" ? "F" : place.kind == "Garage" ? "G" : "";
                if (letter.Length > 0)
                {
                    var t = UIFactory.Text(marker.transform, "Letter", letter, 16f, Color.white, TextAlignmentOptions.Center, true);
                    t.rectTransform.Stretch();
                }
                else marker.sprite = UIFactory.Circle;
                // Name on a dark tag beside the marker: right if it fits, else left, else no tag
                // (the list still names it). Never off the map, never over another label.
                var tag = UIFactory.Panel(marker.transform, "Name Tag", new Color(0f, 0f, 0f, 0.68f), UIFactory.RoundedSmall);
                var name = UIFactory.Text(tag.transform, "Name", place.name, 16f, Color.white, TextAlignmentOptions.Center, true);
                float width = name.GetPreferredValues(place.name, 400f, 30f).x + 16f;
                Vector2 m = ToMap(place.position);
                var right = new Rect(m.x + 17f, m.y - 12f, width, 24f);
                var left = new Rect(m.x - 17f - width, m.y - 12f, width, 24f);
                bool rightFree = FitsLabel(right, taken, i), leftFree = FitsLabel(left, taken, i);
                bool leftSide = !rightFree && leftFree;
                if (!rightFree && !leftFree) tag.gameObject.SetActive(false);
                else taken.Add(leftSide ? left : right);
                var tagRt = tag.rectTransform;
                tagRt.anchorMin = tagRt.anchorMax = new Vector2(leftSide ? 0f : 1f, 0.5f);
                tagRt.pivot = new Vector2(leftSide ? 1f : 0f, 0.5f);
                tagRt.anchoredPosition = new Vector2(leftSide ? -5f : 5f, 0f);
                tagRt.sizeDelta = new Vector2(width, 24f);
                name.rectTransform.Stretch();
                placeMarkers.Add(marker.gameObject);
            }
        }

        /// <summary>A label rect fits if it stays on the map and touches no marker but its own, and no other label.</summary>
        bool FitsLabel(Rect r, List<Rect> taken, int ownMarker)
        {
            float h = MapSize * 0.5f;
            if (r.xMin < -h + 2f || r.xMax > h - 2f || r.yMin < -h + 2f || r.yMax > h - 2f) return false;
            for (int k = 0; k < taken.Count; k++)
                if (k != ownMarker && taken[k].Overlaps(r)) return false;
            return true;
        }

        // ------------------------------------------------------------------ Navigation

        public void NavigateTo(int placeIndex)
        {
            if (placeIndex < 0 || placeIndex >= places.Count) return;
            var place = places[placeIndex];
            GpsNavigator.Instance?.SetWaypoint(place.position, place.name);
            Tick();
        }

        void ClearRoute()
        {
            GpsNavigator.Instance?.ClearWaypoint();
            Tick();
        }

        /// <summary>A click on the map at a map-local point (centre = 0,0).</summary>
        public void ClickMap(Vector2 local, PointerEventData.InputButton button)
        {
            if (button == PointerEventData.InputButton.Right)
            {
                ClearRoute();
                return;
            }

            // A place near the click wins.
            int best = -1;
            float bestDistance = 30f;
            for (int i = 0; i < places.Count; i++)
            {
                float d = Vector2.Distance(ToMap(places[i].position), local);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best >= 0)
            {
                NavigateTo(best);
                return;
            }

            // Otherwise the nearest road.
            var roads = RoadNetwork.Instance;
            Vector3 world = FromMap(local);
            if (roads && RoutePlanner.NearestOnGraph(roads.nodes, roads.edges, world, out _, out Vector3 onRoad) &&
                Vector2.Distance(ToMap(onRoad), local) < 40f)
            {
                GpsNavigator.Instance?.SetWaypoint(onRoad, "Pinned spot");
                Tick();
            }
            else routeInfo.text = UIFormat.Colored("Click on a road or a place.", UIPalette.Orange);
        }

        // ------------------------------------------------------------------ Drawing

        public Vector2 ToMap(Vector3 world) =>
            new Vector2(world.x - center.x, world.z - center.z) / half * (MapSize * 0.5f);

        public Vector3 FromMap(Vector2 local) =>
            new Vector3(center.x + local.x / (MapSize * 0.5f) * half, 0f, center.z + local.y / (MapSize * 0.5f) * half);

        /// <summary>Called every frame while open (unscaled), keeps the player, route and texts current.</summary>
        public void Tick()
        {
            var scooter = UnityEngine.Object.FindFirstObjectByType<ScooterController>();
            if (scooter)
            {
                playerArrow.anchoredPosition = ToMap(scooter.transform.position);
                playerArrow.localEulerAngles = new Vector3(0f, 0f, -scooter.transform.eulerAngles.y);
            }

            var gps = GpsNavigator.Instance;
            var manager = DeliveryManager.Instance;
            var target = manager ? manager.CurrentTargetPoint : null;

            orderDot.gameObject.SetActive(target);
            if (target)
            {
                bool pickup = target.kind == DeliveryPointKind.Restaurant;
                orderDotImage.color = pickup ? RestaurantColor : new Color(0.25f, 0.95f, 0.45f);
                orderDot.anchoredPosition = ToMap(target.transform.position);
                float pulse = 24f + Mathf.Sin(Time.unscaledTime * 6f) * 4f;
                orderDot.sizeDelta = new Vector2(pulse, pulse);
                orderInfo.text = $"Order: {(pickup ? "pick up at" : "deliver to")} {UIFormat.Colored(target.displayName, UIPalette.Yellow)}";
            }
            else orderInfo.text = UIFormat.Colored("No order right now.", UIPalette.TextDim);

            bool waypoint = gps && gps.HasWaypoint;
            pin.gameObject.SetActive(waypoint);
            if (waypoint) pin.anchoredPosition = ToMap(gps.WaypointPosition);
            clearButton.interactable = waypoint;

            if (waypoint)
            {
                string d = gps.RouteDistance >= 0f ? UIFormat.Distance(gps.RouteDistance) : "";
                routeInfo.text = $"Route to {gps.WaypointName}   {d}";
                routeInfo.color = PinColor;
            }
            else if (target)
            {
                routeInfo.text = "GPS: following your order";
                routeInfo.color = UIPalette.TextDim;
            }
            else routeInfo.text = "";

            DrawRoute(gps, target);
        }

        void DrawRoute(GpsNavigator gps, DeliveryPoint target)
        {
            int used = 0;
            if (gps && gps.HasRoute && gps.TryGetTarget(out Vector3 end))
            {
                var route = gps.Route;
                var scooter = UnityEngine.Object.FindFirstObjectByType<ScooterController>();
                Vector2 prev = scooter ? ToMap(scooter.transform.position) : ToMap(route[0]);
                for (int i = 0; i <= route.Count && used < MaxRouteSegments; i++)
                {
                    Vector2 next = i < route.Count ? ToMap(route[i]) : ToMap(end);
                    Vector2 d = next - prev;
                    float len = d.magnitude;
                    if (len > 0.5f)
                    {
                        var seg = routeSegments[used];
                        seg.gameObject.SetActive(true);
                        seg.anchoredPosition = prev;
                        seg.sizeDelta = new Vector2(len, 9f);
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
        }

        public void Dispose()
        {
            if (mapCamera) UnityEngine.Object.Destroy(mapCamera.gameObject);
            if (texture) { texture.Release(); UnityEngine.Object.Destroy(texture); }
        }

    }
}
