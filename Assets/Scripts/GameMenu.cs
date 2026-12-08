using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// The game's menus, on a board that floats in front of the player:
//   - Main menu when the game starts: Continue (the saved game), New game, Tutorial, Quit.
//   - Pause menu (menu button on the left controller, or Tab / P): Resume, Save, Main menu, Save and quit.
//   - The end of the day summary (see DayCycle).
// While a menu is open the game is paused (time stands still, sounds pause, the player can't move).
// Choose with the thumbstick (up / down) and press A. Keyboard: arrows and Enter.
// Put this on the "Game Menu" object and fill in the board's parts.
public class GameMenu : MonoBehaviour
{
    public static GameMenu Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;
    // Set by the tutorial when it loads the game: with no saved game, it goes straight into a new game.
    public static bool CameFromTutorial;

    // Show the main menu when the scene starts (turn off to test without it).
    public bool showMainMenu = true;
    public string tutorialScene = "Tutorial";

    [Header("The board")]
    public Transform board;
    public TextMeshPro titleText;
    public TextMeshPro bodyText;
    public TextMeshPro optionsText;
    public TextMeshPro footerText;
    // How far in front of the player's eyes it floats (closer if a wall is in the way).
    public float distance = 1.4f;

    class Option
    {
        public string label;
        public Action chosen;
    }

    readonly List<Option> options = new List<Option>();
    int selected;
    bool open;
    bool pauseMenu;
    bool snapBoard;
    float stickWas;
    Transform head;
    Vector3 boardSize;
    AudioSource uiSound;
    readonly List<Behaviour> stoppedMovement = new List<Behaviour>();

    InputAction pauseButton, chooseButton, upDown;

    void Awake()
    {
        Instance = this;
        if (board != null)
        {
            boardSize = board.localScale;
            board.gameObject.SetActive(false);
        }

        pauseButton = new InputAction("Pause", InputActionType.Button);
        pauseButton.AddBinding("<XRController>{LeftHand}/menuButton");
        pauseButton.AddBinding("<Keyboard>/tab");
        pauseButton.AddBinding("<Keyboard>/p");

        chooseButton = new InputAction("Choose", InputActionType.Button);
        chooseButton.AddBinding("<XRController>{RightHand}/primaryButton");
        chooseButton.AddBinding("<Keyboard>/enter");
        chooseButton.AddBinding("<Keyboard>/numpadEnter");

        upDown = new InputAction("Up Down", InputActionType.Value, expectedControlType: "Axis");
        upDown.AddBinding("<XRController>{RightHand}/primary2DAxis/y");
        upDown.AddBinding("<XRController>{LeftHand}/primary2DAxis/y");
        upDown.AddCompositeBinding("1DAxis")
            .With("Positive", "<Keyboard>/upArrow")
            .With("Negative", "<Keyboard>/downArrow");

        // Menu clicks still play while the game's sounds are paused.
        uiSound = gameObject.AddComponent<AudioSource>();
        uiSound.ignoreListenerPause = true;
        uiSound.playOnAwake = false;
        uiSound.spatialBlend = 0f;
    }

    void OnEnable()
    {
        pauseButton.Enable();
        chooseButton.Enable();
        upDown.Enable();
    }

    void OnDisable()
    {
        pauseButton.Disable();
        chooseButton.Disable();
        upDown.Disable();
    }

    void OnDestroy()
    {
        if (open)
            Unpause();
        if (Instance == this)
            Instance = null;
    }

    void Start()
    {
        if (Camera.main != null)
            head = Camera.main.transform;
        bool fromTutorial = CameFromTutorial;
        CameFromTutorial = false;
        if (fromTutorial && !SaveGame.Exists)
            return; // straight into a new game after the tutorial
        if (showMainMenu)
            ShowMainMenu();
    }

    void Update()
    {
        if (!open)
        {
            if (pauseButton.WasPressedThisFrame())
                ShowPauseMenu();
            return;
        }

        if (pauseMenu && pauseButton.WasPressedThisFrame())
        {
            Close();
            return;
        }

        // Thumbstick up / down moves the choice one step each time it is pushed.
        float stick = upDown.ReadValue<float>();
        if (stick > 0.6f && stickWas <= 0.6f)
            Move(-1);
        else if (stick < -0.6f && stickWas >= -0.6f)
            Move(1);
        stickWas = stick;

        if (chooseButton.WasPressedThisFrame() && selected < options.Count)
        {
            Click();
            options[selected].chosen();
        }
    }

    // The board floats in front of the player's eyes and follows slowly when they turn.
    void LateUpdate()
    {
        if (!open || board == null)
            return;
        if (head == null && Camera.main != null)
            head = Camera.main.transform;
        if (head == null)
            return;

        Vector3 forward = head.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.001f)
            forward = head.up;
        forward.Normalize();
        // Closer (and smaller, so it looks the same) if a wall is in the way.
        float away = distance;
        if (Physics.Raycast(head.position, forward, out RaycastHit hit, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            away = Mathf.Max(0.45f, hit.distance - 0.1f);
        Vector3 target = head.position + forward * away + Vector3.down * 0.1f * away;
        float follow = snapBoard ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * 3f);
        snapBoard = false;
        board.position = Vector3.Lerp(board.position, target, follow);
        board.localScale = boardSize * (Vector3.Distance(board.position, head.position) / distance);
        board.rotation = Quaternion.LookRotation(board.position - head.position);
    }

    // ---------- The menus ----------

    public void ShowMainMenu()
    {
        pauseMenu = false;
        var list = new List<Option>();
        SaveGame.Data saved = SaveGame.Peek();
        if (saved != null)
            list.Add(new Option { label = "Continue  <size=70%><color=#9FB7C8>Day " + saved.Day + ", $" + saved.money + "</color></size>", chosen = Continue });
        list.Add(new Option { label = "New game", chosen = () => { if (SaveGame.Exists) ConfirmNewGame(); else NewGame(); } });
        list.Add(new Option { label = "Tutorial", chosen = PlayTutorial });
        list.Add(new Option { label = "Quit", chosen = Quit });
        Open("Car Wash VR", "Wash cars, earn money, buy better tools\nand your own garage.", list);
    }

    void ConfirmNewGame()
    {
        Open("Start over?", "Your saved game will be deleted.", new List<Option>
        {
            new Option { label = "No, go back", chosen = ShowMainMenu },
            new Option { label = "Yes, start a new game", chosen = NewGame },
        });
    }

    public void ShowPauseMenu()
    {
        pauseMenu = true;
        var list = new List<Option>
        {
            new Option { label = "Resume", chosen = Close },
            new Option { label = "Save", chosen = () => { SaveGame.Save(); bodyText.text = "<color=#7CFC7C>Saved!</color>"; } },
        };
        // Go to bed early (not in the middle of a job).
        DayCycle days = DayCycle.Instance;
        if (days != null && days.CanSleep)
            list.Add(new Option { label = "Go to sleep (end the day)", chosen = days.SleepNow });
        list.Add(new Option { label = "Main menu", chosen = () => { SaveGame.Save(); Reload(); } });
        list.Add(new Option { label = "Save and quit", chosen = () => { SaveGame.Save(); Quit(); } });
        Open("Paused", "Day " + (GameClock.Instance != null ? GameClock.Instance.Day + ", " + GameClock.Instance.TimeText : ""), list);
    }

    // The final goal is reached (see Progression): well done, and the game goes on.
    public void ShowWin(int day, int cars, int money)
    {
        pauseMenu = false;
        if (Sfx.Lib != null)
            Sfx.PlayAtPlayer(Sfx.Lib.unlock, 0.9f);
        Open("You did it!", "The best car wash in town!\n"
                            + "Cars washed: <b>" + cars + "</b> in <b>" + day + "</b> days\n"
                            + "Money: <b>$" + money + "</b>\n"
                            + "<size=75%><color=#9FB7C8>Keep playing as long as you like.</color></size>", new List<Option>
        {
            new Option { label = "Keep playing", chosen = Close },
        });
    }

    public void ShowDaySummary(int day, int cars, int earned, int spent, int money, string title = null, string note = null)
    {
        pauseMenu = false;
        string body = (note != null ? "<color=#FFB74D>" + note + "</color>\n" : "")
                      + "Cars washed: <b>" + cars + "</b>\n"
                      + "Earned: <color=#7CFC7C>$" + earned + "</color>   Spent: <color=#FF8A80>$" + spent + "</color>\n"
                      + "Money now: <b>$" + money + "</b>\n"
                      + "<size=75%><color=#9FB7C8>Next: " + Progression.NextGoal(money) + "</color></size>";
        Open(title ?? "Day " + day + " is over", body, new List<Option>
        {
            new Option { label = "Sleep and start day " + (day + 1), chosen = () => { DayCycle.Instance.StartNextDay(); Close(); } },
            new Option { label = "Sleep, save and quit", chosen = () => { DayCycle.Instance.StartNextDay(); Quit(); } },
        });
    }

    // ---------- What the choices do ----------

    void Continue()
    {
        Close();
        SaveGame.Load();
    }

    void NewGame()
    {
        SaveGame.Delete();
        Close();
        if (DayCycle.Instance != null)
            DayCycle.Instance.DayStarted();
    }

    void PlayTutorial()
    {
        Unpause();
        SceneManager.LoadScene(tutorialScene);
    }

    void Reload()
    {
        Unpause();
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    void Quit()
    {
        Unpause();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- Showing the board ----------

    void Open(string title, string body, List<Option> list)
    {
        options.Clear();
        options.AddRange(list);
        selected = 0;
        stickWas = 0f;
        titleText.text = title;
        bodyText.text = body;
        footerText.text = "Thumbstick: choose     A: select\n<size=80%><color=#7D8A96>Keyboard: arrows + Enter</color></size>";
        Redraw();
        if (!open)
        {
            open = true;
            snapBoard = true;
            board.gameObject.SetActive(true);
            Pause();
        }
    }

    public void Close()
    {
        if (!open)
            return;
        open = false;
        board.gameObject.SetActive(false);
        Unpause();
    }

    void Move(int step)
    {
        if (options.Count == 0)
            return;
        selected = (selected + step + options.Count) % options.Count;
        Click();
        Redraw();
    }

    void Redraw()
    {
        var text = new System.Text.StringBuilder();
        // Four choices fit; more are drawn smaller so they don't run into the footer.
        if (options.Count > 4)
            text.Append("<size=" + (400 / options.Count) + "%>");
        for (int i = 0; i < options.Count; i++)
        {
            if (i > 0)
                text.Append('\n');
            if (i == selected)
                text.Append("<color=#FFD54A>> " + options[i].label + " <</color>");
            else
                text.Append("<color=#D0D6DC>" + options[i].label + "</color>");
        }
        optionsText.text = text.ToString();
    }

    void Click()
    {
        if (Sfx.Lib != null && Sfx.Lib.click != null)
            uiSound.PlayOneShot(Sfx.Lib.click, 0.6f);
    }

    // Time stops, the world's sounds pause, and moving / turning / teleporting is switched off.
    void Pause()
    {
        Time.timeScale = 0f;
        AudioListener.pause = true;
        stoppedMovement.Clear();
        foreach (var mover in FindObjectsByType<UnityEngine.XR.Interaction.Toolkit.Locomotion.LocomotionProvider>())
        {
            if (mover.enabled)
            {
                mover.enabled = false;
                stoppedMovement.Add(mover);
            }
        }
    }

    void Unpause()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        foreach (Behaviour mover in stoppedMovement)
            if (mover != null)
                mover.enabled = true;
        stoppedMovement.Clear();
    }
}
