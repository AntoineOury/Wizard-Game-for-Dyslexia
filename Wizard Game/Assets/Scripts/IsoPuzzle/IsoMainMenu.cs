using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// The Iso Puzzle's main menu, its own scene ("Iso Puzzle Menu"): New
    /// Game, Continue (resumes the saved unfinished run; greyed out when there
    /// is none), Settings (master volume) and Quit. A random room turns
    /// slowly behind the menu. Like the game scene, everything is built in
    /// code, so the scene holds one GameObject with this component.
    /// </summary>
    public class IsoMainMenu : MonoBehaviour
    {
        IsoOrbitCamera _orbit;
        GameObject _mainPanel, _settingsCard;
        Text _volumeValue, _note;

        void Start()
        {
            Time.timeScale = 1f;
            IsoSave.ApplySettings();

            // Backdrop: a random room turning slowly.
            _orbit = IsoOrbitCamera.Create();
            _orbit.InputEnabled = false;
            IsoRoomBuilder.CreateSun(transform);
            var rng = new System.Random();
            IsoRoom room = IsoRoomBuilder.Build(new IsoRoomRecipe
            {
                Letter = (char)('A' + rng.Next(26)),
                TargetYaw = (float)rng.NextDouble() * 360f,
                TargetPitch = IsoOrbitCamera.DefaultPitch,
                PropCount = 9,
            }, rng, transform);
            _orbit.Camera.backgroundColor = room.Background;
            _orbit.SetView(room.TargetYaw + 120f, IsoOrbitCamera.DefaultPitch);

            BuildUi();
        }

        void Update()
        {
            _orbit.SetView(_orbit.Yaw + Time.deltaTime * 10f, IsoOrbitCamera.DefaultPitch);
            // Aim a little left of the room so it sits to the right of the menu panel.
            _orbit.Focus = new Vector3(0f, 2.4f, 0f) - _orbit.Rotation * Vector3.right * 3.6f;
            if (Input.GetKeyDown(KeyCode.Escape) && _settingsCard.activeSelf) ShowSettings(false);
        }

        void BuildUi()
        {
            RectTransform canvas = IsoUI.CreateCanvas("Iso Menu", transform, 10);

            // Main panel: a soft card on the left, the room shows on the right.
            var panel = IsoUI.Panel(canvas, "Menu Panel", new Color(1f, 0.98f, 0.94f, 0.88f));
            panel.anchorMin = new Vector2(0f, 0f);
            panel.anchorMax = new Vector2(0f, 1f);
            panel.pivot = new Vector2(0f, 0.5f);
            panel.anchoredPosition = new Vector2(70f, 0f);
            panel.sizeDelta = new Vector2(520f, -120f);
            _mainPanel = panel.gameObject;

            IsoUI.Label(panel, "Title", "Iso Puzzle", 80, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -50f), new Vector2(480f, 110f));

            var top = new Vector2(0.5f, 1f);
            var size = new Vector2(400f, 96f);
            Button newGame = IsoUI.PillButton(panel, "New Game", top, top, new Vector2(0f, -200f), size);
            Button cont = IsoUI.PillButton(panel, "Continue", top, top, new Vector2(0f, -320f), size);
            Button settings = IsoUI.PillButton(panel, "Settings", top, top, new Vector2(0f, -440f), size);
            Button quit = IsoUI.PillButton(panel, "Quit", top, top, new Vector2(0f, -560f), size);

            IsoRunSave saved = IsoSave.LoadRun();
            bool canContinue = saved != null && saved.hearts > 0;
            cont.interactable = canContinue;
            if (canContinue)
                cont.GetComponentInChildren<Text>().text = $"Continue (room {saved.roomsCleared + 1})";

            _note = IsoUI.Label(panel, "Note", "", 26, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -680f), new Vector2(460f, 80f));

            newGame.onClick.AddListener(() =>
            {
                IsoSave.ClearRun();
                IsoLaunch.ContinueRun = false;
                SceneManager.LoadScene(IsoLaunch.GameScene);
            });
            cont.onClick.AddListener(() =>
            {
                IsoLaunch.ContinueRun = true;
                SceneManager.LoadScene(IsoLaunch.GameScene);
            });
            settings.onClick.AddListener(() => ShowSettings(true));
            quit.onClick.AddListener(Quit);

            // Settings pop-up.
            _settingsCard = IsoUI.Card(canvas, "Settings", new Vector2(760f, 520f), out RectTransform body);
            IsoUI.Label(body, "Heading", "Settings", 64, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -45f), new Vector2(700f, 90f));
            IsoUI.Label(body, "Volume Label", "Volume", 38, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -170f), new Vector2(600f, 60f));
            Slider volume = IsoUI.Slider(body, new Vector2(0f, -250f), 520f);
            _volumeValue = IsoUI.Label(body, "Volume Value", "", 32, TextAnchor.UpperCenter, IsoUI.Ink, new Vector2(0f, -300f), new Vector2(300f, 50f));
            volume.value = IsoSave.Volume;
            UpdateVolumeLabel(volume.value);
            volume.onValueChanged.AddListener(v =>
            {
                IsoSave.Volume = v;
                UpdateVolumeLabel(v);
            });
            var bottom = new Vector2(0.5f, 0f);
            Button back = IsoUI.PillButton(body, "Back", bottom, bottom, new Vector2(0f, 50f));
            back.onClick.AddListener(() => ShowSettings(false));
            _settingsCard.SetActive(false);
        }

        void UpdateVolumeLabel(float v) => _volumeValue.text = Mathf.RoundToInt(v * 100f) + "%";

        void ShowSettings(bool show)
        {
            _settingsCard.SetActive(show);
            _mainPanel.SetActive(!show);
        }

        void Quit()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            // A browser page cannot close itself.
            _note.text = "To quit, close this browser tab.";
#else
            _note.text = "";
            IsoLaunch.QuitApplication();
#endif
        }
    }
}
