using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class MainMenu : MonoBehaviour
{
    [Header("Menu Panels")]
    [SerializeField] private GameObject menuContainer;
    [SerializeField] private GameObject settingsPanel;
    [SerializeField] private SettingsMenuUI settingsMenuUI;

    [Header("Navigation Focus")]
    [SerializeField] private GameObject settingsReturnButton;

    [Header("Scene Flow")]
    [SerializeField] private string cutsceneSceneName = "OpeningCutscene";
    [SerializeField] private string gameplaySceneName = "Player";

    private bool isStartingGame;

    private void Start()
    {
        Time.timeScale = 1f;
        isStartingGame = false;

        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        if (menuContainer != null)
            menuContainer.SetActive(true);
    }

    private void Update()
    {
        if (settingsPanel != null && settingsPanel.activeSelf)
        {
            var kb = Keyboard.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame)
            {
                CloseSettings();
            }
        }
    }

    public void PlayGame()
    {
        if (isStartingGame) return;
        isStartingGame = true;

        OpeningCutsceneController.RequestCutsceneForNewGame();

        if (!string.IsNullOrEmpty(cutsceneSceneName) && Application.CanStreamedLevelBeLoaded(cutsceneSceneName))
        {
            SceneManager.LoadSceneAsync(cutsceneSceneName);
            return;
        }

        Debug.LogWarning($"[MainMenu] Cutscene scene '{cutsceneSceneName}' is not in Build Settings. Falling back to '{gameplaySceneName}'.");
        if (!string.IsNullOrEmpty(gameplaySceneName) && Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            SceneManager.LoadSceneAsync(gameplaySceneName);
        }
        else
        {
            SceneManager.LoadSceneAsync(1);
        }
    }

    public void OpenSettings()
    {
        if (menuContainer != null)
            menuContainer.SetActive(false);

        if (settingsPanel != null)
            settingsPanel.SetActive(true);

        if (settingsMenuUI != null)
        {
            settingsMenuUI.RefreshUI();
            SelectUIObject(settingsMenuUI.GetInitialFocusObject());
        }
    }

    public void CloseSettings()
    {
        if (settingsPanel != null)
            settingsPanel.SetActive(false);

        if (menuContainer != null)
            menuContainer.SetActive(true);

        SelectUIObject(settingsReturnButton);
    }

    public void ExitGame()
    {
        Application.Quit();

#if UNITY_EDITOR
        // Menghentikan Play Mode saat diuji langsung di Unity Editor
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void SelectUIObject(GameObject target)
    {
        if (target == null || EventSystem.current == null) return;
        EventSystem.current.SetSelectedGameObject(null);
        EventSystem.current.SetSelectedGameObject(target);
    }
}
