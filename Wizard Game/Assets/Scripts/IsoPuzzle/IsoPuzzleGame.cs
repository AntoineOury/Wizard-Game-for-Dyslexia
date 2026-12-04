using System.Collections;
using System.Collections.Generic;
using OtherwiseLabs.CreatureGame;   // LetterShapes (tracing) and VoiceLetterListener (speaking)
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// Iso Puzzle: a standalone roguelike perspective puzzle. One floating
    /// room at a time; a letter is hidden in each room as scattered
    /// ProBuilder shapes that only line up from one angle. Turn the room
    /// until the letter appears; the moment the player lets go close enough,
    /// the view locks in and the player traces the letter right over the
    /// shapes. Clear a room, a new random one rises in its place.
    ///
    /// Some rooms ask the player to SAY the letter out loud instead of
    /// tracing it (browser speech recognition through VoiceLetterListener).
    ///
    /// Three hearts. A failed trace (or saying a different letter) costs one. Clearing a room sometimes
    /// drops a health potion as loot: the letter vanishes, the potion falls
    /// onto the floor, and the player taps it to pick it up. It is used on
    /// the spot (no inventory, so with full hearts it fizzles). Out of hearts
    /// ends the run; the score is how many rooms were cleared.
    ///
    /// The run starts straight away (new, or the saved run when the menu
    /// asked to Continue). The run autosaves at each room, heart change and
    /// clear; the pause button offers Save &amp; exit (back to the menu, run
    /// kept) or Quit (back to the menu, run abandoned).
    ///
    /// Everything (camera, light, UI, rooms) is created at run time, so the
    /// scene only needs one GameObject with this component.
    /// </summary>
    public class IsoPuzzleGame : MonoBehaviour
    {
        enum State { Starting, Exploring, LockingIn, Tracing, Speaking, Cleared, Loot, Transition, GameOver }

        [Header("Run")]
        [Tooltip("Fixed seed for repeatable new runs while testing; 0 = a new run every time.")]
        public int seed = 0;

        [Header("Alignment")]
        [Tooltip("Degrees off the letter's view that still counts as lined up, in the first room.")]
        public float startTolerance = 7f;
        [Tooltip("Tolerance never gets tighter than this, however deep the run.")]
        public float minTolerance = 4f;
        [Tooltip("Letting go within this many times the tolerance locks the view onto the letter.")]
        public float lockInFactor = 1.6f;
        [Tooltip("Rooms before the letter can also hide above or below (tipping the view up/down).")]
        public int flatRooms = 3;

        [Header("Tracing")]
        [Range(0.2f, 0.95f)] public float traceAccuracyThreshold = 0.6f;
        [Tooltip("Idle seconds after the last stroke before the trace is graded (lets multi-stroke letters finish).")]
        public float evaluateDelay = 1.4f;

        [Header("Say-it-out-loud rooms")]
        [Tooltip("Share of rooms (from the second room on) where the letter is said out loud instead of traced. " +
                 "Only used where speech recognition is available (browser builds in Chrome/Edge/Safari, Windows).")]
        [Range(0f, 1f)] public float sayRoomChance = 0.35f;
        public string speechLanguage = "en-US";

        [Header("Mistakes")]
        public bool failedTraceCostsHeart = true;
        public bool wrongSpokenLetterCostsHeart = true;

        [Header("Potion loot (rolled after each cleared room)")]
        [Tooltip("Never at full hearts, and never two rooms in a row.")]
        [Range(0f, 1f)] public float potionChanceOneHeartDown = 0.3f;
        [Range(0f, 1f)] public float potionChanceTwoHeartsDown = 0.55f;

        static readonly Color InkColor = new Color(0.12f, 0.1f, 0.3f, 0.95f);
        static readonly Color GuideColor = new Color(0.45f, 0.7f, 1f, 0.9f);

        State _state;
        System.Random _rng;            // the current room's random stream
        int _runSeed;
        char _resumeLetter;            // set when continuing a saved run mid-room
        bool _paused;
        bool _roomInProgress;          // the current room is built and not yet cleared
        bool _sayRoom;                 // this room is said out loud instead of traced
        int _lastLootRoom = -10;
        VoiceLetterListener _voice;
        bool _inputBeforePause;
        IsoOrbitCamera _orbit;
        IsoHud _hud;
        IsoRoom _room;
        int _hearts;
        int _roomsCleared;
        int _failedTraces;
        bool _lockArmed;   // false right after "Turn again", until the view leaves the letter
        readonly Queue<char> _recentLetters = new Queue<char>();

        // Tracing.
        Vector2 _letterViewport;       // where the letter's centre sits on screen (0..1)
        Vector2 _unitPerViewport;      // viewport delta -> letter unit-box delta
        readonly List<Vector2> _drawn = new List<Vector2>();
        Vector2 _lastInk;
        bool _stroking;
        float _evaluateAt;

        float Tolerance => Mathf.Max(minTolerance, startTolerance - _roomsCleared * 0.4f);

        void Start()
        {
            Time.timeScale = 1f;
            IsoSave.ApplySettings();

            _orbit = IsoOrbitCamera.Create();
            _orbit.Tapped += OnTapped;
            _orbit.Camera.backgroundColor = new Color(0.93f, 0.9f, 0.95f);

            CreateLight();
            _hud = IsoHud.Create(transform);
            _hud.RetakeButton.onClick.AddListener(OnRetakePressed);
            _hud.TraceInsteadButton.onClick.AddListener(OnTraceInsteadPressed);

            _voice = gameObject.AddComponent<VoiceLetterListener>();
            _voice.language = speechLanguage;
            _voice.LetterHeard += OnLetterHeard;
            _hud.PauseButton.onClick.AddListener(Pause);
            _hud.ResumeButton.onClick.AddListener(Resume);
            _hud.SaveExitButton.onClick.AddListener(SaveAndExit);
            _hud.QuitButton.onClick.AddListener(QuitRun);
            _hud.AgainButton.onClick.AddListener(NewRun);
            _hud.MenuButton.onClick.AddListener(() => SceneManager.LoadScene(IsoLaunch.MenuScene));
            _hud.SetHint("");
            _hud.SetPlayingChrome(false);

            // No title card: straight into the run the menu asked for.
            IsoRunSave saved = IsoLaunch.ContinueRun ? IsoSave.LoadRun() : null;
            IsoLaunch.ContinueRun = false;
            if (saved != null && saved.hearts > 0) ContinueRun(saved);
            else NewRun();
        }

        void CreateLight() => IsoRoomBuilder.CreateSun(transform);

        // ------------------------------------------------------------------
        // Run flow
        // ------------------------------------------------------------------

        void NewRun()
        {
            if (_state != State.Starting && _state != State.GameOver) return;
            _hud.HideGameOver();
            _hud.SetPauseAvailable(true);
            _hearts = IsoHud.MaxHearts;
            _roomsCleared = 0;
            _recentLetters.Clear();
            _resumeLetter = '\0';
            _lastLootRoom = -10;
            _runSeed = seed != 0 ? seed : new System.Random().Next(1, int.MaxValue);
            _hud.SetHearts(_hearts);
            _hud.SetScore(0);
            StartCoroutine(SwapRoom());
        }

        void ContinueRun(IsoRunSave saved)
        {
            _runSeed = saved.runSeed;
            _roomsCleared = saved.roomsCleared;
            _hearts = Mathf.Clamp(saved.hearts, 1, IsoHud.MaxHearts);
            _lastLootRoom = saved.lastLootRoom;
            _recentLetters.Clear();
            foreach (char c in saved.recentLetters ?? "") _recentLetters.Enqueue(c);
            _resumeLetter = string.IsNullOrEmpty(saved.currentLetter) ? '\0' : saved.currentLetter[0];
            _hud.SetHearts(_hearts);
            _hud.SetScore(_roomsCleared);
            StartCoroutine(SwapRoom());
        }

        /// <summary>Autosave: everything needed to rebuild this point of the run.</summary>
        void SaveRun(bool roomInProgress)
        {
            if (_hearts <= 0) { IsoSave.ClearRun(); return; }
            IsoSave.SaveRun(new IsoRunSave
            {
                runSeed = _runSeed,
                roomsCleared = _roomsCleared,
                hearts = _hearts,
                recentLetters = new string(_recentLetters.ToArray()),
                currentLetter = roomInProgress && _room != null ? _room.Letter.ToString() : "",
                lastLootRoom = _lastLootRoom,
            });
        }

        // ------------------------------------------------------------------
        // Pause
        // ------------------------------------------------------------------

        void Pause()
        {
            if (_paused || _state == State.GameOver) return;
            _paused = true;
            _inputBeforePause = _orbit.InputEnabled;
            _orbit.InputEnabled = false;
            _orbit.CancelPress();
            _stroking = false;
            Time.timeScale = 0f;
            _hud.ShowPause(true);
        }

        /// <summary>Cancel: close the pop-up and carry on exactly where the game was.</summary>
        void Resume()
        {
            if (!_paused) return;
            _paused = false;
            _hud.ShowPause(false);
            Time.timeScale = 1f;
            _orbit.InputEnabled = _inputBeforePause;
        }

        void SaveAndExit()
        {
            // Mid-room saves bring the same room back; after a clear, the next one.
            SaveRun(_roomInProgress);
            Time.timeScale = 1f;
            SceneManager.LoadScene(IsoLaunch.MenuScene);
        }

        void QuitRun()
        {
            IsoSave.ClearRun();
            Time.timeScale = 1f;
            SceneManager.LoadScene(IsoLaunch.MenuScene);
        }

        IEnumerator SwapRoom()
        {
            _state = State.Transition;
            _orbit.InputEnabled = false;
            _hud.SetPlayingChrome(false);
            _hud.ShowTracing(false);
            _hud.SetHint("");

            // Old room sinks away.
            if (_room != null && _room.Root != null)
            {
                Transform old = _room.Root;
                for (float t = 0f; t < 1f; t += Time.deltaTime / 0.45f)
                {
                    float k = t * t;
                    old.localPosition = Vector3.down * (k * 6f);
                    old.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, k);
                    yield return null;
                }
                Destroy(old.gameObject);
            }

            _room = BuildRoom();
            _failedTraces = 0;
            _lockArmed = true;
            _roomInProgress = true;
            SaveRun(true);

            // Start well away from the answer.
            float offset = Mathf.Lerp(80f, 170f, (float)_rng.NextDouble()) * (_rng.NextDouble() < 0.5 ? -1f : 1f);
            float startPitch = _orbit.PitchLocked ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(20f, 60f, (float)_rng.NextDouble());
            _orbit.SetView(_room.TargetYaw + offset, startPitch);

            // New room rises in, background colour crossfades.
            Color fromBg = _orbit.Camera.backgroundColor;
            Transform root = _room.Root;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.55f)
            {
                float k = 1f - (1f - t) * (1f - t);
                root.localPosition = Vector3.down * ((1f - k) * 5f);
                root.localScale = Vector3.one * Mathf.Lerp(0.7f, 1f, k);
                _orbit.Camera.backgroundColor = Color.Lerp(fromBg, _room.Background, k);
                yield return null;
            }
            root.localPosition = Vector3.zero;
            root.localScale = Vector3.one;
            _orbit.Camera.backgroundColor = _room.Background;

            _state = State.Exploring;
            _orbit.InputEnabled = true;
            _hud.SetHint(_roomsCleared == 0
                ? "Drag to turn the room. Find the letter hiding in the shapes!"
                : (_orbit.PitchLocked ? "Find this room's letter!" : "Drag up and down too, this letter may hide above or below."));
        }

        IsoRoom BuildRoom()
        {
            // Every room has its own random streams derived from the run seed
            // and room number, so a saved run rebuilds the very same room.
            int roomSeed = unchecked(_runSeed * 486187739 + (_roomsCleared + 1) * 16777619);
            _rng = new System.Random(roomSeed);
            var letterRng = new System.Random(unchecked(roomSeed ^ 0x5bd1e995));

            char letter;
            if (_resumeLetter != '\0') { letter = _resumeLetter; _resumeLetter = '\0'; }
            else letter = PickLetter(letterRng);

            // Trace or say? Drawn from its own stream so the room is the same either way.
            var modeRng = new System.Random(unchecked(roomSeed ^ 0x3c6ef372));
            _sayRoom = _roomsCleared >= 1 && modeRng.NextDouble() < sayRoomChance && _voice.IsSupported;

            bool flat = _roomsCleared < flatRooms;
            _orbit.PitchLocked = flat;
            var recipe = new IsoRoomRecipe
            {
                Letter = letter,
                TargetYaw = (float)_rng.NextDouble() * 360f,
                TargetPitch = flat ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(22f, 58f, (float)_rng.NextDouble()),
                PropCount = Mathf.Min(5 + _roomsCleared * 2, 20),
            };
            return IsoRoomBuilder.Build(recipe, _rng, transform);
        }

        char PickLetter(System.Random rng)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                char letter = (char)('A' + rng.Next(26));
                if (_recentLetters.Contains(letter)) continue;
                _recentLetters.Enqueue(letter);
                while (_recentLetters.Count > 8) _recentLetters.Dequeue();
                return letter;
            }
            return (char)('A' + rng.Next(26));
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (_paused) Resume();
                else Pause();
            }
            if (_paused) return;

            switch (_state)
            {
                case State.Exploring:
                    UpdateExploring();
                    break;
                case State.Tracing:
                    UpdateTracing();
                    break;
                case State.Speaking:
                    _hud.SetSubHint(VoiceStatusLine());
                    break;
            }
        }

        float LockRadius => Tolerance * lockInFactor;

        void UpdateExploring()
        {
            float error = _orbit.AngleTo(_room.TargetYaw, _room.TargetPitch);

            if (!_lockArmed)
            {
                if (error > LockRadius * 1.5f) _lockArmed = true;
                return;
            }
            // Light lock-in: once the player lets go close enough, the room
            // clicks onto the exact view and tracing starts by itself.
            if (!_orbit.IsHeld && !_orbit.IsEasing && error <= LockRadius)
                LockIn();
        }

        // ------------------------------------------------------------------
        // Lock in, then trace
        // ------------------------------------------------------------------

        void LockIn()
        {
            _state = State.LockingIn;
            _orbit.InputEnabled = false;
            _orbit.CancelPress();
            _hud.SetHint("It lines up!");
            _orbit.EaseTo(_room.TargetYaw, _room.TargetPitch, 0.3f, () => StartCoroutine(_sayRoom ? BeginSpeaking() : BeginTracing()));
        }

        IEnumerator BeginTracing()
        {
            yield return new WaitForSeconds(0.15f); // a beat on the locked view
            Camera cam = _orbit.Camera;

            // Map screen (viewport) positions to the letter's unit box.
            Vector3 c = cam.WorldToViewportPoint(_room.LetterCenter);
            _letterViewport = new Vector2(c.x, c.y);
            float viewHeight = cam.orthographicSize * 2f;
            _unitPerViewport = new Vector2(viewHeight * cam.aspect / _room.LetterHeight, viewHeight / _room.LetterHeight);

            _hud.ShowTracing(true);
            _hud.SetPlayingChrome(true);
            _hud.SetHint("Trace the letter!");
            if (_failedTraces > 0) ShowGuide();
            _drawn.Clear();
            _stroking = false;
            _evaluateAt = 0f;
            _state = State.Tracing;
        }

        // ------------------------------------------------------------------
        // Say the letter out loud
        // ------------------------------------------------------------------

        static readonly char[] AllLetters = "ABCDEFGHIJKLMNOPQRSTUVWXYZ".ToCharArray();

        IEnumerator BeginSpeaking()
        {
            yield return new WaitForSeconds(0.15f);
            _hud.SetPlayingChrome(true, true);
            _hud.SetHint("Say the letter out loud!");
            _hud.SetSubHint("");
            // Listen for every letter, so saying a different one (b for d...)
            // is heard as that letter rather than ignored.
            _voice.StartListening(AllLetters);
            _state = State.Speaking;
        }

        string VoiceStatusLine()
        {
            string status = _voice.StatusReport ?? "";
            if (status.StartsWith("Listening!")) return "Listening...";
            return status;
        }

        void OnLetterHeard(char letter)
        {
            if (_paused || _state != State.Speaking) return;
            letter = char.ToUpperInvariant(letter);
            if (letter == _room.Letter)
            {
                _voice.StopListening();
                _hud.SetSubHint("");
                StartCoroutine(RoomCleared());
                return;
            }
            _hud.SetHint($"That sounded like \"{letter}\". Look again and say the letter!");
            if (wrongSpokenLetterCostsHeart) LoseHeart();
        }

        /// <summary>No-penalty way out of a say-it room (no microphone, noisy room...).</summary>
        void OnTraceInsteadPressed()
        {
            if (_state != State.Speaking) return;
            _voice.StopListening();
            _hud.SetSubHint("");
            _state = State.LockingIn;
            StartCoroutine(BeginTracing());
        }

        void OnRetakePressed()
        {
            if (_state != State.Tracing && _state != State.Speaking) return;
            _voice.StopListening();
            _hud.SetSubHint("");
            _hud.ShowTracing(false);
            _hud.SetPlayingChrome(false);
            _hud.SetHint("Turn the room away, then line it up again when you're ready.");
            _lockArmed = false;
            _state = State.Exploring;
            _orbit.InputEnabled = true;
        }

        // ------------------------------------------------------------------
        // Tracing over the locked view
        // ------------------------------------------------------------------

        void UpdateTracing()
        {
            Vector2 viewport = IsoPointer.Viewport;

            if (Input.GetMouseButtonDown(0) && !_orbit.PointerOverButton())
            {
                _stroking = true;
                _evaluateAt = 0f; // a new stroke pauses grading
                Ink(viewport, true);
            }
            else if (_stroking && Input.GetMouseButton(0))
            {
                Ink(viewport, false);
            }
            else if (_stroking && Input.GetMouseButtonUp(0))
            {
                _stroking = false;
                if (_drawn.Count >= 8) _evaluateAt = Time.time + evaluateDelay;
            }

            if (_evaluateAt > 0f && !_stroking && Time.time >= _evaluateAt)
                Evaluate();
        }

        void Ink(Vector2 viewport, bool force)
        {
            Vector2 unit = Vector2.Scale(viewport - _letterViewport, _unitPerViewport);
            if (Mathf.Abs(unit.x) > 1.2f || Mathf.Abs(unit.y) > 1.2f) return; // far off the letter
            if (!force && (unit - _lastInk).sqrMagnitude < 0.0008f) return;
            _lastInk = unit;
            _drawn.Add(unit);
            _hud.Dot(viewport, 22f, InkColor);
        }

        void Evaluate()
        {
            _evaluateAt = 0f;
            float accuracy = LetterShapes.ScoreTrace(_drawn, _room.Letter);
            if (accuracy >= traceAccuracyThreshold)
            {
                StartCoroutine(RoomCleared());
                return;
            }

            _failedTraces++;
            _drawn.Clear();
            _hud.ClearTrace();
            ShowGuide();
            _hud.SetHint("Not quite. Follow the blue dots and try again.");
            if (failedTraceCostsHeart) LoseHeart();
        }

        /// <summary>After a miss, dots show how the letter is formed, right over the shapes.</summary>
        void ShowGuide()
        {
            foreach (Vector2 p in LetterShapes.SamplePath(_room.Letter, 0.07f))
            {
                Vector2 viewport = _letterViewport + new Vector2(p.x / _unitPerViewport.x, p.y / _unitPerViewport.y);
                _hud.Dot(viewport, 16f, GuideColor);
            }
        }

        IEnumerator RoomCleared()
        {
            _state = State.Cleared;
            _roomsCleared++;
            _hud.SetScore(_roomsCleared);
            _hud.SetPlayingChrome(false);
            _hud.SetHint($"Yes! That's the letter {_room.Letter}!");
            _roomInProgress = false;
            SaveRun(false);
            yield return new WaitForSeconds(1.1f);
            _hud.ShowTracing(false);

            // Balanced loot: only when hurt (more likely the more hurt), and
            // never in two rooms back to back.
            int missing = IsoHud.MaxHearts - _hearts;
            float chance = missing <= 0 ? 0f : (missing == 1 ? potionChanceOneHeartDown : potionChanceTwoHeartsDown);
            bool cooledDown = _roomsCleared - _lastLootRoom >= 2;
            if (cooledDown && _rng.NextDouble() < chance)
            {
                _lastLootRoom = _roomsCleared;
                SaveRun(false);
                yield return LootDrop();
            }

            yield return new WaitForSeconds(0.3f);
            StartCoroutine(SwapRoom());
        }

        // ------------------------------------------------------------------
        // Potion loot
        // ------------------------------------------------------------------

        const float PotionSize = 1.4f;
        IsoPotion _loot;
        bool _lootTapped;

        /// <summary>
        /// The traced letter melts away, a potion drops out of where it was
        /// and lands on the floor, and the room waits for the player to tap
        /// it. Picked up, it flies into the hearts (+1). Potions can't be
        /// kept, so with full hearts it fizzles away instead.
        /// </summary>
        IEnumerator LootDrop()
        {
            // 1. The letter disappears.
            var pieces = new List<Transform>();
            foreach (GameObject piece in _room.LetterPieces)
                if (piece != null) pieces.Add(piece.transform);
            var scales = new List<Vector3>();
            foreach (Transform piece in pieces) scales.Add(piece.localScale);
            for (float k = 0f; k < 1f; k += Time.deltaTime / 0.45f)
            {
                float shrink = 1f - k * k;
                for (int i = 0; i < pieces.Count; i++)
                    if (pieces[i] != null) pieces[i].localScale = scales[i] * shrink;
                yield return null;
            }
            foreach (Transform piece in pieces)
                if (piece != null) Destroy(piece.gameObject);
            _room.LetterPieces.Clear();

            // 2. The potion drops to the floor with a little bounce.
            _loot = IsoPotion.Create(transform, Vector3.zero);
            _loot.Idle = false;
            Transform t = _loot.transform;
            t.localScale = Vector3.one * PotionSize;
            Vector3 top = _room.LetterCenter;
            Vector3 rest = new Vector3(top.x, 0.62f, top.z);
            for (float k = 0f; k < 1f; k += Time.deltaTime / 0.65f)
            {
                // Fall (ease-in), then one small bounce in the last third.
                float y = k < 0.66f
                    ? Mathf.Lerp(top.y, rest.y, Mathf.Pow(k / 0.66f, 2f))
                    : rest.y + Mathf.Sin((k - 0.66f) / 0.34f * Mathf.PI) * 0.35f;
                t.position = new Vector3(rest.x, y, rest.z);
                t.Rotate(0f, 240f * Time.deltaTime, 0f, Space.World);
                yield return null;
            }
            t.position = rest;
            _loot.Rest(t.localPosition);

            // 3. Wait for the tap. The room can still be turned to look at it.
            _lootTapped = false;
            _state = State.Loot;
            _orbit.InputEnabled = true;
            _hud.SetHint("Loot! Tap the potion to pick it up.");
            while (!_lootTapped) yield return null;
            _orbit.InputEnabled = false;
            _state = State.Cleared;

            // 4. Use it on the spot.
            _loot.Idle = false;
            if (_hearts >= IsoHud.MaxHearts)
            {
                _hud.SetHint("Your hearts are full, and potions can't be saved. It fizzles away.");
                _loot.Drink();
                _loot = null;
                yield return new WaitForSeconds(1.2f);
                yield break;
            }

            Camera cam = _orbit.Camera;
            Vector2 hv = _hud.HeartsViewport;
            Vector3 target = cam.ViewportToWorldPoint(new Vector3(hv.x, hv.y, cam.nearClipPlane + 5f));
            Vector3 from = t.position;
            for (float k = 0f; k < 1f; k += Time.deltaTime / 0.55f)
            {
                float e = k * k;
                t.position = Vector3.Lerp(from, target, e);
                t.localScale = Vector3.one * Mathf.Lerp(PotionSize, PotionSize * 0.35f, e);
                yield return null;
            }
            Destroy(_loot.gameObject);
            _loot = null;
            _hearts = Mathf.Min(IsoHud.MaxHearts, _hearts + 1);
            _hud.SetHearts(_hearts);
            SaveRun(_roomInProgress);
            _hud.Flash(new Color(1f, 0.55f, 0.7f), 0.45f);
            _hud.SetHint("Glug! One heart back.");
            yield return new WaitForSeconds(0.8f);
        }

        void OnTapped(Vector2 viewport)
        {
            if (_state != State.Loot || _loot == null) return;
            Ray ray = _orbit.Camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, 200f) && hit.collider.GetComponentInParent<IsoPotion>() == _loot)
                _lootTapped = true;
        }

        void LoseHeart()
        {
            _hearts = Mathf.Max(0, _hearts - 1);
            _hud.SetHearts(_hearts);
            _hud.ShakeHearts();
            _hud.Flash(new Color(0.9f, 0.2f, 0.25f), 0.35f);
            SaveRun(_roomInProgress);
            if (_hearts == 0) StartCoroutine(GameOver());
        }

        IEnumerator GameOver()
        {
            _state = State.GameOver;
            _orbit.InputEnabled = false;
            _hud.SetPlayingChrome(false);
            _hud.SetPauseAvailable(false);
            _hud.SetSubHint("");
            _voice.StopListening();
            IsoSave.ClearRun();
            int best = Mathf.Max(_roomsCleared, IsoSave.Best);
            IsoSave.Best = best;
            yield return new WaitForSeconds(1.1f);
            _hud.ShowTracing(false);
            _hud.SetHint("");
            _hud.ShowGameOver(_roomsCleared, best);
        }

        void OnDestroy() => Time.timeScale = 1f;

    }
}
