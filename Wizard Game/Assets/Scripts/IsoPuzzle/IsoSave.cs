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
