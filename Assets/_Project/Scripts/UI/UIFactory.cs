using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace TiffinRush.UI
{
    /// <summary>
    /// Small helpers to build uGUI in code: panels with rounded corners, TextMesh Pro text,
    /// buttons and bars. Sprites are generated at startup, so no art assets are needed yet.
    /// Positions use a 1920x1080 reference; anchors decide which screen edge they stick to.
    /// </summary>
    public static class UIFactory
    {
        static Sprite rounded, roundedSmall, circle, arrow;

        public static Sprite Rounded => rounded ? rounded : rounded = MakeRounded(64, 18);
        public static Sprite RoundedSmall => roundedSmall ? roundedSmall : roundedSmall = MakeRounded(32, 7);
        public static Sprite Circle => circle ? circle : circle = MakeCircleSprite(64, true);
        public static Sprite Arrow => arrow ? arrow : arrow = MakeArrowSprite(48);

        // ------------------------------------------------------------ layout

        public static RectTransform Rect(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = 5; // UI
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            return rt;
        }

        /// <summary>Pins to a point of the parent. anchor (0,1) = top-left, (1,0) = bottom-right; pivot matches the anchor.</summary>
        public static RectTransform Place(this RectTransform rt, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = rt.pivot = anchor;
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            return rt;
        }

        /// <summary>Fills the parent, inset by the given margins.</summary>
        public static RectTransform Stretch(this RectTransform rt, float left = 0, float top = 0, float right = 0, float bottom = 0)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        /// <summary>Full width of the parent at a fixed height, measured from the top.</summary>
        public static RectTransform TopStrip(this RectTransform rt, float top, float height, float left = 0, float right = 0)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(1f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.offsetMin = new Vector2(left, -top - height);
            rt.offsetMax = new Vector2(-right, -top);
            return rt;
        }

        public static readonly Vector2 TopLeft = new Vector2(0f, 1f);
        public static readonly Vector2 TopCenter = new Vector2(0.5f, 1f);
        public static readonly Vector2 TopRight = new Vector2(1f, 1f);
        public static readonly Vector2 Center = new Vector2(0.5f, 0.5f);
        public static readonly Vector2 BottomLeft = new Vector2(0f, 0f);
        public static readonly Vector2 BottomCenter = new Vector2(0.5f, 0f);
        public static readonly Vector2 BottomRight = new Vector2(1f, 0f);

        // ------------------------------------------------------------ widgets

        public static Image Panel(Transform parent, string name, Color color, Sprite sprite = null)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite ? sprite : Rounded;
            img.type = Image.Type.Sliced;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static Image Solid(Transform parent, string name, Color color)
        {
            var rt = Rect(parent, name);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        public static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Left, bool bold = false)
        {
            var rt = Rect(parent, name);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.text = text;
            t.fontSize = size;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyles.Bold : FontStyles.Normal;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.richText = true;
            t.raycastTarget = false;
            return t;
        }

        public static Button Button(Transform parent, string label, Action onClick, float fontSize = 28f, bool primary = false)
        {
            var img = Panel(parent, label + " Button", primary ? UIPalette.Brand : Color.white, RoundedSmall);
            img.raycastTarget = true;
            var button = img.gameObject.AddComponent<Button>();
            StyleButton(button, primary);
            if (onClick != null) button.onClick.AddListener(() => onClick());

            var text = Text(img.transform, "Label", label, fontSize, UIPalette.Text, TextAlignmentOptions.Center, true);
            text.rectTransform.Stretch(12, 0, 12, 0);
            return button;
        }

        public static void StyleButton(Selectable button, bool primary)
        {
            var colors = button.colors;
            // Plain buttons use a white image and get their see-through look from the tint alpha.
            colors.normalColor = primary ? new Color(0.86f, 0.86f, 0.86f, 1f) : new Color(1f, 1f, 1f, 0.10f);
            colors.highlightedColor = primary ? Color.white : new Color(1f, 1f, 1f, 0.26f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = primary ? new Color(0.7f, 0.7f, 0.7f, 1f) : new Color(1f, 1f, 1f, 0.38f);
            colors.disabledColor = new Color(1f, 1f, 1f, 0.05f);
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
        }

        /// <summary>The button's label text.</summary>
        public static TMP_Text Label(this Button button) => button.GetComponentInChildren<TMP_Text>();

        public static UIBar Bar(Transform parent, string name, Color fill)
        {
            var back = Panel(parent, name, UIPalette.BarBack, RoundedSmall);
            var fillImage = Panel(back.transform, "Fill", fill, RoundedSmall);
            fillImage.rectTransform.anchorMin = Vector2.zero;
            fillImage.rectTransform.anchorMax = Vector2.one;
            fillImage.rectTransform.offsetMin = fillImage.rectTransform.offsetMax = Vector2.zero;
            return new UIBar { Root = back.rectTransform, Fill = fillImage };
        }

        /// <summary>Vertical stack of children with spacing (for button columns).</summary>
        public static VerticalLayoutGroup Column(RectTransform rt, float spacing)
        {
            var layout = rt.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true; // uses each child's LayoutElement height
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;
            return layout;
        }

        public static void SetHeight(Component c, float height)
        {
            var rt = (RectTransform)c.transform;
            rt.sizeDelta = new Vector2(rt.sizeDelta.x, height);
        }

        public static void Select(Selectable s)
        {
            if (!EventSystem.current) return;
            EventSystem.current.SetSelectedGameObject(null);
            if (s && s.isActiveAndEnabled && s.interactable) EventSystem.current.SetSelectedGameObject(s.gameObject);
        }

        public static void Deselect()
        {
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }

        // ------------------------------------------------------------ generated sprites

        static Sprite MakeRounded(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Rounded", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255);
                pixels[y * size + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            float b = radius + 1;
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(b, b, b, b));
        }

        /// <summary>Circle, white fill with an optional dark ring.</summary>
        public static Sprite MakeCircleSprite(int size, bool ring)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Circle", filterMode = FilterMode.Bilinear };
            float r = size / 2f - 1f;
            var c = new Vector2(size / 2f, size / 2f);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), c);
                Color col = !ring || d < r - size * 0.1f ? Color.white : new Color(0.1f, 0.1f, 0.1f, 1f);
                col.a = Mathf.Clamp01(r - d + 0.5f);
                tex.SetPixel(x, y, col);
            }
            tex.Apply(false, true);
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
        }

        /// <summary>Upward triangle, white fill with a dark outline (tint it with Image.color).</summary>
        public static Sprite MakeArrowSprite(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "Arrow", filterMode = FilterMode.Bilinear };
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
            tex.Apply(false, true);
            return Sprite.Create(tex, new UnityEngine.Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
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
