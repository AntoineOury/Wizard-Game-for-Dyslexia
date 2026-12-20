using UnityEngine;
using UnityEngine.UI;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// The Iso Puzzle's in-game screen layer, built in code so the scene needs
    /// no prefabs: the pause button and hearts (top left), rooms cleared (top
    /// right), the hint line (bottom), a helper button while speaking, the ink
    /// layer, a colour wash for hits and heals, and the pause and game-over
    /// pop-ups.
    /// </summary>
    public class IsoHud : MonoBehaviour
    {
        public const int MaxHearts = 3;

        static readonly Color HeartFull = new Color(0.9f, 0.22f, 0.3f);
        static readonly Color HeartEmpty = new Color(0.25f, 0.22f, 0.28f, 0.35f);
        const float HeartsX = 170f;   // right of the pause button
        const float TopY = -60f;

        public RectTransform CanvasRect { get; private set; }
        /// <summary>The one bottom-left helper button ("Trace instead", "Skip"); see SetAltButton.</summary>
        public Button AltButton { get; private set; }
        public Button PauseButton { get; private set; }
        public Button SaveExitButton { get; private set; }
        public Button QuitButton { get; private set; }
        public Button ResumeButton { get; private set; }
        public Button AgainButton { get; private set; }
        public Button MenuButton { get; private set; }

        /// <summary>Parent for ink and guide dots, laid over the live view, same rect as the screen.</summary>
        public RectTransform TraceLayer { get; private set; }

        Sprite _heart;
        Image[] _hearts;
        Text _score, _hint, _subHint, _gameOverText;
        Image _flash;
        float _flashAlpha;
        Color _flashColor;
        GameObject _traceRoot, _pauseCard, _gameOverCard;
        float _shake;
        RectTransform _heartRow;
        Text _altLabel;

        // Boss panel (top centre): name, health pips, and the word boxes.
        RectTransform _bossPanel, _pipRow, _boxRow;
        Text _bossTitle;
        readonly System.Collections.Generic.List<Image> _pips = new System.Collections.Generic.List<Image>();
        readonly System.Collections.Generic.List<Text> _boxes = new System.Collections.Generic.List<Text>();
        float _bossPunch;
        static readonly Color PipFull = new Color(0.55f, 0.3f, 0.85f);
        static readonly Color PipEmpty = new Color(0.25f, 0.22f, 0.28f, 0.25f);

        public bool IsPauseOpen => _pauseCard.activeSelf;

        public static IsoHud Create(Transform parent)
        {
            RectTransform canvas = IsoUI.CreateCanvas("Iso HUD", parent, 10);
            var hud = canvas.gameObject.AddComponent<IsoHud>();
            hud.Build();
            return hud;
        }

        void Build()
        {
            CanvasRect = (RectTransform)transform;
            _heart = MakeHeartSprite();

            // Ink layer (under the HUD chrome), drawn straight over the live view.
            _traceRoot = new GameObject("Trace Layer");
            _traceRoot.transform.SetParent(transform, false);
            TraceLayer = _traceRoot.AddComponent<RectTransform>();
            IsoUI.Stretch(TraceLayer);
            _traceRoot.SetActive(false);

            // Pause button, top-left corner.
            var pause = IsoUI.Panel(transform, "Pause Button", IsoUI.ButtonColor);
            pause.GetComponent<Image>().sprite = IsoUI.Circle;
            pause.anchorMin = pause.anchorMax = new Vector2(0f, 1f);
            pause.pivot = new Vector2(0.5f, 0.5f);
            pause.anchoredPosition = new Vector2(80f, TopY - 33f);
            pause.sizeDelta = new Vector2(88f, 88f);
            PauseButton = pause.gameObject.AddComponent<Button>();
            PauseButton.onClick.AddListener(() => IsoSfx.Play(IsoSfx.Sound.Click));
            for (int bar = 0; bar < 2; bar++)
            {
                var b = IsoUI.Panel(pause, "Bar", Color.white);
                b.GetComponent<Image>().raycastTarget = false;
                b.anchorMin = b.anchorMax = b.pivot = new Vector2(0.5f, 0.5f);
                b.anchoredPosition = new Vector2(bar == 0 ? -11f : 11f, 0f);
                b.sizeDelta = new Vector2(12f, 38f);
            }

            // Hearts.
            _heartRow = new GameObject("Hearts").AddComponent<RectTransform>();
            _heartRow.SetParent(transform, false);
            _heartRow.anchorMin = _heartRow.anchorMax = _heartRow.pivot = new Vector2(0f, 1f);
            _heartRow.anchoredPosition = new Vector2(HeartsX, TopY);
            _heartRow.sizeDelta = new Vector2(300f, 80f);
            _hearts = new Image[MaxHearts];
            for (int i = 0; i < MaxHearts; i++)
            {
                var img = new GameObject("Heart").AddComponent<Image>();
                img.transform.SetParent(_heartRow, false);
                img.sprite = _heart;
                img.raycastTarget = false;
                var rt = img.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(i * 84f, 0f);
                rt.sizeDelta = new Vector2(72f, 66f);
                _hearts[i] = img;
            }

            // Score.
            _score = IsoUI.Label(transform, "Score", "", 40, TextAnchor.UpperRight, IsoUI.Ink);
            var srt = _score.rectTransform;
            srt.anchorMin = srt.anchorMax = srt.pivot = new Vector2(1f, 1f);
            srt.anchoredPosition = new Vector2(-70f, TopY - 10f);
            srt.sizeDelta = new Vector2(600f, 70f);

            // Hint line.
            var hintBack = IsoUI.Panel(transform, "Hint", new Color(1f, 1f, 1f, 0.82f));
            hintBack.GetComponent<Image>().raycastTarget = false;
            hintBack.anchorMin = hintBack.anchorMax = hintBack.pivot = new Vector2(0.5f, 0f);
            hintBack.anchoredPosition = new Vector2(0f, 60f);
            hintBack.sizeDelta = new Vector2(1100f, 76f);
            _hint = IsoUI.Label(hintBack, "Text", "", 32, TextAnchor.MiddleCenter, IsoUI.Ink);
            IsoUI.Stretch(_hint.rectTransform);

            // Small status line above the hint (what the microphone hears).
            _subHint = IsoUI.Label(transform, "Sub Hint", "", 26, TextAnchor.MiddleCenter, IsoUI.Ink);
            var sub = _subHint.rectTransform;
            sub.anchorMin = sub.anchorMax = sub.pivot = new Vector2(0.5f, 0f);
            sub.anchoredPosition = new Vector2(0f, 146f);
            sub.sizeDelta = new Vector2(1100f, 44f);

            // Helper button, bottom left, only while speaking: the no-penalty
            // way out when the microphone can't hear.
            AltButton = IsoUI.PillButton(transform, "Trace instead", new Vector2(0f, 0f), new Vector2(0.5f, 0f), new Vector2(180f, 70f));
            _altLabel = AltButton.GetComponentInChildren<Text>();
            AltButton.gameObject.SetActive(false);

            // Colour wash for hits and heals.
            var flash = IsoUI.Panel(transform, "Wash", new Color(1f, 1f, 1f, 0f));
            IsoUI.Stretch(flash);
            _flash = flash.GetComponent<Image>();
            _flash.raycastTarget = false;

            BuildBossPanel();

            // Pause pop-up.
            _pauseCard = IsoUI.Card(transform, "Pause", new Vector2(720f, 600f), out RectTransform pauseBody);
            IsoUI.Label(pauseBody, "Heading", "Paused", 64, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -45f), new Vector2(600f, 90f));
            var bottomCentre = new Vector2(0.5f, 0f);
            SaveExitButton = IsoUI.PillButton(pauseBody, "Save & exit", bottomCentre, bottomCentre, new Vector2(0f, 330f), new Vector2(420f, 96f));
            QuitButton = IsoUI.PillButton(pauseBody, "Quit", bottomCentre, bottomCentre, new Vector2(0f, 200f), new Vector2(420f, 96f));
            ResumeButton = IsoUI.PillButton(pauseBody, "Cancel", bottomCentre, bottomCentre, new Vector2(0f, 60f), new Vector2(420f, 96f));
            ResumeButton.GetComponent<Image>().color = new Color(0.55f, 0.52f, 0.62f, 0.95f);
            _pauseCard.SetActive(false);

            // Game-over pop-up.
            _gameOverCard = IsoUI.Card(transform, "Game Over", new Vector2(960f, 620f), out RectTransform overBody);
            IsoUI.Label(overBody, "Heading", "Out of hearts", 64, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -50f), new Vector2(900f, 100f));
            _gameOverText = IsoUI.Label(overBody, "Body", "", 36, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -190f), new Vector2(820f, 200f));
            AgainButton = IsoUI.PillButton(overBody, "Play again", bottomCentre, bottomCentre, new Vector2(-190f, 70f));
            MenuButton = IsoUI.PillButton(overBody, "Main menu", bottomCentre, bottomCentre, new Vector2(190f, 70f));
            _gameOverCard.SetActive(false);
        }

        void BuildBossPanel()
        {
            _bossPanel = new GameObject("Boss").AddComponent<RectTransform>();
            _bossPanel.SetParent(transform, false);
            _bossPanel.anchorMin = _bossPanel.anchorMax = _bossPanel.pivot = new Vector2(0.5f, 1f);
            _bossPanel.anchoredPosition = new Vector2(0f, -28f);
            _bossPanel.sizeDelta = new Vector2(700f, 250f);

            _bossTitle = IsoUI.Label(_bossPanel, "Title", "", 40, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, 0f), new Vector2(700f, 56f));
            _bossTitle.fontStyle = FontStyle.Bold;

            _pipRow = new GameObject("Pips").AddComponent<RectTransform>();
            _pipRow.SetParent(_bossPanel, false);
            _pipRow.anchorMin = _pipRow.anchorMax = _pipRow.pivot = new Vector2(0.5f, 1f);
            _pipRow.anchoredPosition = new Vector2(0f, -60f);
            _pipRow.sizeDelta = new Vector2(400f, 34f);

            _boxRow = new GameObject("Word Boxes").AddComponent<RectTransform>();
            _boxRow.SetParent(_bossPanel, false);
            _boxRow.anchorMin = _boxRow.anchorMax = _boxRow.pivot = new Vector2(0.5f, 1f);
            _boxRow.anchoredPosition = new Vector2(0f, -110f);
            _boxRow.sizeDelta = new Vector2(500f, 100f);

            _bossPanel.gameObject.SetActive(false);
        }

        /// <summary>Show the boss banner with a full health bar of <paramref name="pips"/>.</summary>
        public void ShowBoss(string title, int pips)
        {
            _bossPanel.gameObject.SetActive(true);
            _bossTitle.text = title;
            while (_pips.Count < pips)
            {
                var img = new GameObject("Pip").AddComponent<Image>();
                img.transform.SetParent(_pipRow, false);
                img.sprite = IsoUI.Circle;
                img.raycastTarget = false;
                img.rectTransform.sizeDelta = new Vector2(30f, 30f);
                _pips.Add(img);
            }
            for (int i = 0; i < _pips.Count; i++)
            {
                _pips[i].gameObject.SetActive(i < pips);
                _pips[i].rectTransform.anchoredPosition = new Vector2((i - (pips - 1) * 0.5f) * 44f, 0f);
                _pips[i].rectTransform.anchorMin = _pips[i].rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            }
            SetBossPips(pips);
            SetWordBoxes(null);
        }

        /// <summary>How many health pips the boss has left (the rest show empty).</summary>
        public void SetBossPips(int left)
        {
            int shown = 0;
            foreach (Image pip in _pips)
            {
                if (!pip.gameObject.activeSelf) continue;
                pip.color = shown < left ? PipFull : PipEmpty;
                shown++;
            }
            _bossPunch = 0.35f;
        }

        public void HideBoss() => _bossPanel.gameObject.SetActive(false);

        /// <summary>
        /// Sound boxes under the boss: one box per letter of <paramref name="word"/>,
        /// showing the letter once <paramref name="filled"/> says it was found. Null hides them.
        /// </summary>
        public void SetWordBoxes(string word, bool[] filled = null)
        {
            int count = word?.Length ?? 0;
            while (_boxes.Count < count)
            {
                RectTransform box = IsoUI.Panel(_boxRow, "Box", new Color(1f, 1f, 1f, 0.85f));
                box.anchorMin = box.anchorMax = box.pivot = new Vector2(0.5f, 0.5f);
                box.sizeDelta = new Vector2(84f, 92f);
                Text letter = IsoUI.Label(box, "Letter", "", 64, TextAnchor.MiddleCenter, IsoUI.Ink);
                letter.fontStyle = FontStyle.Bold;
                IsoUI.Stretch(letter.rectTransform);
                _boxes.Add(letter);
            }
            for (int i = 0; i < _boxes.Count; i++)
            {
                var box = (RectTransform)_boxes[i].transform.parent;
                box.gameObject.SetActive(i < count);
                if (i >= count) continue;
                box.anchoredPosition = new Vector2((i - (count - 1) * 0.5f) * 100f, 0f);
                bool isFilled = filled != null && i < filled.Length && filled[i];
                _boxes[i].text = isFilled ? word[i].ToString() : "";
            }
        }

        // Unscaled time: the hearts shake and colour wash must not freeze with the game.
        void Update()
        {
            if (_flashAlpha > 0f)
            {
                _flashAlpha = Mathf.Max(0f, _flashAlpha - Time.unscaledDeltaTime * 2.2f);
                _flash.color = new Color(_flashColor.r, _flashColor.g, _flashColor.b, _flashAlpha);
            }
            if (_bossPunch > 0f)
            {
                _bossPunch = Mathf.Max(0f, _bossPunch - Time.unscaledDeltaTime);
                _pipRow.localScale = Vector3.one * (1f + _bossPunch * 0.6f);
            }
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - Time.unscaledDeltaTime);
                float offset = Mathf.Sin(Time.unscaledTime * 70f) * 14f * (_shake / 0.4f);
                _heartRow.anchoredPosition = new Vector2(HeartsX + offset, TopY);
            }
        }

        // ------------------------------------------------------------------
        // What the game calls
        // ------------------------------------------------------------------

        public void SetHearts(int hearts)
        {
            for (int i = 0; i < _hearts.Length; i++)
                _hearts[i].color = i < hearts ? HeartFull : HeartEmpty;
        }

        public void ShakeHearts() => _shake = 0.4f;

        public void SetScore(int roomsCleared) => _score.text = "Rooms cleared: " + roomsCleared;

        public void SetHint(string text)
        {
            _hint.text = text;
            _hint.transform.parent.gameObject.SetActive(!string.IsNullOrEmpty(text));
        }

        public void SetSubHint(string text) => _subHint.text = text ?? "";

        public void Flash(Color color, float strength = 1f)
        {
            _flashColor = color;
            _flashAlpha = strength;
            _flash.color = new Color(color.r, color.g, color.b, strength);
        }

        /// <summary>Shows or hides the ink layer; either way it starts empty.</summary>
        public void ShowTracing(bool show)
        {
            _traceRoot.SetActive(show);
            ClearTrace();
        }

        public void ClearTrace()
        {
            for (int i = TraceLayer.childCount - 1; i >= 0; i--)
                Destroy(TraceLayer.GetChild(i).gameObject);
        }

        /// <summary>A dot on the ink layer at a viewport position (0..1).</summary>
        public void Dot(Vector2 viewport, float size, Color color)
        {
            var img = new GameObject("Dot").AddComponent<Image>();
            img.transform.SetParent(TraceLayer, false);
            img.sprite = IsoUI.Circle;
            img.color = color;
            img.raycastTarget = false;
            var rt = img.rectTransform;
            rt.anchorMin = rt.anchorMax = viewport;
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(size, size);
        }

        public void ShowPause(bool show) => _pauseCard.SetActive(show);

        public void ShowGameOver(int roomsCleared, int best)
        {
            _gameOverText.text = roomsCleared == 1
                ? $"You cleared 1 room.\nBest run: {best}"
                : $"You cleared {roomsCleared} rooms.\nBest run: {best}";
            _gameOverCard.SetActive(true);
        }

        public void HideGameOver() => _gameOverCard.SetActive(false);

        /// <summary>Shows the helper button with this label, or hides it (null).</summary>
        public void SetAltButton(string label)
        {
            AltButton.gameObject.SetActive(!string.IsNullOrEmpty(label));
            if (!string.IsNullOrEmpty(label)) _altLabel.text = label;
        }

        public void SetPauseAvailable(bool available) => PauseButton.gameObject.SetActive(available);

        /// <summary>Viewport position (0..1) of the heart row, where a loot potion flies to.</summary>
        public Vector2 HeartsViewport
        {
            get
            {
                Vector2 size = CanvasRect.rect.size;
                Vector2 local = new Vector2(HeartsX + 120f, TopY - 33f); // middle of the heart row, from the top-left corner
                return new Vector2(local.x / Mathf.Max(1f, size.x), 1f + local.y / Mathf.Max(1f, size.y));
            }
        }

        static Sprite MakeHeartSprite()
        {
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n * n];
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Classic implicit heart: (x^2 + y^2 - 1)^3 - x^2 y^3 <= 0
                float fx = (x + 0.5f) / n * 2.6f - 1.3f;
                float fy = (y + 0.5f) / n * 2.6f - 1.25f;
                float a = fx * fx + fy * fy - 1f;
                float v = a * a * a - fx * fx * fy * fy * fy;
                float alpha = Mathf.Clamp01(-v * 40f + 0.5f);
                pixels[y * n + x] = new Color32(255, 255, 255, (byte)(alpha * 255));
            }
            tex.SetPixels32(pixels);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f));
        }
    }
}
