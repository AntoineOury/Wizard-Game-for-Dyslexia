using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// What it takes to rebuild an unfinished run exactly. Rooms are generated
    /// from (run seed, room number), so saving those plus the hearts and the
    /// current letter is enough to bring back the very same room.
    /// </summary>
    [System.Serializable]
    public class IsoRunSave
    {
        public int runSeed;
        public int roomsCleared;
        public int hearts;
        public string recentLetters = "";   // oldest first, for "no repeats" letter picking
        public string currentLetter = "";   // the letter of the room in progress; empty = next room not built yet
        public int lastLootRoom = -10;      // room number of the last potion drop, so drops never come back to back
        public bool lastRoomWasDigraph;     // the room before this one was a digraph room
    }

    /// <summary>
    /// Persistence for the Iso Puzzle (PlayerPrefs, so it also works in
    /// WebGL builds): the unfinished run behind "Continue", the best score,
    /// and settings.
    /// </summary>
    public static class IsoSave
    {
        const string RunKey = "IsoPuzzle.Run";
        const string BestKey = "IsoPuzzle.BestRooms";
        const string VolumeKey = "IsoPuzzle.Volume";

        public static bool HasRun
        {
            get
            {
                IsoRunSave run = LoadRun();
                return run != null && run.hearts > 0;
            }
        }

        public static IsoRunSave LoadRun()
        {
            string json = PlayerPrefs.GetString(RunKey, "");
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonUtility.FromJson<IsoRunSave>(json); }
            catch (System.Exception) { return null; }
        }

        public static void SaveRun(IsoRunSave run)
        {
            PlayerPrefs.SetString(RunKey, JsonUtility.ToJson(run));
            PlayerPrefs.Save();
        }

        public static void ClearRun()
        {
            PlayerPrefs.DeleteKey(RunKey);
            PlayerPrefs.Save();
        }

        public static int Best
        {
            get => PlayerPrefs.GetInt(BestKey, 0);
            set { PlayerPrefs.SetInt(BestKey, value); PlayerPrefs.Save(); }
        }

        /// <summary>Master volume 0..1, applied to everything the AudioListener hears.</summary>
        public static float Volume
        {
            get => Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey, 1f));
            set
            {
                PlayerPrefs.SetFloat(VolumeKey, Mathf.Clamp01(value));
                PlayerPrefs.Save();
                ApplySettings();
            }
        }

        public static void ApplySettings() => AudioListener.volume = Volume;
    }

    /// <summary>
    /// Which letters the player has shown they know, kept across runs (it is
    /// learning progress, not run progress): traced correctly at least once,
    /// and said correctly at least once. A digraph only shows up once both of
    /// its letters are known both ways.
    /// </summary>
    public static class IsoProgress
    {
        const string TracedKey = "IsoPuzzle.TracedLetters";
        const string SaidKey = "IsoPuzzle.SaidLetters";

        public static bool HasTraced(char letter) => PlayerPrefs.GetString(TracedKey, "").IndexOf(char.ToUpperInvariant(letter)) >= 0;
        public static bool HasSaid(char letter) => PlayerPrefs.GetString(SaidKey, "").IndexOf(char.ToUpperInvariant(letter)) >= 0;

        public static void MarkTraced(char letter) => Add(TracedKey, letter);
        public static void MarkSaid(char letter) => Add(SaidKey, letter);

        /// <summary>Known both ways. Where speech isn't available, tracing alone counts.</summary>
        public static bool Knows(char letter, bool speechAvailable)
            => HasTraced(letter) && (!speechAvailable || HasSaid(letter));

        static void Add(string key, char letter)
        {
            letter = char.ToUpperInvariant(letter);
            string known = PlayerPrefs.GetString(key, "");
            if (known.IndexOf(letter) >= 0) return;
            PlayerPrefs.SetString(key, known + letter);
            PlayerPrefs.Save();
        }
    }

    /// <summary>Hand-off between the menu scene and the game scene.</summary>
    public static class IsoLaunch
    {
        public const string MenuScene = "Iso Puzzle Menu";
        public const string GameScene = "Iso Puzzle";

        /// <summary>Set by the menu: true = resume the saved run, false = start a new one.</summary>
        public static bool ContinueRun;

        public static void QuitApplication()
        {
#if UNITY_EDITOR
            EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
