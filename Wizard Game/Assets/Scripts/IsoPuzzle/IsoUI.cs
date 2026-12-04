using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// Small UGUI toolkit shared by the in-game HUD and the main menu, so
    /// both screens are built in code with the same look: canvas, panels,
    /// labels, pill buttons, cards and a slider.
    /// </summary>
    public static class IsoUI
    {
        public static readonly Color Ink = new Color(0.17f, 0.15f, 0.28f);
        public static readonly Color ButtonColor = new Color(0.24f, 0.2f, 0.4f, 0.95f);
        public static readonly Color CardColor = new Color(1f, 0.98f, 0.94f, 0.97f);
        public static readonly Color DimColor = new Color(0.1f, 0.08f, 0.16f, 0.55f);

        static Font _font;
        static Sprite _circle;

        public static Font Font
        {
            get
            {
                if (_font == null) _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                return _font;
            }
        }

        public static Sprite Circle
        {
            get
            {
                if (_circle == null) _circle = MakeCircleSprite();
                return _circle;
            }
        }

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null || Object.FindObjectOfType<EventSystem>() != null) return;
            var events = new GameObject("EventSystem");
            events.AddComponent<EventSystem>();
            events.AddComponent<StandaloneInputModule>();
        }

        /// <summary>A screen-space overlay canvas scaled from a 1600 x 900 layout.</summary>
        public static RectTransform CreateCanvas(string name, Transform parent, int sortingOrder)
        {
            EnsureEventSystem();
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            return (RectTransform)go.transform;
        }

        public static RectTransform Panel(Transform parent, string name, Color color)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = color;
            return img.rectTransform;
        }

        /// <summary>A label; with a position it is anchored top-centre of its parent.</summary>
        public static Text Label(Transform parent, string name, string value, int size, TextAnchor align, Color color,
                                 Vector2? position = null, Vector2? box = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var text = go.AddComponent<Text>();
            text.font = Font;
            text.text = value;
            text.fontSize = size;
            text.alignment = align;
            text.color = color;
            text.raycastTarget = false;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            if (position.HasValue)
            {
                var rt = text.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = position.Value;
                rt.sizeDelta = box ?? new Vector2(800f, 100f);
            }
            return text;
        }

        public static Button PillButton(Transform parent, string label, Vector2 anchor, Vector2 pivot, Vector2 position,
                                        Vector2? size = null, int fontSize = 38)
        {
            var rt = Panel(parent, label + " Button", ButtonColor);
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = position;
            rt.sizeDelta = size ?? new Vector2(320f, 96f);
            var button = rt.gameObject.AddComponent<Button>();
            button.onClick.AddListener(() => IsoSfx.Play(IsoSfx.Sound.Click));
            Text text = Label(rt, "Label", label, fontSize, TextAnchor.MiddleCenter, Color.white);
            Stretch(text.rectTransform);
            return button;
        }

        /// <summary>A dimmed full-screen backdrop with a centred card on it. Returns the backdrop.</summary>
        public static GameObject Card(Transform canvas, string name, Vector2 size, out RectTransform body)
        {
            var dim = Panel(canvas, name, DimColor);
            Stretch(dim);
            body = Panel(dim, "Card", CardColor);
            body.anchorMin = body.anchorMax = body.pivot = new Vector2(0.5f, 0.5f);
            body.sizeDelta = size;
            return dim.gameObject;
        }

        /// <summary>A horizontal 0..1 slider with a track, fill and round handle.</summary>
        public static Slider Slider(Transform parent, Vector2 position, float width)
        {
            var root = new GameObject("Slider").AddComponent<RectTransform>();
            root.SetParent(parent, false);
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = position;
            root.sizeDelta = new Vector2(width, 28f);

            var track = Panel(root, "Track", new Color(0.24f, 0.2f, 0.4f, 0.25f));
            Stretch(track);

            var fillArea = new GameObject("Fill Area").AddComponent<RectTransform>();
            fillArea.SetParent(root, false);
            Stretch(fillArea);
            var fill = Panel(fillArea, "Fill", ButtonColor);
            fill.sizeDelta = Vector2.zero;

            var handleArea = new GameObject("Handle Area").AddComponent<RectTransform>();
            handleArea.SetParent(root, false);
            Stretch(handleArea);
            handleArea.offsetMin = new Vector2(20f, 0f);
            handleArea.offsetMax = new Vector2(-20f, 0f);
            var handle = Panel(handleArea, "Handle", Color.white);
            handle.GetComponent<Image>().sprite = Circle;
            handle.sizeDelta = new Vector2(52f, 24f);
            handle.gameObject.AddComponent<Outline>().effectColor = ButtonColor;

            var slider = root.gameObject.AddComponent<Slider>();
            slider.fillRect = fill;
            slider.handleRect = handle;
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            return slider;
        }

        public static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }

        static Sprite MakeCircleSprite()
        {
            const int n = 64;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            float r = n * 0.5f;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(r, r));
                float alpha = Mathf.Clamp01(r - d);
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
