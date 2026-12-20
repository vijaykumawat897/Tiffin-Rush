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
    /// Full-screen city map (M, or click the minimap), north-up, like a phone map app: it opens
    /// zoomed on the rider; drag to pan, scroll (or +/-) to zoom between set limits, Recenter to
    /// go back. Hold on a road or place (long press) to drop a pin, or pick a place from the
    /// list; then "Start navigation" sets the GPS route. Right-click or "Clear route" removes it.
    /// </summary>
    public class CityMapView
    {
        public readonly UIScreen Screen;
        public Selectable FirstButton => placeButtons.Count > 0 ? placeButtons[0] : backButton;

        public const float MapSize = 900f;
        const int MaxRouteSegments = 120;
        /// <summary>Closest zoom: this many metres from the map's centre to its edge.</summary>
        public const float MinHalf = 45f;
        /// <summary>Zoom the map opens at, centred on the rider.</summary>
        public const float DefaultHalf = 150f;
        const float ZoomStep = 0.8f;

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
        static readonly Color HomeColor = new Color(0.95f, 0.75f, 0.15f);
        static readonly Color PinColor = new Color(1f, 0.92f, 0.35f);

        readonly RectTransform mapRect, markerLayer, routeLayer, listColumn;
        readonly RawImage mapImage;
        readonly TextMeshProUGUI routeInfo, orderInfo;
        readonly Button clearButton, backButton, startButton, recenterButton, zoomInButton, zoomOutButton;
        readonly RectTransform playerArrow, pin, orderDot, pressRing;
        readonly Image orderDotImage, pinImage, pressRingImage;
        readonly MapClickHandler input;
        readonly List<(RectTransform marker, RectTransform tag, float width)> markerViews = new List<(RectTransform, RectTransform, float)>();
        readonly List<RectTransform> routeSegments = new List<RectTransform>();
        readonly List<RectTransform> routeJoints = new List<RectTransform>();
        readonly List<Button> placeButtons = new List<Button>();
        readonly List<GameObject> placeMarkers = new List<GameObject>();
        readonly List<Place> places = new List<Place>();
        readonly List<Vector3> scratchRoute = new List<Vector3>();

        Camera mapCamera;
        RenderTexture texture;
        Vector3 cityCenter;
        float cityHalf = 160f;
        // The part of the city on screen: centre and metres from centre to edge.
        Vector3 center;
        float half = DefaultHalf;
        bool labelsDirty = true;

        // A dropped pin waiting for "Start navigation".
        string flashText = "";
        float flashUntil;
        bool hasPending;
        Vector3 pendingPosition;
        string pendingName = "";

        public IReadOnlyList<Place> Places => places;
        /// <summary>Metres from the map's centre to its edge at the current zoom.</summary>
        public float ViewHalf => half;
        public Vector3 ViewCenter => center;
        /// <summary>Farthest zoom: the whole city.</summary>
        public float MaxHalf => Mathf.Max(MinHalf, cityHalf);
        public bool HasPendingPin => hasPending;
        public Vector3 PendingPinPosition => pendingPosition;
        /// <summary>True when the map shows the default view (zoomed on the rider).</summary>
        public bool IsDefaultView
        {
            get
            {
                var scooter = UnityEngine.Object.FindFirstObjectByType<ScooterController>();
                Vector3 want = ClampCenter(scooter ? scooter.transform.position : cityCenter, DefaultHalfForCity);
                return Mathf.Abs(half - DefaultHalfForCity) < 1f && Vector2.Distance(new Vector2(center.x, center.z), new Vector2(want.x, want.z)) < 3f;
            }
        }

        float DefaultHalfForCity => Mathf.Min(DefaultHalf, MaxHalf);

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
            input = mapRect.gameObject.AddComponent<MapClickHandler>();
            input.Dragged = PanBy;
            input.Scrolled = (steps, at) => ZoomBy(steps, at);
            input.LongPressed = DropPin;
            input.RightClicked = _ => RightClick();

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

            pinImage = UIFactory.Solid(mapRect, "Pin", PinColor);
            pinImage.sprite = UIFactory.MakeCircleSprite(64, true);
            pin = pinImage.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(40f, 40f));

            // Grows while the player holds for a long press.
            pressRingImage = UIFactory.Solid(mapRect, "Press", new Color(1f, 1f, 1f, 0.8f));
            pressRingImage.sprite = UIFactory.MakeCircleSprite(64, true);
            pressRingImage.raycastTarget = false;
            pressRing = pressRingImage.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(10f, 10f));

            var arrow = UIFactory.Solid(mapRect, "Player", Color.white);
            arrow.sprite = UIFactory.Arrow;
            playerArrow = arrow.rectTransform.Place(UIFactory.Center, Vector2.zero, new Vector2(30f, 30f));

            var nBack = UIFactory.Panel(mapRect, "North", new Color(0f, 0f, 0f, 0.6f), UIFactory.RoundedSmall);
            nBack.rectTransform.Place(UIFactory.TopLeft, new Vector2(12f, -12f), new Vector2(36f, 36f));
            var n = UIFactory.Text(nBack.transform, "N", "N", 24f, Color.white, TextAlignmentOptions.Center, true);
            n.rectTransform.Stretch();

            // Zoom and recenter buttons over the map.
            zoomInButton = UIFactory.Button(mapRect, "+", () => ZoomBy(1f, Vector2.zero), 34f);
            ((RectTransform)zoomInButton.transform).Place(UIFactory.TopRight, new Vector2(-12f, -12f), new Vector2(56f, 56f));
            zoomOutButton = UIFactory.Button(mapRect, "-", () => ZoomBy(-1f, Vector2.zero), 34f);
            ((RectTransform)zoomOutButton.transform).Place(UIFactory.TopRight, new Vector2(-12f, -74f), new Vector2(56f, 56f));
            foreach (var b in new[] { zoomInButton, zoomOutButton })
            {
                // Solid dark buttons so they show on the light map (plain buttons are see-through).
                b.GetComponent<Image>().color = new Color(0.25f, 0.27f, 0.32f, 1f);
                var c = b.colors;
                c.normalColor = new Color(0.62f, 0.62f, 0.62f, 0.95f);
                c.highlightedColor = c.selectedColor = new Color(1f, 1f, 1f, 1f);
                c.pressedColor = new Color(0.45f, 0.45f, 0.45f, 1f);
                c.disabledColor = new Color(0.62f, 0.62f, 0.62f, 0.35f);
                b.colors = c;
            }
            recenterButton = UIFactory.Button(mapRect, "Recenter", ResetView, 22f, true);
            ((RectTransform)recenterButton.transform).Place(UIFactory.BottomRight, new Vector2(-12f, 12f), new Vector2(170f, 54f));

            // Side panel on the right.
            const float sideX = 1000f;
            var title = UIFactory.Text(card, "Title", "CITY MAP", 44f, UIPalette.Text, bold: true);
            title.rectTransform.TopStrip(40f, 54f, sideX, 40f);
            var help = UIFactory.Text(card, "Help",
                "Drag to move, scroll or +/- to zoom.\nHold on a road or place to drop a pin.", 20f, UIPalette.TextDim);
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
            routeInfo.rectTransform.Place(UIFactory.BottomLeft, new Vector2(sideX + 2f, 192f), new Vector2(640f, 60f));

            startButton = UIFactory.Button(card, "Start navigation", StartNavigation, 24f, true);
            startButton.GetComponent<RectTransform>().Place(UIFactory.BottomLeft, new Vector2(sideX, 118f), new Vector2(640f, 62f));

            clearButton = UIFactory.Button(card, "Clear route", ClearRoute, 22f);
            clearButton.GetComponent<RectTransform>().Place(UIFactory.BottomLeft, new Vector2(sideX, 46f), new Vector2(240f, 60f));
            backButton = UIFactory.Button(card, "Ride  (M / Esc)", () => GameFlow.Instance?.CloseMap(), 24f);
            backButton.GetComponent<RectTransform>().Place(UIFactory.BottomLeft, new Vector2(sideX + 256f, 46f), new Vector2(384f, 60f));
        }

        // ------------------------------------------------------------------ Open / close

        public void Open()
        {
            EnsureCamera();
            if (mapCamera) mapCamera.enabled = true;
            CollectPlaces();
            hasPending = false;
            BuildPlaceWidgets();
            ResetView();
            Tick();
        }

        public void Close()
        {
            hasPending = false;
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
                cityCenter = (min + max) * 0.5f;
                cityHalf = Mathf.Max(max.x - min.x, max.z - min.z) * 0.5f + 18f;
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
            go.transform.SetPositionAndRotation(cityCenter + Vector3.up * 300f, Quaternion.Euler(90f, 0f, 0f));
            mapCamera.enabled = false;
            mapImage.texture = texture;
        }

        // ------------------------------------------------------------------ View (zoom and pan)

        /// <summary>Back to the default view: zoomed on the rider.</summary>
        public void ResetView()
        {
            var scooter = UnityEngine.Object.FindFirstObjectByType<ScooterController>();
            half = DefaultHalfForCity;
            center = scooter ? scooter.transform.position : cityCenter;
            ApplyView();
        }

        /// <summary>Zooms by steps (+ = closer), keeping the city point under 'aroundLocal' in place.</summary>
        public void ZoomBy(float steps, Vector2 aroundLocal)
        {
            Vector3 before = FromMap(aroundLocal);
            half = Mathf.Clamp(half * Mathf.Pow(ZoomStep, steps), MinHalf, MaxHalf);
            Vector3 after = FromMap(aroundLocal);
            center += before - after;
            ApplyView();
        }

        /// <summary>Drags the map by a local delta (the city moves with the pointer).</summary>
        public void PanBy(Vector2 localDelta)
        {
            Vector2 metres = localDelta / (MapSize * 0.5f) * half;
            center -= new Vector3(metres.x, 0f, metres.y);
            ApplyView();
        }

        /// <summary>Keeps the view over the city (no panning off into the fields).</summary>
        Vector3 ClampCenter(Vector3 c, float viewHalf)
        {
            float room = Mathf.Max(0f, cityHalf - viewHalf);
            c.x = Mathf.Clamp(c.x, cityCenter.x - room, cityCenter.x + room);
            c.z = Mathf.Clamp(c.z, cityCenter.z - room, cityCenter.z + room);
            c.y = 0f;
            return c;
        }

        void ApplyView()
        {
            half = Mathf.Clamp(half, MinHalf, MaxHalf);
            center = ClampCenter(center, half);
            if (mapCamera)
            {
                mapCamera.orthographicSize = half;
                mapCamera.transform.position = center + Vector3.up * 300f;
            }
            labelsDirty = true;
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
            if (HomeZone.Instance)
                places.Add(new Place { name = HomeZone.Instance.displayName, kind = "Home", position = HomeZone.Instance.transform.position, color = HomeColor });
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
            float rowHeight = Mathf.Clamp(512f / Mathf.Max(1, places.Count) - 8f, 28f, 54f);
            bool compact = rowHeight < 46f;
            markerViews.Clear();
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
                var button = MenuParts.AddButton(listColumn, "", () => SelectPlace(index), false, rowHeight);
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
                string letter = place.kind == "Fuel" ? "F" : place.kind == "Garage" ? "G" : place.kind == "Home" ? "H" : "";
                if (letter.Length > 0)
                {
                    var t = UIFactory.Text(marker.transform, "Letter", letter, 16f, Color.white, TextAlignmentOptions.Center, true);
                    t.rectTransform.Stretch();
                }
                else marker.sprite = UIFactory.Circle;
                // Name on a dark tag beside the marker, placed each time the view changes.
                var tag = UIFactory.Panel(marker.transform, "Name Tag", new Color(0f, 0f, 0f, 0.68f), UIFactory.RoundedSmall);
                var name = UIFactory.Text(tag.transform, "Name", place.name, 16f, Color.white, TextAlignmentOptions.Center, true);
                float width = name.GetPreferredValues(place.name, 400f, 30f).x + 16f;
                name.rectTransform.Stretch();
                marker.raycastTarget = false;
                tag.raycastTarget = false;
                name.raycastTarget = false;
                placeMarkers.Add(marker.gameObject);
                markerViews.Add((marker.rectTransform, tag.rectTransform, width));
            }
            labelsDirty = true;
        }

        /// <summary>
        /// Moves the markers to the current view and puts each name tag right of its marker if it
        /// fits, else left, else hides it (the list still names it). Never off the map, never over
        /// another label.
        /// </summary>
        void LayoutMarkers()
        {
            labelsDirty = false;
            var taken = new List<Rect>();
            foreach (var p in places) taken.Add(new Rect(ToMap(p.position) - new Vector2(13f, 13f), new Vector2(26f, 26f)));
            for (int i = 0; i < markerViews.Count && i < places.Count; i++)
            {
                var (marker, tag, width) = markerViews[i];
                Vector2 m = ToMap(places[i].position);
                marker.anchoredPosition = m;
                float h = MapSize * 0.5f;
                bool onMap = Mathf.Abs(m.x) < h + 14f && Mathf.Abs(m.y) < h + 14f;
                marker.gameObject.SetActive(onMap);
                if (!onMap) continue;
                var right = new Rect(m.x + 17f, m.y - 12f, width, 24f);
                var left = new Rect(m.x - 17f - width, m.y - 12f, width, 24f);
                bool rightFree = FitsLabel(right, taken, i), leftFree = FitsLabel(left, taken, i);
                bool leftSide = !rightFree && leftFree;
                tag.gameObject.SetActive(rightFree || leftFree);
                if (rightFree || leftFree) taken.Add(leftSide ? left : right);
                tag.anchorMin = tag.anchorMax = new Vector2(leftSide ? 0f : 1f, 0.5f);
                tag.pivot = new Vector2(leftSide ? 1f : 0f, 0.5f);
                tag.anchoredPosition = new Vector2(leftSide ? -5f : 5f, 0f);
                tag.sizeDelta = new Vector2(width, 24f);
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

/// <summary>Picks a place and starts navigating there right away.</summary>
        public void NavigateTo(int placeIndex)
        {
            SelectPlace(placeIndex);
            StartNavigation();
        }

        /// <summary>A place from the list: drops the pin on it and brings it into view.</summary>
        public void SelectPlace(int placeIndex)
        {
            if (placeIndex < 0 || placeIndex >= places.Count) return;
            var place = places[placeIndex];
            SetPending(place.position, place.name);
            Vector2 m = ToMap(place.position);
            if (Mathf.Abs(m.x) > MapSize * 0.4f || Mathf.Abs(m.y) > MapSize * 0.4f)
            {
                center = place.position;
                ApplyView();
            }
            Tick();
        }

        void SetPending(Vector3 position, string name)
        {
            hasPending = true;
            pendingPosition = position;
            pendingName = name;
        }

        /// <summary>"Start navigation": the GPS routes to the dropped pin.</summary>
        public void StartNavigation()
        {
            if (!hasPending) return;
            hasPending = false;
            GpsNavigator.Instance?.SetWaypoint(pendingPosition, pendingName);
            Tick();
        }

        /// <summary>Removes the pin and the route (the GPS goes back to the order, if any).</summary>
        public void ClearRoute()
        {
            hasPending = false;
            GpsNavigator.Instance?.ClearWaypoint();
            Tick();
        }

        void RightClick()
        {
            if (hasPending) { hasPending = false; Tick(); }
            else ClearRoute();
        }

        /// <summary>A long press on the map at a map-local point (centre = 0,0): drops a pin.</summary>
        public void DropPin(Vector2 local)
        {
            // A place near the press wins.
            int best = -1;
            float bestDistance = 30f;
            for (int i = 0; i < places.Count; i++)
            {
                float d = Vector2.Distance(ToMap(places[i].position), local);
                if (d < bestDistance) { bestDistance = d; best = i; }
            }
            if (best >= 0)
            {
                SetPending(places[best].position, places[best].name);
                Tick();
                return;
            }

            // Otherwise the nearest road.
            var roads = RoadNetwork.Instance;
            Vector3 world = FromMap(local);
            if (roads && RoutePlanner.NearestOnGraph(roads.nodes, roads.edges, world, out _, out Vector3 onRoad) &&
                Vector2.Distance(ToMap(onRoad), local) < 40f)
            {
                SetPending(onRoad, "Pinned spot");
                Tick();
            }
            else
            {
                flashText = UIFormat.Colored("Hold on a road or a place to drop a pin.", UIPalette.Orange);
                flashUntil = Time.unscaledTime + 2f;
            }
        }

        // ------------------------------------------------------------------ Drawing

        /// <summary>Gamepad: left stick pans, triggers zoom, X drops a pin at the centre. Keyboard: +/- zoom.</summary>
        void ReadPadAndKeys()
        {
            float dt = Time.unscaledDeltaTime;
            var pad = UnityEngine.InputSystem.Gamepad.current;
            if (pad != null)
            {
                Vector2 stick = pad.rightStick.ReadValue();
                if (stick.sqrMagnitude > 0.04f) PanBy(-stick * MapSize * 0.6f * dt);
                float zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
                if (Mathf.Abs(zoom) > 0.1f) ZoomBy(zoom * 2.5f * dt, Vector2.zero);
                if (pad.buttonWest.wasPressedThisFrame) DropPin(Vector2.zero);
            }
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (kb != null)
            {
                if (kb.equalsKey.wasPressedThisFrame || kb.numpadPlusKey.wasPressedThisFrame) ZoomBy(1f, Vector2.zero);
                if (kb.minusKey.wasPressedThisFrame || kb.numpadMinusKey.wasPressedThisFrame) ZoomBy(-1f, Vector2.zero);
            }
        }

        public Vector2 ToMap(Vector3 world) =>
            new Vector2(world.x - center.x, world.z - center.z) / half * (MapSize * 0.5f);

        public Vector3 FromMap(Vector2 local) =>
            new Vector3(center.x + local.x / (MapSize * 0.5f) * half, 0f, center.z + local.y / (MapSize * 0.5f) * half);

        /// <summary>Called every frame while open (unscaled), keeps the player, route and texts current.</summary>
        public void Tick()
        {
            ReadPadAndKeys();
            if (labelsDirty) LayoutMarkers();
            recenterButton.gameObject.SetActive(!IsDefaultView);
            zoomInButton.interactable = half > MinHalf + 0.5f;
            zoomOutButton.interactable = half < MaxHalf - 0.5f;

            // Long-press feedback: a ring that grows until the pin drops.
            float progress = input ? input.PressProgress : 0f;
            pressRing.gameObject.SetActive(progress > 0.15f);
            if (progress > 0.15f)
            {
                pressRing.anchoredPosition = input.PressPoint;
                float size = Mathf.Lerp(16f, 60f, progress);
                pressRing.sizeDelta = new Vector2(size, size);
            }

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
            pin.gameObject.SetActive(waypoint || hasPending);
            if (hasPending)
            {
                pin.anchoredPosition = ToMap(pendingPosition);
                float pulse = 40f + Mathf.Sin(Time.unscaledTime * 5f) * 5f;
                pin.sizeDelta = new Vector2(pulse, pulse);
                pinImage.color = Color.white;
            }
            else if (waypoint)
            {
                pin.anchoredPosition = ToMap(gps.WaypointPosition);
                pin.sizeDelta = new Vector2(40f, 40f);
                pinImage.color = PinColor;
            }
            clearButton.interactable = waypoint || hasPending;
            startButton.gameObject.SetActive(hasPending);

            if (hasPending)
            {
                string d = "";
                var roads = RoadNetwork.Instance;
                if (scooter && roads)
                {
                    float metres = roads.Plan(scooter.transform.position, pendingPosition, scratchRoute);
                    if (metres >= 0f) d = UIFormat.Distance(metres);
                }
                routeInfo.text = $"{pendingName}   {d}";
                routeInfo.color = Color.white;
            }
            else if (waypoint)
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
            if (Time.unscaledTime < flashUntil) routeInfo.text = flashText;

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
