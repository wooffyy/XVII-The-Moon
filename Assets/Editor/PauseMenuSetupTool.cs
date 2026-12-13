#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Editor utility that builds the retro pixel-art In-Game Pause Menu inside Assets/Scenes/Player.unity,
/// reuses the existing Assets/Prefabs/UI/SettingsPanel.prefab (zero duplicate Settings UI or AudioManagers),
/// wires all persistent Inspector references and button events, and validates the integration.
/// </summary>
public static class PauseMenuSetupTool
{
    private const string MainMenuScenePath = "Assets/Scenes/Main Menu.unity";
    private const string CutsceneScenePath = "Assets/Scenes/OpeningCutscene.unity";
    private const string PlayerScenePath = "Assets/Scenes/Player.unity";

    private const string SettingsPanelPrefabPath = "Assets/Prefabs/UI/SettingsPanel.prefab";
    private const string FontAssetPath = "Assets/Fonts/PressStart2P-Regular SDF.asset";
    private const string PanelSpritePath = "Assets/UI/Sprites/PixelPanelFrame.png";
    private const string ButtonSpritePath = "Assets/UI/Sprites/PixelButtonFrame.png";
    private const string AccentBarSpritePath = "Assets/UI/Sprites/PixelAccentBar.png";

    [MenuItem("Tools/XVII The Moon/5. Build & Wire Pause Menu")]
    public static void BuildAndWirePauseMenu()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[PauseMenuSetup] Stop Play Mode before running Build & Wire Pause Menu.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.LogWarning("[PauseMenuSetup] Cancelled by user.");
            return;
        }

        if (!File.Exists(PlayerScenePath))
        {
            Debug.LogError($"[PauseMenuSetup] Gameplay scene not found at '{PlayerScenePath}'.");
            return;
        }

        GameObject settingsPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(SettingsPanelPrefabPath);
        if (settingsPrefab == null)
        {
            Debug.LogError($"[PauseMenuSetup] Existing SettingsPanel prefab not found at '{SettingsPanelPrefabPath}'. Run 'Tools > XVII The Moon > 1. Build & Wire Settings Menu' first.");
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;
        Scene playerScene = EditorSceneManager.OpenScene(PlayerScenePath, OpenSceneMode.Single);

        // 1. Ensure EventSystem with InputSystemUIInputModule exists (no duplicates)
        EnsureEventSystem(playerScene);

        // 2. Remove existing PauseCanvas if re-running (idempotent rebuild)
        foreach (GameObject root in playerScene.GetRootGameObjects())
        {
            if (root.name == "PauseCanvas")
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        // 3. Build PauseCanvas + HUD MENU button + PausePanel + reused SettingsPanel prefab
        BuildPauseCanvas(playerScene, settingsPrefab);

        EditorSceneManager.MarkSceneDirty(playerScene);
        EditorSceneManager.SaveScene(playerScene);

        // 4. Restore previous scene if different
        if (!string.IsNullOrEmpty(originalScenePath) && File.Exists(originalScenePath) && originalScenePath != PlayerScenePath)
        {
            EditorSceneManager.OpenScene(originalScenePath, OpenSceneMode.Single);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[PauseMenuSetup] Pause Menu built and wired in Player.unity. Running validation...");
        ValidatePauseMenu();
    }

    [MenuItem("Tools/XVII The Moon/6. Validate Pause Menu")]
    public static void ValidatePauseMenu()
    {
        List<string> passed = new List<string>();
        List<string> issues = new List<string>();

        string prevScene = SceneManager.GetActiveScene().path;
        bool needRestore = !string.IsNullOrEmpty(prevScene) && File.Exists(prevScene);

        // 1. Validate Player.unity
        if (File.Exists(PlayerScenePath))
        {
            Scene scene = EditorSceneManager.OpenScene(PlayerScenePath, OpenSceneMode.Single);
            var controllers = FindAllInScene<PauseMenuController>(scene);
            var inputModules = FindAllInScene<InputSystemUIInputModule>(scene);
            var audioManagers = FindAllInScene<AudioSettingsManager>(scene);
            var musicManagers = FindAllInScene<MusicManager>(scene);

            if (controllers.Count == 1)
                passed.Add("Single PauseMenuController present in Player.unity.");
            else
                issues.Add($"Expected 1 PauseMenuController in Player.unity, found {controllers.Count}.");

            if (inputModules.Count == 1)
                passed.Add("Single EventSystem with InputSystemUIInputModule present in Player.unity.");
            else
                issues.Add($"Expected 1 InputSystemUIInputModule in Player.unity, found {inputModules.Count}.");

            if (audioManagers.Count == 1)
                passed.Add("Single AudioSettingsManager present in Player.unity (no duplicates).");
            else
                issues.Add($"Expected 1 AudioSettingsManager in Player.unity, found {audioManagers.Count}.");

            if (musicManagers.Count == 1)
                passed.Add("Single MusicManager present in Player.unity (no duplicates).");
            else
                issues.Add($"Expected 1 MusicManager in Player.unity, found {musicManagers.Count}.");

            if (controllers.Count == 1)
            {
                PauseMenuController ctrl = controllers[0];
                SerializedObject so = new SerializedObject(ctrl);

                string[] requiredProps =
                {
                    "hudMenuButtonObject", "pausePanel", "settingsPanel", "settingsMenuUI",
                    "hudMenuButton", "continueButton", "settingsButton", "exitButton", "settingsBackButton"
                };

                bool allAssigned = true;
                foreach (string prop in requiredProps)
                {
                    if (so.FindProperty(prop)?.objectReferenceValue == null)
                    {
                        issues.Add($"PauseMenuController.{prop} is unassigned.");
                        allAssigned = false;
                    }
                }
                if (allAssigned)
                    passed.Add("All 9 PauseMenuController Inspector references are assigned.");

                // Verify persistent button onClick listeners
                CheckButtonWired(so.FindProperty("hudMenuButton")?.objectReferenceValue as Button, "Btn_HudMenu -> PauseGame", passed, issues);
                CheckButtonWired(so.FindProperty("continueButton")?.objectReferenceValue as Button, "Btn_Continue -> ResumeGame", passed, issues);
                CheckButtonWired(so.FindProperty("settingsButton")?.objectReferenceValue as Button, "Btn_Settings -> OpenSettings", passed, issues);
                CheckButtonWired(so.FindProperty("exitButton")?.objectReferenceValue as Button, "Btn_Exit -> ExitToMainMenu", passed, issues);
                CheckButtonWired(so.FindProperty("settingsBackButton")?.objectReferenceValue as Button, "SettingsPanel Btn_Back -> CloseSettings", passed, issues);

                // Verify SettingsPanel reuses existing prefab
                GameObject settingsGo = so.FindProperty("settingsPanel")?.objectReferenceValue as GameObject;
                if (settingsGo != null && PrefabUtility.IsPartOfPrefabInstance(settingsGo))
                    passed.Add("SettingsPanel reuses existing SettingsPanel.prefab (not duplicated).");
                else
                    issues.Add("SettingsPanel in Player.unity is not an instance of SettingsPanel.prefab.");
            }
        }
        else
        {
            issues.Add($"Missing gameplay scene at {PlayerScenePath}.");
        }

        // 2. Verify PauseMenuController is NOT present on Main Menu or OpeningCutscene
        foreach (string nonGameplayPath in new[] { MainMenuScenePath, CutsceneScenePath })
        {
            if (!File.Exists(nonGameplayPath)) continue;
            Scene s = EditorSceneManager.OpenScene(nonGameplayPath, OpenSceneMode.Single);
            int count = FindAllInScene<PauseMenuController>(s).Count;
            if (count == 0)
                passed.Add($"No PauseMenuController in {Path.GetFileName(nonGameplayPath)}.");
            else
                issues.Add($"Unexpected PauseMenuController found in {Path.GetFileName(nonGameplayPath)}.");
        }

        if (needRestore)
        {
            EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
        }

        string report = $"[PauseMenuSetup Validation] Passed: {passed.Count}, Issues: {issues.Count}\n" +
                        string.Join("\n", passed.Select(p => "  [OK] " + p)) +
                        (issues.Count > 0 ? "\n" + string.Join("\n", issues.Select(i => "  [ISSUE] " + i)) : "");

        if (issues.Count == 0)
            Debug.Log(report);
        else
            Debug.LogWarning(report);
    }

    // -------------------------------------------------------------------------
    // Scene Building
    // -------------------------------------------------------------------------
    private static void EnsureEventSystem(Scene scene)
    {
        EventSystem existing = FindAllInScene<EventSystem>(scene).FirstOrDefault();
        if (existing != null)
        {
            InputSystemUIInputModule existingModule = existing.GetComponent<InputSystemUIInputModule>();
            if (existingModule == null)
            {
                existingModule = existing.gameObject.AddComponent<InputSystemUIInputModule>();
            }
            if (existingModule.actionsAsset == null)
            {
                existingModule.AssignDefaultActions();
            }
            return;
        }

        GameObject esGo = new GameObject("EventSystem");
        esGo.AddComponent<EventSystem>();
        InputSystemUIInputModule uiModule = esGo.AddComponent<InputSystemUIInputModule>();
        if (uiModule.actionsAsset == null)
        {
            uiModule.AssignDefaultActions();
        }
    }

    private static void BuildPauseCanvas(Scene scene, GameObject settingsPrefab)
    {
        TMP_FontAsset pixelFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        Sprite panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>(PanelSpritePath);
        Sprite buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonSpritePath);
        Sprite accentBarSprite = AssetDatabase.LoadAssetAtPath<Sprite>(AccentBarSpritePath);

        // Root PauseCanvas (Screen Space - Overlay, Sort Order 100, 1920x1080 responsive scaling)
        GameObject canvasGo = new GameObject("PauseCanvas", typeof(RectTransform));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        PauseMenuController controller = canvasGo.AddComponent<PauseMenuController>();

        // 1. On-screen HUD MENU Button (Top-Right corner during gameplay)
        Button hudMenuBtn = CreateRetroButton(
            "Btn_HudMenu",
            canvasGo.transform,
            "MENU",
            pixelFont,
            buttonSprite,
            18f,
            new Vector2(176f, 52f),
            new Color(0.24f, 0.16f, 0.50f, 0.88f), // Deep Space Purple
            new Color(0.86f, 0.30f, 0.72f, 0.96f), // Neon Pink hover/selected
            new Color(1f, 0.80f, 0.28f, 1f));      // Starlight Yellow pressed

        RectTransform hudRt = hudMenuBtn.GetComponent<RectTransform>();
        hudRt.anchorMin = new Vector2(1f, 1f);
        hudRt.anchorMax = new Vector2(1f, 1f);
        hudRt.pivot = new Vector2(1f, 1f);
        hudRt.anchoredPosition = new Vector2(-34f, -28f);

        // 2. Centered Retro PausePanel (slightly transparent dark navy overlay)
        GameObject pausePanel = CreateUIObject("PausePanel", canvasGo.transform);
        StretchFull(pausePanel.GetComponent<RectTransform>());
        Image overlayImg = pausePanel.AddComponent<Image>();
        overlayImg.color = new Color(0.02f, 0.03f, 0.10f, 0.74f);
        overlayImg.raycastTarget = true;

        GameObject window = CreateUIObject("PanelWindow", pausePanel.transform);
        RectTransform windowRt = window.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.anchoredPosition = Vector2.zero;
        windowRt.sizeDelta = new Vector2(620f, 540f);

        Image windowImg = window.AddComponent<Image>();
        if (panelSprite != null)
        {
            windowImg.sprite = panelSprite;
            windowImg.type = Image.Type.Sliced;
            windowImg.pixelsPerUnitMultiplier = 0.25f;
        }
        windowImg.color = Color.white;

        VerticalLayoutGroup windowLayout = window.AddComponent<VerticalLayoutGroup>();
        windowLayout.padding = new RectOffset(52, 52, 46, 46);
        windowLayout.spacing = 28f;
        windowLayout.childAlignment = TextAnchor.UpperCenter;
        windowLayout.childControlWidth = true;
        windowLayout.childControlHeight = true;
        windowLayout.childForceExpandWidth = true;
        windowLayout.childForceExpandHeight = false;

        // Header: PAUSED + Retro Accent Bar
        GameObject header = CreateUIObject("Header", window.transform);
        AddLayoutElement(header, preferredHeight: 84f);
        VerticalLayoutGroup headerLayout = header.AddComponent<VerticalLayoutGroup>();
        headerLayout.spacing = 14f;
        headerLayout.childAlignment = TextAnchor.MiddleCenter;
        headerLayout.childControlWidth = true;
        headerLayout.childControlHeight = true;
        headerLayout.childForceExpandWidth = false;
        headerLayout.childForceExpandHeight = false;

        TextMeshProUGUI titleTmp = CreateTMP(
            "Title_Paused",
            header.transform,
            "PAUSED",
            pixelFont,
            44f,
            new Color(1f, 0.85f, 0.35f, 1f), // Starlight Yellow
            TextAlignmentOptions.Center,
            FontStyles.Bold);
        AddLayoutElement(titleTmp.gameObject, preferredWidth: 500f, preferredHeight: 54f);

        GameObject accentGo = CreateUIObject("AccentBar", header.transform);
        AddLayoutElement(accentGo, preferredWidth: 440f, preferredHeight: 8f);
        Image accentImg = accentGo.AddComponent<Image>();
        if (accentBarSprite != null)
        {
            accentImg.sprite = accentBarSprite;
            accentImg.type = Image.Type.Simple;
        }
        accentImg.color = Color.white;

        // Button Stack: CONTINUE, SETTINGS, EXIT
        GameObject btnList = CreateUIObject("ButtonList", window.transform);
        AddLayoutElement(btnList, preferredHeight: 268f);
        VerticalLayoutGroup btnLayout = btnList.AddComponent<VerticalLayoutGroup>();
        btnLayout.spacing = 20f;
        btnLayout.childAlignment = TextAnchor.MiddleCenter;
        btnLayout.childControlWidth = false;
        btnLayout.childControlHeight = false;
        btnLayout.childForceExpandWidth = false;
        btnLayout.childForceExpandHeight = false;

        Button continueBtn = CreateRetroButton(
            "Btn_Continue",
            btnList.transform,
            "CONTINUE",
            pixelFont,
            buttonSprite,
            22f,
            new Vector2(390f, 68f),
            new Color(0.14f, 0.56f, 0.66f, 1f), // Retro Cyan-Teal
            new Color(0.86f, 0.30f, 0.72f, 1f), // Neon Pink hover/selected
            new Color(1f, 0.80f, 0.28f, 1f));   // Starlight Yellow pressed

        Button settingsBtn = CreateRetroButton(
            "Btn_Settings",
            btnList.transform,
            "SETTINGS",
            pixelFont,
            buttonSprite,
            22f,
            new Vector2(390f, 68f),
            new Color(0.36f, 0.20f, 0.62f, 1f), // Deep Arcade Purple
            new Color(0.86f, 0.30f, 0.72f, 1f), // Neon Pink hover/selected
            new Color(1f, 0.80f, 0.28f, 1f));   // Starlight Yellow pressed

        Button exitBtn = CreateRetroButton(
            "Btn_Exit",
            btnList.transform,
            "EXIT",
            pixelFont,
            buttonSprite,
            22f,
            new Vector2(390f, 68f),
            new Color(0.56f, 0.16f, 0.36f, 1f), // Deep Crimson-Purple
            new Color(0.92f, 0.26f, 0.48f, 1f), // Bright Pink-Red hover/selected
            new Color(1f, 0.80f, 0.28f, 1f));   // Starlight Yellow pressed

        // 3. Instantiate Existing SettingsPanel Prefab (Zero Duplicate Settings UI)
        GameObject settingsPanelGo = (GameObject)PrefabUtility.InstantiatePrefab(settingsPrefab, canvasGo.transform);
        settingsPanelGo.name = "SettingsPanel";
        StretchFull(settingsPanelGo.GetComponent<RectTransform>());
        SettingsMenuUI settingsUI = settingsPanelGo.GetComponent<SettingsMenuUI>();
        Button settingsBackBtn = settingsPanelGo.GetComponentsInChildren<Button>(true)
            .FirstOrDefault(b => b.name == "Btn_Back");

        // 4. Wire Persistent Inspector Button Listeners
        ClearPersistentListeners(hudMenuBtn.onClick);
        UnityEventTools.AddPersistentListener(hudMenuBtn.onClick, controller.PauseGame);

        ClearPersistentListeners(continueBtn.onClick);
        UnityEventTools.AddPersistentListener(continueBtn.onClick, controller.ResumeGame);

        ClearPersistentListeners(settingsBtn.onClick);
        UnityEventTools.AddPersistentListener(settingsBtn.onClick, controller.OpenSettings);

        ClearPersistentListeners(exitBtn.onClick);
        UnityEventTools.AddPersistentListener(exitBtn.onClick, controller.ExitToMainMenu);

        if (settingsBackBtn != null)
        {
            ClearPersistentListeners(settingsBackBtn.onClick);
            UnityEventTools.AddPersistentListener(settingsBackBtn.onClick, controller.CloseSettings);
            EditorUtility.SetDirty(settingsBackBtn);
        }

        // 5. Assign All Inspector Fields on PauseMenuController
        SerializedObject ctrlSo = new SerializedObject(controller);
        ctrlSo.FindProperty("hudMenuButtonObject").objectReferenceValue = hudMenuBtn.gameObject;
        ctrlSo.FindProperty("pausePanel").objectReferenceValue = pausePanel;
        ctrlSo.FindProperty("settingsPanel").objectReferenceValue = settingsPanelGo;
        ctrlSo.FindProperty("settingsMenuUI").objectReferenceValue = settingsUI;
        ctrlSo.FindProperty("hudMenuButton").objectReferenceValue = hudMenuBtn;
        ctrlSo.FindProperty("continueButton").objectReferenceValue = continueBtn;
        ctrlSo.FindProperty("settingsButton").objectReferenceValue = settingsBtn;
        ctrlSo.FindProperty("exitButton").objectReferenceValue = exitBtn;
        ctrlSo.FindProperty("settingsBackButton").objectReferenceValue = settingsBackBtn;
        ctrlSo.FindProperty("mainMenuSceneName").stringValue = "Main Menu";
        ctrlSo.ApplyModifiedPropertiesWithoutUndo();

        // Start with PausePanel & SettingsPanel inactive and HUD MENU button visible
        pausePanel.SetActive(false);
        settingsPanelGo.SetActive(false);
        hudMenuBtn.gameObject.SetActive(true);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------
    private static Button CreateRetroButton(
        string name,
        Transform parent,
        string label,
        TMP_FontAsset font,
        Sprite sprite,
        float fontSize,
        Vector2 size,
        Color normalColor,
        Color highlightColor,
        Color pressedColor)
    {
        GameObject go = CreateUIObject(name, parent);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = size;

        Image img = go.AddComponent<Image>();
        if (sprite != null)
        {
            img.sprite = sprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 0.25f;
        }
        img.color = Color.white;

        Button btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        ColorBlock cb = btn.colors;
        cb.normalColor = normalColor;
        cb.highlightedColor = highlightColor;
        cb.selectedColor = highlightColor;
        cb.pressedColor = pressedColor;
        cb.fadeDuration = 0.08f;
        btn.colors = cb;

        go.AddComponent<PixelButtonFeedback>();

        TextMeshProUGUI tmp = CreateTMP(
            "Label_" + name,
            go.transform,
            label,
            font,
            fontSize,
            Color.white,
            TextAlignmentOptions.Center,
            FontStyles.Bold);
        StretchFull(tmp.rectTransform);

        return btn;
    }

    private static GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = LayerMask.NameToLayer("UI");
        go.transform.SetParent(parent, false);
        return go;
    }

    private static void StretchFull(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;
        rt.pivot = new Vector2(0.5f, 0.5f);
    }

    private static TextMeshProUGUI CreateTMP(
        string name,
        Transform parent,
        string text,
        TMP_FontAsset font,
        float fontSize,
        Color color,
        TextAlignmentOptions alignment,
        FontStyles style)
    {
        GameObject go = CreateUIObject(name, parent);
        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        if (font != null) tmp.font = font;
        tmp.fontSize = fontSize;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.fontStyle = style;
        tmp.textWrappingMode = TextWrappingModes.NoWrap;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static LayoutElement AddLayoutElement(GameObject go, float preferredWidth = -1f, float preferredHeight = -1f)
    {
        LayoutElement le = go.AddComponent<LayoutElement>();
        le.preferredWidth = preferredWidth;
        le.preferredHeight = preferredHeight;
        return le;
    }

    private static void ClearPersistentListeners(UnityEventBase unityEvent)
    {
        for (int i = unityEvent.GetPersistentEventCount() - 1; i >= 0; i--)
        {
            UnityEventTools.RemovePersistentListener(unityEvent, i);
        }
    }

    private static void CheckButtonWired(Button btn, string label, List<string> passed, List<string> issues)
    {
        if (btn != null && btn.onClick.GetPersistentEventCount() > 0)
            passed.Add($"Persistent onClick wired: {label}.");
        else
            issues.Add($"Missing persistent onClick listener: {label}.");
    }

    private static List<T> FindAllInScene<T>(Scene scene) where T : Component
    {
        List<T> results = new List<T>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            results.AddRange(root.GetComponentsInChildren<T>(true));
        }
        return results;
    }
}
#endif
