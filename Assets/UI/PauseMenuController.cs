using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Manages the in-game Pause Menu during gameplay (Player.unity):
/// - ESC toggles Pause <-> Resume, or closes Settings back to Pause without resuming.
/// - On-screen MENU button opens the Pause Menu without requiring ESC.
/// - Reuses the existing SettingsPanel prefab (SettingsMenuUI + AudioSettingsManager).
/// - Freezes Time.timeScale = 0 while paused and guarantees restoration to 1 on Resume or Exit.
/// </summary>
public class PauseMenuController : MonoBehaviour
{
    public enum PauseState
    {
        Playing,
        Paused,
        Settings,
        Transitioning
    }

    public static PauseMenuController Instance { get; private set; }

    /// <summary>True whenever gameplay is currently paused (Pause Menu or Settings open).</summary>
    public static bool IsGamePaused =>
        Instance != null && (Instance.CurrentState == PauseState.Paused || Instance.CurrentState == PauseState.Settings);

    /// <summary>
    /// True while paused OR on the exact frame gameplay resumes (prevents Space/Enter used
    /// to press CONTINUE from accidentally firing a gravity flip on the resume frame).
    /// </summary>
    public static bool ShouldBlockGameplayInput =>
        IsGamePaused || (Instance != null && Time.frameCount <= Instance.resumeBlockUntilFrame);

    [Header("Pause UI Panels")]
    [SerializeField] private GameObject hudMenuButtonObject;
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private SettingsMenuUI settingsMenuUI;

    [Header("Buttons & Focus Targets")]
    [SerializeField] private Button hudMenuButton;
    [SerializeField] private Button continueButton;
    [SerializeField] private Button settingsButton;
    [SerializeField] private Button exitButton;
    [SerializeField] private Button settingsBackButton;

    [Header("Scene Navigation")]
    [SerializeField] private string mainMenuSceneName = "Main Menu";

    public PauseState CurrentState { get; private set; } = PauseState.Playing;
    private int resumeBlockUntilFrame = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        Instance = null;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        BindFallbackListenersIfNeeded();
    }

    private void Start()
    {
        // Ensure gameplay always begins unpaused with clean initial UI state.
        Time.timeScale = 1f;
        CurrentState = PauseState.Playing;

        if (pausePanel != null) pausePanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (hudMenuButtonObject != null) hudMenuButtonObject.SetActive(true);
    }

    private void Update()
    {
        if (CurrentState == PauseState.Transitioning) return;

        var kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

        switch (CurrentState)
        {
            case PauseState.Playing:
                PauseGame();
                break;
            case PauseState.Paused:
                ResumeGame();
                break;
            case PauseState.Settings:
                // Returning from Settings must go back to Pause Menu, NOT resume gameplay.
                CloseSettings();
                break;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            // Safety net: never leave Time.timeScale stuck at 0 if this scene unloads.
            if (Time.timeScale == 0f)
            {
                Time.timeScale = 1f;
            }
            Instance = null;
        }
    }

    private void BindFallbackListenersIfNeeded()
    {
        if (hudMenuButton != null && hudMenuButton.onClick.GetPersistentEventCount() == 0)
            hudMenuButton.onClick.AddListener(PauseGame);

        if (continueButton != null && continueButton.onClick.GetPersistentEventCount() == 0)
            continueButton.onClick.AddListener(ResumeGame);

        if (settingsButton != null && settingsButton.onClick.GetPersistentEventCount() == 0)
            settingsButton.onClick.AddListener(OpenSettings);

        if (exitButton != null && exitButton.onClick.GetPersistentEventCount() == 0)
            exitButton.onClick.AddListener(ExitToMainMenu);

        if (settingsBackButton != null && settingsBackButton.onClick.GetPersistentEventCount() == 0)
            settingsBackButton.onClick.AddListener(CloseSettings);
    }

    /// <summary>
    /// Opens the Pause Menu and freezes gameplay time and physics.
    /// Connected to the on-screen MENU button and triggered by ESC during gameplay.
    /// </summary>
    public void PauseGame()
    {
        if (CurrentState != PauseState.Playing) return;

        CurrentState = PauseState.Paused;
        Time.timeScale = 0f;

        if (hudMenuButtonObject != null) hudMenuButtonObject.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);

        SelectUIObject(continueButton != null ? continueButton.gameObject : null);
    }

    /// <summary>
    /// Closes the Pause Menu and resumes gameplay from the exact previous state.
    /// Connected to the CONTINUE button and triggered by ESC while paused.
    /// </summary>
    public void ResumeGame()
    {
        if (CurrentState != PauseState.Paused && CurrentState != PauseState.Settings) return;

        resumeBlockUntilFrame = Time.frameCount;
        CurrentState = PauseState.Playing;
        Time.timeScale = 1f;

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(false);
        if (hudMenuButtonObject != null) hudMenuButtonObject.SetActive(true);

        ClearUISelection();
    }

    /// <summary>
    /// Opens the existing Settings panel while keeping the game paused (Time.timeScale remains 0).
    /// Connected to the SETTINGS button on the Pause Menu.
    /// </summary>
    public void OpenSettings()
    {
        if (CurrentState != PauseState.Paused) return;
        if (settingsPanel == null)
        {
            Debug.LogWarning("[PauseMenuController] settingsPanel reference is not assigned.");
            return;
        }

        CurrentState = PauseState.Settings;
        Time.timeScale = 0f;

        if (pausePanel != null) pausePanel.SetActive(false);
        settingsPanel.SetActive(true);

        if (settingsMenuUI != null)
        {
            settingsMenuUI.RefreshUI();
            SelectUIObject(settingsMenuUI.GetInitialFocusObject());
        }
    }

    /// <summary>
    /// Closes the Settings panel and returns to the Pause Menu WITHOUT resuming gameplay.
    /// Connected to the BACK button inside the Settings panel and triggered by ESC while in Settings.
    /// </summary>
    public void CloseSettings()
    {
        if (CurrentState != PauseState.Settings) return;

        CurrentState = PauseState.Paused;
        Time.timeScale = 0f;

        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (pausePanel != null) pausePanel.SetActive(true);

        SelectUIObject(settingsButton != null ? settingsButton.gameObject : null);
    }

    /// <summary>
    /// Restores Time.timeScale, cleans up pause state, pauses gameplay BGM to avoid overlap
    /// with Main Menu video audio, and loads the Main Menu scene.
    /// Connected to the EXIT button on the Pause Menu.
    /// </summary>
    public void ExitToMainMenu()
    {
        if (CurrentState == PauseState.Transitioning) return;

        CurrentState = PauseState.Transitioning;
        Time.timeScale = 1f;

        if (continueButton != null) continueButton.interactable = false;
        if (settingsButton != null) settingsButton.interactable = false;
        if (exitButton != null) exitButton.interactable = false;

        // Pause gameplay MusicManager so it does not overlap with Main Menu video audio.
        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.Pause();
        }

        ClearUISelection();

        if (!string.IsNullOrEmpty(mainMenuSceneName) && Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
        {
            SceneManager.LoadSceneAsync(mainMenuSceneName);
        }
        else
        {
            Debug.LogWarning($"[PauseMenuController] Scene '{mainMenuSceneName}' not found by name in Build Settings. Loading scene index 0.");
            SceneManager.LoadSceneAsync(0);
        }
    }

    private void SelectUIObject(GameObject target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
    }

    private void ClearUISelection()
    {
        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }
    }
}
