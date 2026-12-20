using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// Boss rooms. Every <c>bossEvery</c> rooms (5, 10, 15...) the room is a
    /// boss with a health bar of pips, built only from moves the player
    /// already knows (turn, trace, say). Bosses take turns:
    ///
    /// - The Word Builder (odd bosses: rooms 5, 15...), after Elkonin sound
    ///   boxes and Orton-Gillingham blending. A short word (C-A-T) hides one
    ///   letter per angle, with an empty box for each letter at the top of
    ///   the screen. Find a letter (in any order), trace it, say it: its box
    ///   fills and the boss loses a pip. The last pip is saying the whole
    ///   word, blended.
    /// - The Mirror Trickster (even bosses: rooms 10, 20...), for letter
    ///   reversals. Each round hides one letter twice: the right way round,
    ///   and a backwards copy on the other side of the room. The hint names
    ///   the letter; locking onto the backwards one costs a heart. Tracing
    ///   the right one wins the round. Three rounds, and the room refurnishes
    ///   itself between rounds.
    ///
    /// A beaten boss counts as one room cleared and always drops a potion if
    /// the player is hurt. Continue mid-boss restarts that boss.
    /// </summary>
    public partial class IsoPuzzleGame
    {
        // Short, decodable consonant-vowel-consonant words, no repeated letters.
        static readonly string[] BossWords =
        {
            "CAT", "SUN", "MAP", "DOG", "BED", "PIG", "HAT", "CUP", "FOX", "HEN",
            "BUS", "NET", "JAM", "LOG", "RUG", "PEN", "WEB", "BOX", "VAN", "MUD",
            "ZIP", "LEG", "TOP", "FAN", "HOP", "KID", "SIT", "RED", "WIG", "YAK",
        };

        // What a recognizer may write for a word besides the word itself.
        static readonly Dictionary<string, string[]> WordSoundAlikes = new Dictionary<string, string[]>
        {
            ["SUN"] = new[] { "son" },
            ["RED"] = new[] { "read" },
            ["HEN"] = new[] { "hand" },
            ["KID"] = new[] { "kidd" },
            ["YAK"] = new[] { "yack", "yuck" },
            ["CAT"] = new[] { "kat" },
            ["HOP"] = new[] { "hop hop" },
        };

        // Letters whose mirror image is clearly wrong (symmetric ones like A, H, O are left out).
        const string MirrorLetters = "BCDEFGJKLNPQRSZ";

        int _bossRound;   // Mirror Trickster round, 0-based

        bool IsBoss => _kind == RoomKind.WordBoss || _kind == RoomKind.MirrorBoss;

        bool IsBossRoom(int roomNumber) => bossEvery > 0 && roomNumber > 0 && roomNumber % bossEvery == 0;

        /// <summary>Odd bosses are Word Builders, even ones Mirror Tricksters.</summary>
        bool IsWordBossRoom(int roomNumber) => (roomNumber / Mathf.Max(1, bossEvery)) % 2 == 1;

        string BossWord => _room != null ? _room.Letters : "";

        IsoRoom BuildBossRoom(int roomSeed, bool flat)
        {
            int roomNumber = _roomsCleared + 1;
            var contentRng = new System.Random(unchecked(roomSeed ^ 0x27d4eb2d));

            if (IsWordBossRoom(roomNumber))
            {
                _kind = RoomKind.WordBoss;
                string word = BossWords[contentRng.Next(BossWords.Length)];
                // One letter per third of the turn, so they never share a view.
                float yaw = (float)_rng.NextDouble() * 360f;
                var yaws = new float[word.Length];
                var pitches = new float[word.Length];
                for (int i = 0; i < word.Length; i++)
                {
                    yaws[i] = yaw + i * (360f / word.Length) + Mathf.Lerp(-18f, 18f, (float)_rng.NextDouble());
                    pitches[i] = BossPitch(flat);
                }
                // Shuffle which angle holds which letter, so turning one way doesn't spell the word.
                for (int i = yaws.Length - 1; i > 0; i--)
                {
                    int j = _rng.Next(i + 1);
                    (yaws[i], yaws[j]) = (yaws[j], yaws[i]);
                }
                return IsoRoomBuilder.Build(new IsoRoomRecipe
                {
                    Letters = word,
                    TargetYaws = yaws,
                    TargetPitches = pitches,
                    PropCount = 6,
                }, _rng, transform);
            }

            _kind = RoomKind.MirrorBoss;
            // Each round gets its own letter and layout.
            for (int skip = 0; skip < _bossRound; skip++) contentRng.Next();
            _rng = new System.Random(unchecked(roomSeed + (_bossRound + 1) * 7919));
            char letter = MirrorLetters[contentRng.Next(MirrorLetters.Length)];
            float realYaw = (float)_rng.NextDouble() * 360f;
            float decoyYaw = realYaw + 180f + Mathf.Lerp(-30f, 30f, (float)_rng.NextDouble());
            float pitch = BossPitch(flat);
            return IsoRoomBuilder.Build(new IsoRoomRecipe
            {
                Letters = new string(letter, 2),
                TargetYaws = new[] { realYaw, decoyYaw },
                TargetPitches = new[] { pitch, flat ? pitch : BossPitch(flat) },
                Mirrored = new[] { false, true },
                PropCount = 8,
            }, _rng, transform);
        }

        float BossPitch(bool flat) => flat ? IsoOrbitCamera.DefaultPitch : Mathf.Lerp(22f, 58f, (float)_rng.NextDouble());

        /// <summary>Show or hide the boss banner to match the room; the first round gets a sting.</summary>
        void RefreshBossHud()
        {
            if (!IsBoss) { _hud.HideBoss(); return; }
            if (_kind == RoomKind.WordBoss)
            {
                _hud.ShowBoss("The Word Builder", BossWord.Length + 1);
                UpdateWordBossHud();
            }
            else
            {
                _hud.ShowBoss("The Mirror Trickster", mirrorRounds);
                _hud.SetBossPips(mirrorRounds - _bossRound);
            }
            if (_bossRound == 0)
            {
                IsoSfx.Play(IsoSfx.Sound.Boss);
                _hud.Flash(new Color(0.45f, 0.25f, 0.7f), 0.35f);
            }
        }

        void UpdateWordBossHud()
        {
            _hud.SetWordBoxes(BossWord, _letterDone);
            int found = 0;
            foreach (bool done in _letterDone) if (done) found++;
            _hud.SetBossPips(BossWord.Length + 1 - found);
        }

        string BossExploreHint()
        {
            if (_kind == RoomKind.WordBoss)
            {
                int left = LettersLeft();
                if (left == _room.Hidden.Count) return "Boss! The Word Builder hid a word. Find its letters to fill the boxes!";
                return left == 1 ? "One letter left. Find it!" : "Keep going, find another letter!";
            }
            char letter = _room.Hidden[0].Letter;
            bool decoyGone = _letterDone.Length > 1 && _letterDone[1];
            if (_bossRound == 0 && !decoyGone)
                return $"Boss! The Mirror Trickster made a backwards {letter}. Find the {letter} that faces the right way!";
            return decoyGone ? $"Now find the real {letter}!" : $"Find the {letter} that faces the right way!";
        }

        /// <summary>A boss letter was finished (before it cleans up): fill its box and knock off a pip.</summary>
        void BossLetterDone()
        {
            if (_kind == RoomKind.WordBoss) UpdateWordBossHud();
        }

        // ------------------------------------------------------------------
        // Word Builder
        // ------------------------------------------------------------------

        string Blended(string word) => string.Join("-", System.Array.ConvertAll(word.ToCharArray(), c => c.ToString()));

        string WordLesson() => $"{Blended(BossWord)} makes \"{BossWord.ToLowerInvariant()}\"!";

        string WordRetryHint() => $"Say the sounds, then push them together: {Blended(BossWord)}... What's the word?";

        void BeginWordSay()
        {
            string word = BossWord;
            if (!SpeechAvailable)
            {
                // Nothing can listen: blend it for the player and win.
                _state = State.Busy;
                StartCoroutine(TeachThenClear(WordLesson() + " You beat the Word Builder!"));
                return;
            }
            var phrases = new Dictionary<string, string> { [word.ToLowerInvariant()] = word };
            if (WordSoundAlikes.TryGetValue(word, out string[] alikes))
                foreach (string alike in alikes) phrases[alike] = word;

            _speakTarget = word;
            _speech.Preferred = word;
            _onSpoken = () =>
            {
                IsoSfx.Play(IsoSfx.Sound.Correct);
                _hud.SetBossPips(0);
                StartCoroutine(RoomCleared($"\"{word.ToLowerInvariant()}\"! You beat the Word Builder!"));
            };
            _hud.SetHint($"Final hit! Blend the sounds and say the word: {Blended(word)}");
            _hud.SetAltButton("Skip");
            _speech.Listen(phrases);
            IsoSfx.Play(IsoSfx.Sound.Listen, 0.6f);
            _state = State.Speaking;
        }

        // ------------------------------------------------------------------
        // Mirror Trickster
        // ------------------------------------------------------------------

        /// <summary>The player locked onto the backwards copy: a heart, and the decoy crumbles.</summary>
        IEnumerator DecoyCaught()
        {
            _state = State.Busy;
            IsoHiddenLetter decoy = Current;
            IsoSfx.Play(IsoSfx.Sound.Wrong);
            _hud.SetHint($"That {decoy.Letter} is backwards! The Mirror Trickster fooled you.");
            LoseHeart();
            if (_hearts <= 0) yield break;
            _letterDone[_letterIndex] = true;
            yield return new WaitForSeconds(0.6f);
            yield return CleanUpLetter(decoy);
            _failedTraces = 0;
            _lockArmed = true;
            BeginExploring();
        }

        void MirrorRoundWon()
        {
            _bossRound++;
            _hud.SetBossPips(mirrorRounds - _bossRound);
            if (_bossRound >= mirrorRounds)
            {
                StartCoroutine(RoomCleared("You beat the Mirror Trickster!"));
                return;
            }
            StartCoroutine(NextMirrorRound());
        }

        IEnumerator NextMirrorRound()
        {
            IsoSfx.Play(IsoSfx.Sound.HeartLost, 0.7f);   // the boss takes a hit
            yield return new WaitForSeconds(0.8f);
            yield return NextRoom();
        }
    }
}
