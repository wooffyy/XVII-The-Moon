#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Editor utility that creates OpeningCutscene_RT.renderTexture and Assets/Scenes/OpeningCutscene.unity,
/// integrates the opening cutscene into Build Settings and Main Menu.unity without creating duplicate
/// managers or breaking existing menu functionality, and validates the complete setup.
/// </summary>
public static class OpeningCutsceneSetupTool
{
    private const string MainMenuScenePath = "Assets/Scenes/Main Menu.unity";
    private const string CutsceneScenePath = "Assets/Scenes/OpeningCutscene.unity";
    private const string PlayerScenePath = "Assets/Scenes/Player.unity";

    private const string VideoClipPath = "Assets/Videos/OpeningCutscene.mp4";
    private const string RenderTexturePath = "Assets/Videos/OpeningCutscene_RT.renderTexture";
    private const string MixerAssetPath = "Assets/Audio/GameAudioMixer.mixer";
    private const string AudioManagerPrefabPath = "Assets/Prefabs/Audio/AudioSettingsManager.prefab";
    private const string FontAssetPath = "Assets/Fonts/PressStart2P-Regular SDF.asset";
    private const string ButtonSpritePath = "Assets/UI/Sprites/PixelButtonFrame.png";

    [MenuItem("Tools/XVII The Moon/3. Build & Wire Opening Cutscene")]
    public static void BuildAndWireOpeningCutscene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[OpeningCutsceneSetup] Stop Play Mode before running Build & Wire Opening Cutscene.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.LogWarning("[OpeningCutsceneSetup] Cancelled by user.");
            return;
        }

        VideoClip cutsceneClip = AssetDatabase.LoadAssetAtPath<VideoClip>(VideoClipPath);
        if (cutsceneClip == null)
        {
            Debug.LogError($"[OpeningCutsceneSetup] VideoClip not found at '{VideoClipPath}'. Make sure the video exists and is imported.");
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;

        // 1. Create or update 16:9 RenderTexture (1280x720 matching OpeningCutscene.mp4)
        RenderTexture rt = CreateOrUpdateRenderTexture(cutsceneClip);

        // 2. Load existing GameAudioMixer -> Music group (do not create duplicate mixer/managers)
        AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
        AudioMixerGroup musicGroup = mixer != null ? mixer.FindMatchingGroups("Music").FirstOrDefault() : null;
        GameObject audioManagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AudioManagerPrefabPath);

        // 3. Create/rebuild Assets/Scenes/OpeningCutscene.unity
        BuildCutsceneScene(cutsceneClip, rt, musicGroup, audioManagerPrefab);

        // 4. Update Main Menu.unity MainMenu scene names (preserving Start, Settings, Exit, VideoBackground)
        VerifyAndUpdateMainMenuScene();

        // 5. Update Build Settings: 0 = Main Menu, 1 = OpeningCutscene, 2 = Player
        UpdateBuildSettings();

        // 6. Restore original scene (or Main Menu)
        string sceneToReopen = !string.IsNullOrEmpty(originalScenePath) && File.Exists(originalScenePath)
            ? originalScenePath
            : MainMenuScenePath;
        if (File.Exists(sceneToReopen))
        {
            EditorSceneManager.OpenScene(sceneToReopen, OpenSceneMode.Single);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[OpeningCutsceneSetup] Opening cutscene setup complete. Running validation...");
        ValidateOpeningCutscene();
    }

    [MenuItem("Tools/XVII The Moon/4. Validate Opening Cutscene")]
    public static void ValidateOpeningCutscene()
    {
        List<string> passed = new List<string>();
        List<string> issues = new List<string>();

        // 1. Video asset & RenderTexture
        VideoClip clip = AssetDatabase.LoadAssetAtPath<VideoClip>(VideoClipPath);
        if (clip != null) passed.Add($"OpeningCutscene.mp4 found ({clip.width}x{clip.height}, audioTracks={clip.audioTrackCount}).");
        else issues.Add($"Missing VideoClip at {VideoClipPath}.");

        RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(RenderTexturePath);
        if (rt != null) passed.Add($"OpeningCutscene_RT found ({rt.width}x{rt.height}).");
        else issues.Add($"Missing RenderTexture at {RenderTexturePath}.");

        // 2. Build Settings order
        var buildScenes = EditorBuildSettings.scenes;
        int mainIdx = FindBuildSceneIndex(buildScenes, MainMenuScenePath);
        int cutIdx = FindBuildSceneIndex(buildScenes, CutsceneScenePath);
        int playerIdx = FindBuildSceneIndex(buildScenes, PlayerScenePath);

        if (mainIdx == 0 && cutIdx >= 0 && playerIdx >= 0)
            passed.Add($"Build Settings configured: [0] Main Menu, [{cutIdx}] OpeningCutscene, [{playerIdx}] Player.");
        else
            issues.Add($"Build Settings incomplete (MainMenu={mainIdx}, OpeningCutscene={cutIdx}, Player={playerIdx}).");

        // 3. Inspect OpeningCutscene.unity
        string prevScene = SceneManager.GetActiveScene().path;
        bool needRestore = !string.IsNullOrEmpty(prevScene) && File.Exists(prevScene);

        if (File.Exists(CutsceneScenePath))
        {
            Scene cutScene = EditorSceneManager.OpenScene(CutsceneScenePath, OpenSceneMode.Single);
            var controller = FindInScene<OpeningCutsceneController>(cutScene);
            var vp = FindInScene<VideoPlayer>(cutScene);
            var fitter = FindInScene<AspectRatioFitter>(cutScene);
            var inputModule = FindInScene<InputSystemUIInputModule>(cutScene);
            var audioMgr = FindInScene<AudioSettingsManager>(cutScene);

            if (controller != null)
            {
                SerializedObject so = new SerializedObject(controller);
                bool ok =
                    so.FindProperty("videoPlayer")?.objectReferenceValue != null &&
                    so.FindProperty("cutsceneClip")?.objectReferenceValue != null &&
                    so.FindProperty("targetRenderTexture")?.objectReferenceValue != null &&
                    so.FindProperty("videoDisplay")?.objectReferenceValue != null &&
                    so.FindProperty("cutsceneAudioSource")?.objectReferenceValue != null &&
                    so.FindProperty("skipButton")?.objectReferenceValue != null;

                if (ok) passed.Add("OpeningCutsceneController Inspector references are all assigned.");
                else issues.Add("OpeningCutsceneController has unassigned Inspector references.");

                Button skipBtn = so.FindProperty("skipButton")?.objectReferenceValue as Button;
                if (skipBtn != null && skipBtn.onClick.GetPersistentEventCount() > 0)
                    passed.Add("Btn_Skip persistent onClick listener wired to SkipCutscene().");
                else
                    issues.Add("Btn_Skip has no persistent onClick listener wired.");
            }
            else
            {
                issues.Add("OpeningCutsceneController missing in OpeningCutscene.unity.");
            }

            if (vp != null && vp.targetTexture != null && vp.clip != null)
                passed.Add("VideoPlayer wired to OpeningCutscene.mp4 and RenderTexture.");
            else
                issues.Add("VideoPlayer missing clip or RenderTexture in OpeningCutscene.unity.");

            if (vp != null)
            {
                AudioSource src = vp.GetComponent<AudioSource>();
                if (src != null && src.outputAudioMixerGroup != null)
                    passed.Add($"Cutscene AudioSource routed to mixer group '{src.outputAudioMixerGroup.name}'.");
                else
                    issues.Add("Cutscene AudioSource is not routed to GameAudioMixer -> Music.");
            }

            if (fitter != null && Mathf.Approximately(fitter.aspectRatio, 16f / 9f) && fitter.aspectMode == AspectRatioFitter.AspectMode.FitInParent)
                passed.Add("CutsceneDisplay maintains 16:9 aspect ratio via AspectRatioFitter (FitInParent).");
            else
                issues.Add("AspectRatioFitter (16:9 FitInParent) missing or misconfigured.");

            if (inputModule != null) passed.Add("EventSystem uses InputSystemUIInputModule.");
            else issues.Add("InputSystemUIInputModule missing in OpeningCutscene.unity.");

            if (audioMgr != null) passed.Add("AudioSettingsManager present in OpeningCutscene.unity (direct-play safe).");
            else issues.Add("AudioSettingsManager missing in OpeningCutscene.unity.");
        }
        else
        {
            issues.Add($"Cutscene scene missing at {CutsceneScenePath}.");
        }

        // 4. Inspect Main Menu.unity
        if (File.Exists(MainMenuScenePath))
        {
            Scene mainScene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            var mainMenu = FindInScene<MainMenu>(mainScene);
            if (mainMenu != null)
            {
                SerializedObject so = new SerializedObject(mainMenu);
                string cutName = so.FindProperty("cutsceneSceneName")?.stringValue;
                string gameName = so.FindProperty("gameplaySceneName")?.stringValue;
                if (cutName == "OpeningCutscene" && gameName == "Player")
                    passed.Add("MainMenu.cs configured for OpeningCutscene -> Player flow.");
                else
                    issues.Add($"MainMenu scene names unexpected (cutscene='{cutName}', gameplay='{gameName}').");
            }
            else
            {
                issues.Add("MainMenu script not found in Main Menu.unity.");
            }
        }

        if (needRestore)
        {
            EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
        }

        string report = $"[OpeningCutsceneSetup Validation] Passed: {passed.Count}, Issues: {issues.Count}\n" +
                        string.Join("\n", passed.Select(p => "  [OK] " + p)) +
                        (issues.Count > 0 ? "\n" + string.Join("\n", issues.Select(i => "  [ISSUE] " + i)) : "");

        if (issues.Count == 0)
            Debug.Log(report);
        else
            Debug.LogWarning(report);
    }

    // -------------------------------------------------------------------------
    // 1. RenderTexture
    // -------------------------------------------------------------------------
    private static RenderTexture CreateOrUpdateRenderTexture(VideoClip clip)
    {
        int width = clip != null && clip.width > 0 ? (int)clip.width : 1280;
        int height = clip != null && clip.height > 0 ? (int)clip.height : 720;

        RenderTexture existing = AssetDatabase.LoadAssetAtPath<RenderTexture>(RenderTexturePath);
        if (existing != null)
        {
            if (existing.width == width && existing.height == height)
            {
                return existing;
            }
            AssetDatabase.DeleteAsset(RenderTexturePath);
        }

        RenderTexture rt = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32)
        {
            name = "OpeningCutscene_RT",
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
            antiAliasing = 1,
            useMipMap = false,
            autoGenerateMips = false
        };
        rt.Create();

        AssetDatabase.CreateAsset(rt, RenderTexturePath);
        AssetDatabase.SaveAssets();
        return AssetDatabase.LoadAssetAtPath<RenderTexture>(RenderTexturePath);
    }

    // -------------------------------------------------------------------------
    // 2. Build Assets/Scenes/OpeningCutscene.unity
    // -------------------------------------------------------------------------
    private static void BuildCutsceneScene(
        VideoClip cutsceneClip,
        RenderTexture renderTexture,
        AudioMixerGroup musicGroup,
        GameObject audioManagerPrefab)
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // Main Camera (solid black for clean letterbox/pillarbox & AudioListener)
        GameObject camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        camGo.transform.position = new Vector3(0f, 0f, -10f);
        Camera cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.black;
        cam.orthographic = true;
        cam.orthographicSize = 5f;
        camGo.AddComponent<AudioListener>();

        // EventSystem (New Input System UI module, matching Main Menu.unity)
        GameObject esGo = new GameObject("EventSystem");
        esGo.AddComponent<EventSystem>();
        InputSystemUIInputModule uiInputModule = esGo.AddComponent<InputSystemUIInputModule>();
        if (uiInputModule.actionsAsset == null)
        {
            uiInputModule.AssignDefaultActions();
        }

        // AudioSettingsManager prefab (reuses existing prefab; auto-destroys if already persistent from Main Menu)
        if (audioManagerPrefab != null)
        {
            PrefabUtility.InstantiatePrefab(audioManagerPrefab, scene);
        }

        // Cutscene Canvas (Screen Space - Overlay, 1920x1080 Scale With Screen Size)
        GameObject canvasGo = new GameObject("CutsceneCanvas", typeof(RectTransform));
        canvasGo.layer = LayerMask.NameToLayer("UI");
        Canvas canvas = canvasGo.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 0;

        CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGo.AddComponent<GraphicRaycaster>();

        // Fullscreen Black Backdrop (handles ultrawide/4:3 letterbox bars cleanly)
        GameObject backdropGo = CreateUIObject("BlackBackdrop", canvasGo.transform);
        StretchFull(backdropGo.GetComponent<RectTransform>());
        Image backdropImg = backdropGo.AddComponent<Image>();
        backdropImg.color = Color.black;
        backdropImg.raycastTarget = false;

        // 16:9 Cutscene RawImage Container
        GameObject displayGo = CreateUIObject("CutsceneDisplay", canvasGo.transform);
        StretchFull(displayGo.GetComponent<RectTransform>());
        RawImage rawImage = displayGo.AddComponent<RawImage>();
        rawImage.texture = renderTexture;
        rawImage.color = Color.white;
        rawImage.raycastTarget = false;

        AspectRatioFitter aspectFitter = displayGo.AddComponent<AspectRatioFitter>();
        aspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        aspectFitter.aspectRatio = 16f / 9f;

        // Top-Right Retro Pixel SKIP Button
        TMP_FontAsset pixelFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        Sprite buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(ButtonSpritePath);

        GameObject skipGo = CreateUIObject("Btn_Skip", canvasGo.transform);
        RectTransform skipRt = skipGo.GetComponent<RectTransform>();
        skipRt.anchorMin = new Vector2(1f, 1f);
        skipRt.anchorMax = new Vector2(1f, 1f);
        skipRt.pivot = new Vector2(1f, 1f);
        skipRt.anchoredPosition = new Vector2(-42f, -36f);
        skipRt.sizeDelta = new Vector2(236f, 58f);

        Image skipImg = skipGo.AddComponent<Image>();
        if (buttonSprite != null)
        {
            skipImg.sprite = buttonSprite;
            skipImg.type = Image.Type.Sliced;
            skipImg.pixelsPerUnitMultiplier = 0.25f;
        }
        skipImg.color = Color.white;

        Button skipBtn = skipGo.AddComponent<Button>();
        skipBtn.targetGraphic = skipImg;
        ColorBlock skipColors = skipBtn.colors;
        skipColors.normalColor = new Color(0.24f, 0.16f, 0.48f, 0.86f);      // Translucent Space Purple
        skipColors.highlightedColor = new Color(0.86f, 0.30f, 0.72f, 0.96f); // Neon Pink hover
        skipColors.selectedColor = new Color(0.86f, 0.30f, 0.72f, 0.96f);
        skipColors.pressedColor = new Color(1f, 0.80f, 0.28f, 1f);           // Starlight Yellow press
        skipColors.fadeDuration = 0.08f;
        skipBtn.colors = skipColors;

        skipGo.AddComponent<PixelButtonFeedback>();

        GameObject skipLabelGo = CreateUIObject("Label_Skip", skipGo.transform);
        StretchFull(skipLabelGo.GetComponent<RectTransform>());
        TextMeshProUGUI skipTmp = skipLabelGo.AddComponent<TextMeshProUGUI>();
        skipTmp.text = "SKIP >>";
        if (pixelFont != null) skipTmp.font = pixelFont;
        skipTmp.fontSize = 20f;
        skipTmp.fontStyle = FontStyles.Bold;
        skipTmp.color = Color.white;
        skipTmp.alignment = TextAlignmentOptions.Center;
        skipTmp.textWrappingMode = TextWrappingModes.NoWrap;
        skipTmp.raycastTarget = false;

        // OpeningCutsceneManager (VideoPlayer + AudioSource + OpeningCutsceneController)
        GameObject mgrGo = new GameObject("OpeningCutsceneManager");
        AudioSource audioSrc = mgrGo.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.loop = false;
        audioSrc.spatialBlend = 0f;
        audioSrc.volume = 1f;
        audioSrc.outputAudioMixerGroup = musicGroup;

        VideoPlayer vp = mgrGo.AddComponent<VideoPlayer>();
        vp.playOnAwake = false;
        vp.isLooping = false;
        vp.waitForFirstFrame = true;
        vp.skipOnDrop = true;
        vp.clip = cutsceneClip;
        vp.renderMode = VideoRenderMode.RenderTexture;
        vp.targetTexture = renderTexture;
        vp.audioOutputMode = VideoAudioOutputMode.AudioSource;
        vp.controlledAudioTrackCount = 1;
        vp.EnableAudioTrack(0, true);
        vp.SetTargetAudioSource(0, audioSrc);

        OpeningCutsceneController controller = mgrGo.AddComponent<OpeningCutsceneController>();
        SerializedObject ctrlSo = new SerializedObject(controller);
        ctrlSo.FindProperty("videoPlayer").objectReferenceValue = vp;
        ctrlSo.FindProperty("cutsceneClip").objectReferenceValue = cutsceneClip;
        ctrlSo.FindProperty("targetRenderTexture").objectReferenceValue = renderTexture;
        ctrlSo.FindProperty("videoDisplay").objectReferenceValue = rawImage;
        ctrlSo.FindProperty("cutsceneAudioSource").objectReferenceValue = audioSrc;
        ctrlSo.FindProperty("musicMixerGroup").objectReferenceValue = musicGroup;
        ctrlSo.FindProperty("skipButton").objectReferenceValue = skipBtn;
        ctrlSo.FindProperty("gameplaySceneName").stringValue = "Player";
        ctrlSo.ApplyModifiedPropertiesWithoutUndo();

        // Persistent Inspector onClick binding for Btn_Skip
        UnityEventTools.AddPersistentListener(skipBtn.onClick, controller.SkipCutscene);

        EditorSceneManager.SaveScene(scene, CutsceneScenePath);
    }

    // -------------------------------------------------------------------------
    // 3. Update Main Menu.unity
    // -------------------------------------------------------------------------
    private static void VerifyAndUpdateMainMenuScene()
    {
        if (!File.Exists(MainMenuScenePath)) return;

        Scene scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        MainMenu mainMenu = FindInScene<MainMenu>(scene);
        if (mainMenu != null)
        {
            SerializedObject mmSo = new SerializedObject(mainMenu);
            mmSo.FindProperty("cutsceneSceneName").stringValue = "OpeningCutscene";
            mmSo.FindProperty("gameplaySceneName").stringValue = "Player";
            mmSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mainMenu);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
    }

    // -------------------------------------------------------------------------
    // 4. Update Build Settings
    // -------------------------------------------------------------------------
    private static void UpdateBuildSettings()
    {
        List<EditorBuildSettingsScene> updated = new List<EditorBuildSettingsScene>();

        // Ensure canonical order: 0 = Main Menu, 1 = OpeningCutscene, 2 = Player
        string[] corePaths = { MainMenuScenePath, CutsceneScenePath, PlayerScenePath };
        foreach (string path in corePaths)
        {
            if (File.Exists(path))
            {
                updated.Add(new EditorBuildSettingsScene(path, true));
            }
        }

        // Preserve any additional user scenes that were already in Build Settings
        foreach (var existing in EditorBuildSettings.scenes)
        {
            if (!corePaths.Contains(existing.path))
            {
                updated.Add(existing);
            }
        }

        EditorBuildSettings.scenes = updated.ToArray();
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------
    private static int FindBuildSceneIndex(EditorBuildSettingsScene[] scenes, string path)
    {
        for (int i = 0; i < scenes.Length; i++)
        {
            if (scenes[i].path == path && scenes[i].enabled) return i;
        }
        return -1;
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

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }
}
#endif
