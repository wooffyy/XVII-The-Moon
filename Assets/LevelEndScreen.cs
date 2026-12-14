using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class LevelEndScreen : MonoBehaviour
{
    [Header("Text")]
    public string message = "THANKS FOR PLAYING\nOUR DEMO";
    public TMP_FontAsset font;            // optional: drag your pixel font here
    public float fontSize = 90f;
    public Color textColor = new Color(1f, 0.85f, 0.35f, 1f);

    [Header("Timing")]
    public float fadeTime = 1f;
    public float showTime = 5f;           // time on screen before returning to the menu

    [Header("Scene")]
    public string mainMenuSceneName = "Main Menu";

    [Header("Options")]
    public bool hideSpriteOnStart = true; // hides the white square in game

    GameObject canvasObj;
    CanvasGroup group;
    bool triggered;

    void Awake()
    {
        if (hideSpriteOnStart)
        {
            var sr = GetComponent<SpriteRenderer>();
            if (sr) sr.enabled = false;
        }
        BuildUI();
    }

    void BuildUI()
    {
        canvasObj = new GameObject("EndScreenCanvas");
        var canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 1000;   // above the pause menu

        var scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        group = canvasObj.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;

        // black background
        var bgObj = new GameObject("Background");
        bgObj.transform.SetParent(canvasObj.transform, false);
        var bg = bgObj.AddComponent<Image>();
        bg.color = Color.black;
        Stretch(bg.rectTransform);

        // text
        var textObj = new GameObject("Message");
        textObj.transform.SetParent(canvasObj.transform, false);
        var tmp = textObj.AddComponent<TextMeshProUGUI>();
        tmp.text = message;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = fontSize;
        tmp.color = textColor;
        if (font != null) tmp.font = font;
        Stretch(tmp.rectTransform);

        canvasObj.SetActive(false);
    }

    static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (triggered) return;
        var player = other.GetComponentInParent<PlayerController>();
        if (player == null) return;

        triggered = true;
        StartCoroutine(EndRoutine(player));
    }

    IEnumerator EndRoutine(PlayerController player)
    {
        // freeze the player and stop the pause menu from opening
        player.enabled = false;
        var rb = player.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.simulated = false;
        }
        if (PauseMenuController.Instance != null)
            PauseMenuController.Instance.enabled = false;

        // fade in
        canvasObj.SetActive(true);
        group.blocksRaycasts = true;
        float t = 0f;
        while (t < fadeTime)
        {
            t += Time.unscaledDeltaTime;
            group.alpha = Mathf.Clamp01(t / fadeTime);
            yield return null;
        }
        group.alpha = 1f;

        // wait, or skip with Space / Enter / Esc
        float wait = 0f;
        while (wait < showTime)
        {
            wait += Time.unscaledDeltaTime;
            var kb = Keyboard.current;
            if (kb != null && (kb.spaceKey.wasPressedThisFrame ||
                               kb.enterKey.wasPressedThisFrame ||
                               kb.escapeKey.wasPressedThisFrame))
                break;
            yield return null;
        }

        ReturnToMenu();
    }

    void ReturnToMenu()
    {
        Time.timeScale = 1f;

        if (MusicManager.Instance != null)
            MusicManager.Instance.Pause();   // same as the pause menu's exit button

        if (!string.IsNullOrEmpty(mainMenuSceneName) &&
            Application.CanStreamedLevelBeLoaded(mainMenuSceneName))
            SceneManager.LoadSceneAsync(mainMenuSceneName);
        else
            SceneManager.LoadSceneAsync(0);
    }
}