using System.Collections;
using System.Collections.Generic;
using OtherwiseLabs.CreatureGame;   // LetterShapes (tracing)
using UnityEngine;
using UnityEngine.SceneManagement;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// Iso Puzzle: a standalone roguelike perspective puzzle. One floating
    /// room at a time; letters are hidden in each room as scattered
    /// ProBuilder shapes that only line up from one angle. Turn the room
    /// until a letter appears; the moment the player lets go close enough,
    /// the view locks in and the player traces it (or says it out loud).
    /// A finished letter cleans itself up, flying out of the room piece by
    /// piece; when the room is done, it refurnishes itself in place with the
    /// next room's shapes (no zooming out).
    ///
    /// Three kinds of room:
    /// - Trace: trace the letter.
    /// - Say: say the letter out loud (where speech recognition exists).
    /// - Digraph (later in a run, once the player knows both letters): two
    ///   letters hide at two angles. Find, trace and say the first, then the
    ///   second, then say the sound they make together ("sh").
    ///
    /// Three hearts. A failed trace or saying a different letter costs one.
    /// A cleared room may drop a potion (never at full hearts, never twice in
    /// a row): tap it to drink it. Out of hearts ends the run; the score is
    /// how many rooms were cleared. The run autosaves; the pause button
    /// offers Save &amp; exit or Quit (abandon the run).
    ///
    /// Everything (camera, light, UI, rooms) is created at run time, so the
    /// scene only needs one GameObject with this component.
    /// </summary>
    public partial class IsoPuzzleGame : MonoBehaviour
    {
        enum State { Starting, Exploring, LockingIn, Tracing, Speaking, Busy, Loot, Transition, GameOver }
        enum RoomKind { Trace, Say, Digraph, WordBoss, MirrorBoss }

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
        [Tooltip("Seconds the view must rest, let go, on a letter before it snaps. Gives the player a moment to notice the letter themselves.")]
        public float lockInDelay = 0.4f;
        [Tooltip("Rooms before letters can also hide above or below (tipping the view up/down).")]
        public int flatRooms = 3;

        [Header("Tracing")]
        [Range(0.2f, 0.95f)] public float traceAccuracyThreshold = 0.6f;
        [Tooltip("Idle seconds after the last stroke before the trace is graded (lets multi-stroke letters finish).")]
        public float evaluateDelay = 1.4f;

        [Header("Say-it-out-loud rooms")]
        [Tooltip("Share of single-letter rooms (from the second room on) where the letter is said instead of traced. " +
                 "Only where speech recognition exists (browser builds in Chrome/Edge/Safari, Windows).")]
        [Range(0f, 1f)] public float sayRoomChance = 0.35f;
        public string speechLanguage = "en-US";

        [Header("Digraph rooms")]
        [Tooltip("Digraph rooms are shuffled in among single-letter rooms once this many rooms are cleared (6 = from room 7 on).")]
        public int digraphStartRoom = 6;
        [Range(0f, 1f)] public float digraphChanceAtStart = 0.3f;
        [Range(0f, 1f)] public float digraphChanceMax = 0.6f;
        [Tooltip("Rooms after digraphStartRoom to ramp from the start chance to the max chance.")]
        public int digraphRampRooms = 10;

        [Header("Boss rooms")]
        [Tooltip("Every Nth room is a boss room (5 = rooms 5, 10, 15...). Bosses take turns: Word Builder, then Mirror Trickster. 0 = no bosses.")]
        public int bossEvery = 5;
        [Tooltip("Rounds (health pips) in a Mirror Trickster fight.")]
        public int mirrorRounds = 3;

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
        RoomKind _kind;
        System.Random _rng;            // the current room's random stream
        int _runSeed;
        string _resumeLetters;         // set when continuing a saved run mid-room
        bool _paused;
        bool _inputBeforePause;
        bool _roomInProgress;          // the current room is built and not yet cleared
        int _lastLootRoom = -10;
        bool _lastRoomWasDigraph;      // so digraph rooms never come back to back
        IsoOrbitCamera _orbit;
        IsoHud _hud;
        IsoSpeech _speech;
        IsoRoom _room;
        int _letterIndex;              // the hidden letter locked in / being worked on
        bool[] _letterDone;            // digraph letters can be found in either order
        int _hearts;
        int _roomsCleared;
        int _failedTraces;
        bool _lockArmed;
        float _restingOnLetterFor;     // seconds the view has rested, let go, on a letter
        readonly Queue<char> _recentLetters = new Queue<char>();

        // Tracing.
        Vector2 _letterViewport;       // where the letter's centre sits on screen (0..1)
        Vector2 _unitPerViewport;      // viewport delta -> letter unit-box delta
        readonly List<Vector2> _drawn = new List<Vector2>();
        Vector2 _lastInk;
        bool _stroking;
        float _evaluateAt;
        System.Action _onTraced;

        // Speaking.
        string _speakTarget;           // "B", or "SH" for a digraph sound
        int _soundAlikeHeard;          // times a sound-alike letter (N for M) was heard for this target

        // Letter names speech recognizers often can't tell apart ("em"/"en",
        // "ef"/"es"). Hearing the sound-alike never costs a heart, and the
        // second time in a row it counts as the right letter.
        static readonly string[] SoundAlikeLetters = { "MN", "FS" };

        static bool SoundsAlike(string a, string b)
        {
            if (a == null || b == null || a.Length != 1 || b.Length != 1) return false;
            foreach (string group in SoundAlikeLetters)
                if (group.IndexOf(a[0]) >= 0 && group.IndexOf(b[0]) >= 0) return true;
            return false;
        }
        System.Action _onSpoken;

        float Tolerance => Mathf.Max(minTolerance, startTolerance - _roomsCleared * 0.4f);
        float LockRadius => Tolerance * lockInFactor;
        IsoHiddenLetter Current => _room.Hidden[_letterIndex];
        bool SpeechAvailable => _speech.IsSupported;

        void Start()
        {
            Time.timeScale = 1f;
            IsoSave.ApplySettings();

            _orbit = IsoOrbitCamera.Create();
            _orbit.Tapped += OnTapped;
            _orbit.Camera.backgroundColor = new Color(0.93f, 0.9f, 0.95f);

            IsoRoomBuilder.CreateSun(transform);
            _hud = IsoHud.Create(transform);
            _hud.AltButton.onClick.AddListener(OnAltPressed);
            _hud.PauseButton.onClick.AddListener(Pause);
            _hud.ResumeButton.onClick.AddListener(Resume);
            _hud.SaveExitButton.onClick.AddListener(SaveAndExit);
            _hud.QuitButton.onClick.AddListener(QuitRun);
            _hud.AgainButton.onClick.AddListener(NewRun);
            _hud.MenuButton.onClick.AddListener(() => SceneManager.LoadScene(IsoLaunch.MenuScene));
            _hud.SetHint("");
            _hud.SetAltButton(null);

            _speech = gameObject.AddComponent<IsoSpeech>();
            _speech.language = speechLanguage;
            _speech.Heard += OnHeard;
            _speech.HeardOther += OnHeardOther;

            // No title card: straight into the run the menu asked for.
            IsoRunSave saved = IsoLaunch.ContinueRun ? IsoSave.LoadRun() : null;
            IsoLaunch.ContinueRun = false;
            if (saved != null && saved.hearts > 0) ContinueRun(saved);
            else NewRun();
        }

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
            _resumeLetters = null;
            _lastLootRoom = -10;
            _lastRoomWasDigraph = false;
            _bossRound = 0;
            _hud.HideBoss();
            _runSeed = seed != 0 ? seed : new System.Random().Next(1, int.MaxValue);
            _hud.SetHearts(_hearts);
            _hud.SetScore(0);
            StartCoroutine(NextRoom());
        }

        void ContinueRun(IsoRunSave saved)
        {
            _runSeed = saved.runSeed;
            _roomsCleared = saved.roomsCleared;
            _hearts = Mathf.Clamp(saved.hearts, 1, IsoHud.MaxHearts);
            _lastLootRoom = saved.lastLootRoom;
            _lastRoomWasDigraph = saved.lastRoomWasDigraph;
            _bossRound = 0;
            _recentLetters.Clear();
            foreach (char c in saved.recentLetters ?? "") _recentLetters.Enqueue(c);
            _resumeLetters = string.IsNullOrEmpty(saved.currentLetter) ? null : saved.currentLetter;
            _hud.SetHearts(_hearts);
            _hud.SetScore(_roomsCleared);
            StartCoroutine(NextRoom());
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
                currentLetter = roomInProgress && _room != null ? _room.Letters : "",
                lastLootRoom = _lastLootRoom,
                lastRoomWasDigraph = _lastRoomWasDigraph,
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
            IsoSfx.SetScribble(0f);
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

        // ------------------------------------------------------------------
        // Rooms: built, then refurnished in place (no zooming out)
        // ------------------------------------------------------------------

        IEnumerator NextRoom()
        {
            _state = State.Transition;
            _orbit.InputEnabled = false;
            _hud.SetAltButton(null);
            _hud.ShowTracing(false);
            _hud.SetHint("");
            _hud.SetSubHint("");

            IsoRoom old = _room;

            // The old room's leftover shapes (and any letter left after a game
            // over) tuck themselves away.
            if (old != null)
            {
                var leaving = new List<GameObject>(old.Props);
                foreach (IsoHiddenLetter hidden in old.Hidden) leaving.AddRange(hidden.Pieces);
                yield return ShrinkAway(leaving, 0.4f, Mathf.Min(0.015f, 0.4f / Mathf.Max(1, leaving.Count)));
            }

            _room = BuildRoom();
            _letterIndex = 0;
            _letterDone = new bool[_room.Hidden.Count];
            _failedTraces = 0;
            _lockArmed = true;
            _roomInProgress = true;
            SaveRun(true);

            // Same island, new furniture: swap the platform instantly (same
            // shape, new colours) and let the new shapes pop in.
            if (old != null) Destroy(old.Root.gameObject);
            var arriving = new List<GameObject>(_room.Props);
            foreach (IsoHiddenLetter hidden in _room.Hidden) arriving.AddRange(hidden.Pieces);
            Shuffle(arriving, _rng);
            var targetScales = new List<Vector3>();
            foreach (GameObject go in arriving) { targetScales.Add(go.transform.localScale); go.transform.localScale = Vector3.zero; }

            // Turn to a starting view well away from the first letter, gently.
            // In a digraph room the start must also be well away from the
            // second letter, since either letter can be found first.
            float offset = 0f;
            for (int tries = 0; tries < 12; tries++)
            {
                offset = Mathf.Lerp(80f, 170f, (float)_rng.NextDouble()) * (_rng.NextDouble() < 0.5 ? -1f : 1f);
                bool clear = true;
                foreach (IsoHiddenLetter hidden in _room.Hidden)
                    if (Mathf.Abs(Mathf.DeltaAngle(Current.TargetYaw + offset, hidden.TargetYaw)) < 60f) clear = false;
                if (clear) break;
            }
            float startPitch = _orbit.PitchLocked ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(20f, 60f, (float)_rng.NextDouble());
            float turnTime = old != null ? 0.9f : 0.01f;
            if (old != null) _orbit.EaseTo(Current.TargetYaw + offset, startPitch, turnTime);
            else _orbit.SetView(Current.TargetYaw + offset, startPitch);

            Color fromBg = _orbit.Camera.backgroundColor;
            const float popEach = 0.35f;
            float stagger = arriving.Count > 0 ? Mathf.Min(0.03f, 0.8f / arriving.Count) : 0f;
            float total = Mathf.Max(turnTime, popEach + stagger * arriving.Count);
            var popped = new bool[arriving.Count];
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                _orbit.Camera.backgroundColor = Color.Lerp(fromBg, _room.Background, Mathf.Clamp01(t / 0.6f));
                for (int i = 0; i < arriving.Count; i++)
                {
                    if (arriving[i] == null) continue;
                    float k = Mathf.Clamp01((t - i * stagger) / popEach);
                    if (k > 0f && !popped[i]) { popped[i] = true; IsoSfx.Play(IsoSfx.Sound.Pop, 0.5f); }
                    float pop = k < 1f ? Mathf.Sin(k * Mathf.PI * 0.5f) * (1f + 0.2f * Mathf.Sin(k * Mathf.PI)) : 1f;
                    arriving[i].transform.localScale = targetScales[i] * pop;
                }
                yield return null;
            }
            for (int i = 0; i < arriving.Count; i++)
                if (arriving[i] != null) arriving[i].transform.localScale = targetScales[i];
            _orbit.Camera.backgroundColor = _room.Background;

            RefreshBossHud();
            BeginExploring();
        }

        IsoRoom BuildRoom()
        {
            // Every room has its own random streams derived from the run seed
            // and room number, so a saved run rebuilds the very same room.
            int roomSeed = unchecked(_runSeed * 486187739 + (_roomsCleared + 1) * 16777619);
            _rng = new System.Random(roomSeed);
            var letterRng = new System.Random(unchecked(roomSeed ^ 0x5bd1e995));
            var modeRng = new System.Random(unchecked(roomSeed ^ 0x3c6ef372));
            double digraphRoll = modeRng.NextDouble();
            double sayRoll = modeRng.NextDouble();

            // Views are always drawn the same way, whatever the room turns out to hold.
            bool flat = _roomsCleared < flatRooms;
            _orbit.PitchLocked = flat;
            if (IsBossRoom(_roomsCleared + 1))
            {
                _resumeLetters = null;   // a resumed boss starts over from its first round
                return BuildBossRoom(roomSeed, flat);
            }
            float yaw1 = (float)_rng.NextDouble() * 360f;
            float pitch1 = flat ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(22f, 58f, (float)_rng.NextDouble());
            float yaw2 = yaw1 + Mathf.Lerp(110f, 250f, (float)_rng.NextDouble());
            float pitch2 = flat ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(22f, 58f, (float)_rng.NextDouble());

            string letters;
            if (!string.IsNullOrEmpty(_resumeLetters)) { letters = _resumeLetters; _resumeLetters = null; }
            else letters = PickDigraph(letterRng, digraphRoll) ?? PickLetter(letterRng).ToString();

            if (letters.Length > 1) _kind = RoomKind.Digraph;
            else _kind = _roomsCleared >= 1 && sayRoll < sayRoomChance && SpeechAvailable ? RoomKind.Say : RoomKind.Trace;

            var recipe = new IsoRoomRecipe
            {
                Letters = letters,
                TargetYaws = letters.Length > 1 ? new[] { yaw1, yaw2 } : new[] { yaw1 },
                TargetPitches = letters.Length > 1 ? new[] { pitch1, pitch2 } : new[] { pitch1 },
                PropCount = Mathf.Min(5 + _roomsCleared * 2, 20),
            };
            return IsoRoomBuilder.Build(recipe, _rng, transform);
        }

        /// <summary>
        /// Past room digraphStartRoom, digraph rooms are shuffled in among the
        /// single-letter rooms, a little more often the deeper the run goes.
        /// Never two digraph rooms in a row, and a digraph whose letters came
        /// up recently is passed over when another one is free.
        /// </summary>
        string PickDigraph(System.Random rng, double roll)
        {
            if (_roomsCleared < digraphStartRoom) return null;
            float ramp = digraphRampRooms > 0 ? Mathf.Clamp01((_roomsCleared - digraphStartRoom) / (float)digraphRampRooms) : 1f;
            if (roll >= Mathf.Lerp(digraphChanceAtStart, digraphChanceMax, ramp)) return null;

            if (_lastRoomWasDigraph) return null;

            var fresh = new List<string>();
            foreach (IsoDigraphs.Digraph d in IsoDigraphs.All)
                if (!_recentLetters.Contains(d.Letters[0]) || !_recentLetters.Contains(d.Letters[1]))
                    fresh.Add(d.Letters);
            string picked = fresh.Count > 0
                ? fresh[rng.Next(fresh.Count)]
                : IsoDigraphs.All[rng.Next(IsoDigraphs.All.Length)].Letters;
            Remember(picked[0]);
            Remember(picked[1]);
            return picked;
        }

        char PickLetter(System.Random rng)
        {
            for (int tries = 0; tries < 30; tries++)
            {
                char letter = (char)('A' + rng.Next(26));
                if (!_recentLetters.Contains(letter)) return Remember(letter);
            }
            return (char)('A' + rng.Next(26));
        }

        char Remember(char letter)
        {
            _recentLetters.Enqueue(letter);
            while (_recentLetters.Count > 8) _recentLetters.Dequeue();
            return letter;
        }

        void BeginExploring()
        {
            _state = State.Exploring;
            _orbit.InputEnabled = true;
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            if (IsBoss)
                _hud.SetHint(BossExploreHint());
            else if (_kind == RoomKind.Digraph)
                _hud.SetHint(LettersLeft() == _room.Hidden.Count ? "Two letters hide in this room! Find them." : "Now find the other letter!");
            else if (_roomsCleared == 0)
                _hud.SetHint("Drag to turn the room. Find the letter hiding in the shapes!");
            else if (_roomsCleared == flatRooms)
                _hud.SetHint("Drag up and down too, this letter may hide above or below.");
            else
                _hud.SetHint("");   // the controls are known by now: keep the screen clear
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
                    _hud.SetSubHint(_speech.StatusReport);
                    break;
            }
        }

        int LettersLeft()
        {
            int left = 0;
            foreach (bool done in _letterDone) if (!done) left++;
            return left;
        }

        void UpdateExploring()
        {
            // Any letter still hiding can be found, in any order: aim at the closest.
            float error = float.MaxValue;
            for (int i = 0; i < _room.Hidden.Count; i++)
            {
                if (_letterDone[i]) continue;
                float e = _orbit.AngleTo(_room.Hidden[i].TargetYaw, _room.Hidden[i].TargetPitch);
                if (e < error) { error = e; _letterIndex = i; }
            }
            if (!_lockArmed)
            {
                if (error > LockRadius * 1.5f) _lockArmed = true;
                return;
            }
            // Light lock-in: once the player lets go close enough, the room
            // clicks onto the exact view and the letter's task starts by itself.
            // A short dwell first, so the player has a moment to see the
            // letter form before the game snaps it into place.
            if (!_orbit.IsHeld && !_orbit.IsEasing && error <= LockRadius)
            {
                _restingOnLetterFor += Time.deltaTime;
                if (_restingOnLetterFor >= lockInDelay) { _restingOnLetterFor = 0f; LockIn(); }
            }
            else _restingOnLetterFor = 0f;
        }

        // ------------------------------------------------------------------
        // Lock in, then the letter's task
        // ------------------------------------------------------------------

        void LockIn()
        {
            _state = State.LockingIn;
            _orbit.InputEnabled = false;
            _orbit.CancelPress();
            _hud.SetHint("It lines up!");
            IsoSfx.Play(IsoSfx.Sound.LockIn);
            _orbit.EaseTo(Current.TargetYaw, Current.TargetPitch, 0.3f, () => StartCoroutine(AfterLockIn()));
        }

        IEnumerator AfterLockIn()
        {
            yield return new WaitForSeconds(0.15f); // a beat on the locked view
            switch (_kind)
            {
                case RoomKind.Say:
                    BeginSpeakingLetter("Say the letter out loud!", "Trace instead", () => LetterDone());
                    break;
                case RoomKind.MirrorBoss:
                    if (Current.Mirrored) StartCoroutine(DecoyCaught());
                    else BeginTracing(() => LetterDone());
                    break;
                case RoomKind.WordBoss:
                case RoomKind.Digraph:
                    // Trace it, then (where speech exists) say it.
                    BeginTracing(() =>
                    {
                        if (SpeechAvailable) BeginSpeakingLetter("Great! Now say that letter out loud.", "Skip", () => LetterDone());
                        else LetterDone();
                    });
                    break;
                default:
                    BeginTracing(() => LetterDone());
                    break;
            }
        }

        /// <summary>The current letter is finished: it cleans itself up, then on to the next letter or the room's end.</summary>
        void LetterDone()
        {
            _state = State.Busy;
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            _hud.ShowTracing(false);
            StartCoroutine(LetterDoneRoutine());
        }

        IEnumerator LetterDoneRoutine()
        {
            IsoHiddenLetter done = Current;
            _hud.SetHint(_kind == RoomKind.MirrorBoss ? $"Yes! That {done.Letter} faces the right way!"
                         : _kind == RoomKind.Digraph || _kind == RoomKind.WordBoss ? $"Yes! {done.Letter}!"
                         : $"Yes! That's the letter {done.Letter}!");
            _letterDone[_letterIndex] = true;
            if (IsBoss) BossLetterDone();
            yield return CleanUpLetter(done);

            if (_kind == RoomKind.MirrorBoss) { MirrorRoundWon(); yield break; }

            if (LettersLeft() > 0)
            {
                _failedTraces = 0;
                _lockArmed = true;
                BeginExploring();
                yield break;
            }

            if (_kind == RoomKind.Digraph) BeginDigraphSound();
            else if (_kind == RoomKind.WordBoss) BeginWordSay();
            else StartCoroutine(RoomCleared());
        }

        void BeginDigraphSound()
        {
            string letters = _room.Letters;
            IsoDigraphs.TryGet(letters, out IsoDigraphs.Digraph d);
            if (!SpeechAvailable)
            {
                // Nothing can listen: teach the sound instead of asking for it.
                _state = State.Busy;
                StartCoroutine(TeachThenClear($"{letters[0]} and {letters[1]} make one sound together: \"{d.Sound}\", like in \"{d.Example}\"."));
                return;
            }
            _speakTarget = letters;
            _speech.Preferred = letters;
            _onSpoken = () => StartCoroutine(RoomCleared($"Yes! {letters[0]} and {letters[1]} say \"{d.Sound}\"!"));
            _hud.SetHint($"{letters[0]} and {letters[1]} make one sound together, like in \"{d.Example}\". Say it!");
            _hud.SetAltButton("Skip");
            _speech.Listen(IsoSpeech.DigraphPhrases(letters));
            IsoSfx.Play(IsoSfx.Sound.Listen, 0.6f);
            _state = State.Speaking;
        }

        IEnumerator TeachThenClear(string lesson)
        {
            _hud.SetHint(lesson);
            yield return new WaitForSeconds(3f);
            yield return RoomCleared();
        }

        /// <summary>
        /// The letter tidies itself away: piece by piece, each shape lifts,
        /// spins and shrinks out of the room.
        /// </summary>
        IEnumerator CleanUpLetter(IsoHiddenLetter hidden)
        {
            var pieces = new List<Transform>();
            foreach (GameObject go in hidden.Pieces) if (go != null) pieces.Add(go.transform);
            var starts = new List<Vector3>();
            var scales = new List<Vector3>();
            var spins = new List<Vector3>();
            foreach (Transform p in pieces)
            {
                starts.Add(p.position);
                scales.Add(p.localScale);
                spins.Add(Random.onUnitSphere * Random.Range(180f, 420f));
            }

            const float each = 0.55f;
            float stagger = pieces.Count > 0 ? Mathf.Min(0.04f, 0.9f / pieces.Count) : 0f;
            float total = each + stagger * pieces.Count;
            var lifted = new bool[pieces.Count];
            IsoSfx.Play(IsoSfx.Sound.Whoosh, 0.6f);
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (pieces[i] == null) continue;
                    float k = Mathf.Clamp01((t - i * stagger) / each);
                    if (k <= 0f) continue;
                    if (!lifted[i]) { lifted[i] = true; IsoSfx.Play(IsoSfx.Sound.Pop, 0.45f); }
                    float lift = k * k * 2.2f;
                    pieces[i].position = starts[i] + Vector3.up * lift;
                    pieces[i].Rotate(spins[i] * Time.deltaTime, Space.World);
                    pieces[i].localScale = scales[i] * (1f - k);
                }
                yield return null;
            }
            foreach (Transform p in pieces) if (p != null) Destroy(p.gameObject);
            hidden.Pieces.Clear();
        }

        static IEnumerator ShrinkAway(List<GameObject> objects, float each, float stagger)
        {
            var scales = new List<Vector3>();
            foreach (GameObject go in objects) scales.Add(go != null ? go.transform.localScale : Vector3.one);
            float total = each + stagger * objects.Count;
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i] == null) continue;
                    float k = Mathf.Clamp01((t - i * stagger) / each);
                    objects[i].transform.localScale = scales[i] * (1f - k * k);
                }
                yield return null;
            }
        }

        static void Shuffle<T>(List<T> list, System.Random rng)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                T tmp = list[i]; list[i] = list[j]; list[j] = tmp;
            }
        }

        // ------------------------------------------------------------------
        // Tracing over the locked view
        // ------------------------------------------------------------------

        void BeginTracing(System.Action onTraced)
        {
            Camera cam = _orbit.Camera;
            // Map screen (viewport) positions to the letter's unit box.
            Vector3 c = cam.WorldToViewportPoint(_room.LetterCenter);
            _letterViewport = new Vector2(c.x, c.y);
            float viewHeight = cam.orthographicSize * 2f;
            _unitPerViewport = new Vector2(viewHeight * cam.aspect / _room.LetterHeight, viewHeight / _room.LetterHeight);

            _onTraced = onTraced;
            _hud.ShowTracing(true);
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            _hud.SetHint("Trace the letter!");
            if (_failedTraces > 0) ShowGuide();
            _drawn.Clear();
            _stroking = false;
            _evaluateAt = 0f;
            _state = State.Tracing;
        }

        void UpdateTracing()
        {
            Vector2 viewport = IsoPointer.Viewport;

            // Pencil scratch: louder the faster the stroke moves.
            if (_stroking && Input.GetMouseButton(0))
            {
                float speed = (viewport - _lastPointer).magnitude / Mathf.Max(Time.unscaledDeltaTime, 0.001f);
                IsoSfx.SetScribble(Mathf.Clamp01(speed / 1.2f));
            }
            else IsoSfx.SetScribble(0f);
            _lastPointer = viewport;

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

        Vector2 _lastPointer;

        void Evaluate()
        {
            _evaluateAt = 0f;
            IsoSfx.SetScribble(0f);
            float accuracy = LetterShapes.ScoreTrace(_drawn, Current.Letter);
            if (accuracy >= traceAccuracyThreshold)
            {
                IsoProgress.MarkTraced(Current.Letter);
                IsoSfx.Play(IsoSfx.Sound.Correct);
                _hud.ShowTracing(false);
                _onTraced?.Invoke();
                return;
            }

            _failedTraces++;
            _drawn.Clear();
            _hud.ClearTrace();
            ShowGuide();
            _hud.SetHint("Not quite. Follow the blue dots and try again.");
            IsoSfx.Play(IsoSfx.Sound.Wrong);
            if (failedTraceCostsHeart) LoseHeart();
        }

        /// <summary>After a miss, dots show how the letter is formed, right over the shapes.</summary>
        void ShowGuide()
        {
            foreach (Vector2 p in LetterShapes.SamplePath(Current.Letter, 0.07f))
            {
                Vector2 viewport = _letterViewport + new Vector2(p.x / _unitPerViewport.x, p.y / _unitPerViewport.y);
                _hud.Dot(viewport, 16f, GuideColor);
            }
        }

        // ------------------------------------------------------------------
        // Saying letters and digraph sounds out loud
        // ------------------------------------------------------------------

        string _altLabel;

        void BeginSpeakingLetter(string hint, string altLabel, System.Action onSaid)
        {
            char letter = Current.Letter;
            _speakTarget = letter.ToString();
            _speech.Preferred = _speakTarget;
            _soundAlikeHeard = 0;
            _onSpoken = () =>
            {
                IsoProgress.MarkSaid(letter);
                onSaid();
            };
            _altLabel = altLabel;
            _hud.SetHint(hint);
            _hud.SetAltButton(altLabel);
            _hud.SetSubHint("");
            // Listen for every letter, so saying a different one (b for d...)
            // is heard as that letter rather than ignored.
            _speech.Listen(IsoSpeech.AllLetterPhrases());
            IsoSfx.Play(IsoSfx.Sound.Listen, 0.6f);
            _state = State.Speaking;
        }

        void OnHeard(string token, string heard)
        {
            if (_paused || _state != State.Speaking) return;
            bool soundAlike = SoundsAlike(token, _speakTarget);
            if (soundAlike) _soundAlikeHeard++;
            if (token == _speakTarget || (soundAlike && _soundAlikeHeard >= 2))
            {
                _speech.StopListening();
                _hud.SetAltButton(null);
                if (_speakTarget.Length == 1) IsoSfx.Play(IsoSfx.Sound.Correct);
                System.Action done = _onSpoken;
                _onSpoken = null;
                done?.Invoke();
                return;
            }
            // Only letters reach here (digraph steps listen for one sound).
            if (soundAlike)
            {
                // The microphone mixes these two up, so ask again instead of punishing.
                _hud.SetHint($"Was that {_speakTarget} or {token}? They sound alike. Say it once more, slowly!");
                return;
            }
            IsoSfx.Play(IsoSfx.Sound.Wrong);
            _hud.SetHint($"I heard \"{token}\", but this letter isn't {token}. Look again and say it!");
            if (wrongSpokenLetterCostsHeart) LoseHeart();
        }

        void OnHeardOther(string heard)
        {
            if (_paused || _state != State.Speaking) return;
            if (_kind == RoomKind.WordBoss && _speakTarget != null && _speakTarget.Length > 1)
                _hud.SetHint(WordRetryHint());
            else if (_speakTarget != null && _speakTarget.Length > 1 && IsoDigraphs.TryGet(_speakTarget, out IsoDigraphs.Digraph d))
                _hud.SetHint($"Not quite. {_speakTarget[0]} and {_speakTarget[1]} say \"{d.Sound}\", like in \"{d.Example}\". Try again!");
        }

        /// <summary>
        /// The helper button while speaking, never a penalty: "Trace instead"
        /// (say room), "Skip" (saying a digraph's letter, or its sound).
        /// </summary>
        void OnAltPressed()
        {
            if (_paused || _state != State.Speaking) return;
            _speech.StopListening();
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            _onSpoken = null;

            if (_kind == RoomKind.WordBoss && _speakTarget != null && _speakTarget.Length > 1)
            {
                _state = State.Busy;
                StartCoroutine(TeachThenClear(WordLesson()));
            }
            else if (_speakTarget != null && _speakTarget.Length > 1)
            {
                // Skipping the digraph sound: show it, then move on.
                IsoDigraphs.TryGet(_speakTarget, out IsoDigraphs.Digraph d);
                _state = State.Busy;
                StartCoroutine(TeachThenClear($"{_speakTarget[0]} and {_speakTarget[1]} say \"{d.Sound}\", like in \"{d.Example}\"."));
            }
            else if (_altLabel == "Trace instead")
            {
                BeginTracing(() => LetterDone());
            }
            else
            {
                LetterDone();
            }
        }

        // ------------------------------------------------------------------
        // Room cleared, potion loot
        // ------------------------------------------------------------------

        IEnumerator RoomCleared(string message = null)
        {
            _state = State.Busy;
            _roomsCleared++;
            _lastRoomWasDigraph = _kind == RoomKind.Digraph;
            bool wasBoss = IsBoss;
            _bossRound = 0;
            _hud.SetScore(_roomsCleared);
            IsoSfx.Play(IsoSfx.Sound.RoomCleared);
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            if (message != null) _hud.SetHint(message);
            _roomInProgress = false;
            SaveRun(false);
            yield return new WaitForSeconds(message != null ? 1.4f : 0.5f);

            // Balanced loot: only when hurt (more likely the more hurt), and
            // never in two rooms back to back.
            int missing = IsoHud.MaxHearts - _hearts;
            float chance = missing <= 0 ? 0f : (missing == 1 ? potionChanceOneHeartDown : potionChanceTwoHeartsDown);
            bool cooledDown = _roomsCleared - _lastLootRoom >= 2;
            if (wasBoss) _hud.HideBoss();
            // A beaten boss always drops a potion when the player is hurt.
            if (missing > 0 && (wasBoss || (cooledDown && _rng.NextDouble() < chance)))
            {
                _lastLootRoom = _roomsCleared;
                SaveRun(false);
                yield return LootDrop();
            }

            yield return new WaitForSeconds(0.2f);
            StartCoroutine(NextRoom());
        }

        const float PotionSize = 1.4f;
        IsoPotion _loot;
        bool _lootTapped;

        /// <summary>
        /// A potion drops where the letter was and lands on the floor; the room
        /// waits for the player to tap it. Picked up, it flies into the hearts.
        /// </summary>
        IEnumerator LootDrop()
        {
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
            IsoSfx.Play(IsoSfx.Sound.PotionLand);

            // Wait for the tap. The room can still be turned to look at it.
            _lootTapped = false;
            _state = State.Loot;
            _orbit.InputEnabled = true;
            _hud.SetHint("Loot! Tap the potion to pick it up.");
            while (!_lootTapped) yield return null;
            IsoSfx.Play(IsoSfx.Sound.PotionPickUp);
            _orbit.InputEnabled = false;
            _state = State.Busy;

            _loot.Idle = false;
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
            IsoSfx.Play(IsoSfx.Sound.Glug);
            yield return new WaitForSeconds(0.8f);
        }

        void OnTapped(Vector2 viewport)
        {
            if (_state != State.Loot || _loot == null) return;
            Ray ray = _orbit.Camera.ViewportPointToRay(new Vector3(viewport.x, viewport.y, 0f));
            if (Physics.Raycast(ray, out RaycastHit hit, 200f) && hit.collider.GetComponentInParent<IsoPotion>() == _loot)
                _lootTapped = true;
        }

        // ------------------------------------------------------------------
        // Hearts and game over
        // ------------------------------------------------------------------

        void LoseHeart()
        {
            _hearts = Mathf.Max(0, _hearts - 1);
            _hud.SetHearts(_hearts);
            _hud.ShakeHearts();
            IsoSfx.Play(IsoSfx.Sound.HeartLost);
            _hud.Flash(new Color(0.9f, 0.2f, 0.25f), 0.35f);
            SaveRun(_roomInProgress);
            if (_hearts == 0) StartCoroutine(GameOver());
        }

        IEnumerator GameOver()
        {
            _state = State.GameOver;
            _orbit.InputEnabled = false;
            _speech.StopListening();
            _hud.SetAltButton(null);
            _hud.SetSubHint("");
            _hud.SetPauseAvailable(false);
            _hud.HideBoss();
            IsoSave.ClearRun();
            int best = Mathf.Max(_roomsCleared, IsoSave.Best);
            IsoSave.Best = best;
            yield return new WaitForSeconds(1.1f);
            IsoSfx.Play(IsoSfx.Sound.GameOver);
            _hud.ShowTracing(false);
            _hud.SetHint("");
            _hud.ShowGameOver(_roomsCleared, best);
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            IsoSfx.SetScribble(0f);
        }
    }
}
