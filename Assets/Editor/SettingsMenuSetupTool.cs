#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Editor utility that natively creates GameAudioMixer, configures pixel-art UI sprites,
/// builds the retro Settings Menu UI inside Main Menu.unity, wires all scene/prefab
/// references in both Main Menu.unity and Player.unity, and validates the integration.
/// </summary>
public static class SettingsMenuSetupTool
{
    private const string MainMenuScenePath = "Assets/Scenes/Main Menu.unity";
    private const string PlayerScenePath = "Assets/Scenes/Player.unity";
    private const string MixerAssetPath = "Assets/Audio/GameAudioMixer.mixer";
    private const string FontAssetPath = "Assets/Fonts/PressStart2P-Regular SDF.asset";
    private const string HoverClipPath = "Assets/Audio/UI_Hover_Retro.wav";
    private const string ClickClipPath = "Assets/Audio/UI_Click_Retro.wav";
    private const string SpriteFolderPath = "Assets/UI/Sprites";
    private const string AudioManagerPrefabPath = "Assets/Prefabs/Audio/AudioSettingsManager.prefab";
    private const string SettingsPanelPrefabPath = "Assets/Prefabs/UI/SettingsPanel.prefab";

    [MenuItem("Tools/XVII The Moon/1. Build & Wire Settings Menu")]
    public static void BuildAndWireAll()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[SettingsMenuSetup] Stop Play Mode before running Build & Wire Settings Menu.");
            return;
        }

        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
        {
            Debug.LogWarning("[SettingsMenuSetup] Cancelled by user.");
            return;
        }

        string originalScenePath = SceneManager.GetActiveScene().path;

        EnsureFolder("Assets/Prefabs");
        EnsureFolder("Assets/Prefabs/Audio");
        EnsureFolder("Assets/Prefabs/UI");

        // 1. Configure pixel-art UI sprite import settings (Point filter + 9-slice borders)
        ConfigurePixelSprites();

        // 2. Create or update GameAudioMixer with Master -> Music & SFX and exposed parameters
        AudioMixer mixer = CreateOrUpdateAudioMixer(out AudioMixerGroup musicGroup, out AudioMixerGroup sfxGroup, out bool paramsExposed);
        if (mixer == null)
        {
            Debug.LogError("[SettingsMenuSetup] Failed to create or load GameAudioMixer.mixer.");
            return;
        }

        // 3. Create or update reusable AudioSettingsManager prefab
        GameObject audioManagerPrefab = CreateOrUpdateAudioManagerPrefab(mixer, musicGroup, sfxGroup);

        // 4. Build & wire Settings Menu inside Main Menu.unity
        SetupMainMenuScene(mixer, musicGroup, sfxGroup, audioManagerPrefab);

        // 5. Wire MusicManager, PlayerController, and AudioSettingsManager inside Player.unity
        SetupPlayerScene(musicGroup, sfxGroup, audioManagerPrefab);

        // 6. Re-open Main Menu scene (or original scene)
        string sceneToReopen = !string.IsNullOrEmpty(originalScenePath) ? originalScenePath : MainMenuScenePath;
        if (File.Exists(sceneToReopen))
        {
            EditorSceneManager.OpenScene(sceneToReopen, OpenSceneMode.Single);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[SettingsMenuSetup] Setup complete. Running validation...");
        ValidateSetup();

        if (!paramsExposed)
        {
            Debug.LogWarning(
                "[SettingsMenuSetup] AudioMixer exposed parameters could not be verified automatically. " +
                "Open Window > Audio > Audio Mixer, select GameAudioMixer, right-click Volume on Music -> Expose (rename to MusicVolume), " +
                "and right-click Volume on SFX -> Expose (rename to SFXVolume).");
        }
    }

    [MenuItem("Tools/XVII The Moon/2. Validate Settings Menu")]
    public static void ValidateSetup()
    {
        List<string> issues = new List<string>();
        List<string> passed = new List<string>();

        // Validate AudioMixer
        AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
        if (mixer == null)
        {
            issues.Add("Missing AudioMixer at " + MixerAssetPath);
        }
        else
        {
            passed.Add("GameAudioMixer found.");
            var musicGroups = mixer.FindMatchingGroups("Music");
            var sfxGroups = mixer.FindMatchingGroups("SFX");

            if (musicGroups != null && musicGroups.Length > 0) passed.Add("Mixer group 'Music' found.");
            else issues.Add("Mixer group 'Music' is missing.");

            if (sfxGroups != null && sfxGroups.Length > 0) passed.Add("Mixer group 'SFX' found.");
            else issues.Add("Mixer group 'SFX' is missing.");

            if (mixer.GetFloat(AudioSettingsManager.MusicVolumeParam, out _)) passed.Add("Exposed parameter 'MusicVolume' verified.");
            else issues.Add("Exposed parameter 'MusicVolume' is NOT exposed on GameAudioMixer.");

            if (mixer.GetFloat(AudioSettingsManager.SfxVolumeParam, out _)) passed.Add("Exposed parameter 'SFXVolume' verified.");
            else issues.Add("Exposed parameter 'SFXVolume' is NOT exposed on GameAudioMixer.");
        }

        // Validate Main Menu scene
        string prevScene = SceneManager.GetActiveScene().path;
        bool needRestore = !string.IsNullOrEmpty(prevScene) && prevScene != MainMenuScenePath;

        if (File.Exists(MainMenuScenePath))
        {
            Scene mainScene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
            var mainMenu = FindInScene<MainMenu>(mainScene);
            var audioMgr = FindInScene<AudioSettingsManager>(mainScene);
            var settingsUI = FindInScene<SettingsMenuUI>(mainScene);
            var videoPlayer = FindInScene<VideoPlayer>(mainScene);

            if (mainMenu != null) passed.Add("MainMenu script found in Main Menu.unity.");
            else issues.Add("MainMenu script missing in Main Menu.unity.");

            if (audioMgr != null && audioMgr.AudioMixer != null && audioMgr.MusicMixerGroup != null && audioMgr.SfxMixerGroup != null)
                passed.Add("AudioSettingsManager present and wired in Main Menu.unity.");
            else
                issues.Add("AudioSettingsManager missing or has unassigned AudioMixer/Group references in Main Menu.unity.");

            if (settingsUI != null)
            {
                SerializedObject so = new SerializedObject(settingsUI);
                string[] requiredFields = { "musicSlider", "musicValueText", "sfxSlider", "sfxValueText", "backButton" };
                bool allAssigned = true;
                foreach (string f in requiredFields)
                {
                    if (so.FindProperty(f)?.objectReferenceValue == null)
                    {
                        issues.Add($"SettingsMenuUI.{f} is unassigned in Main Menu.unity.");
                        allAssigned = false;
                    }
                }
                if (allAssigned) passed.Add("SettingsMenuUI sliders, percentage texts, and Back button are wired.");
            }
            else
            {
                issues.Add("SettingsMenuUI not found in Main Menu.unity.");
            }

            if (videoPlayer != null)
            {
                AudioSource videoAudio = videoPlayer.GetComponent<AudioSource>();
                if (videoPlayer.audioOutputMode == VideoAudioOutputMode.AudioSource && videoAudio != null && videoAudio.outputAudioMixerGroup != null)
                    passed.Add($"VideoBackground audio routed to mixer group '{videoAudio.outputAudioMixerGroup.name}'.");
                else
                    issues.Add("VideoBackground VideoPlayer is not routed to an AudioSource with Music mixer group.");
            }
        }

        // Validate Player scene
        if (File.Exists(PlayerScenePath))
        {
            Scene playerScene = EditorSceneManager.OpenScene(PlayerScenePath, OpenSceneMode.Single);
            var musicMgr = FindInScene<MusicManager>(playerScene);
            var playerCtrl = FindInScene<PlayerController>(playerScene);
            var audioMgr = FindInScene<AudioSettingsManager>(playerScene);

            if (musicMgr != null)
            {
                AudioSource src = musicMgr.GetComponent<AudioSource>();
                if (src != null && src.outputAudioMixerGroup != null)
                    passed.Add($"Player.unity MusicManager routed to '{src.outputAudioMixerGroup.name}'.");
                else
                    issues.Add("Player.unity MusicManager AudioSource has no OutputAudioMixerGroup assigned.");
            }

            if (playerCtrl != null)
            {
                SerializedObject so = new SerializedObject(playerCtrl);
                if (so.FindProperty("sfxMixerGroup")?.objectReferenceValue != null)
                    passed.Add("Player.unity PlayerController.sfxMixerGroup assigned.");
                else
                    issues.Add("Player.unity PlayerController.sfxMixerGroup is unassigned.");
            }

            if (audioMgr != null) passed.Add("AudioSettingsManager present in Player.unity for direct-play support.");
            else issues.Add("AudioSettingsManager missing in Player.unity.");
        }

        if (needRestore && File.Exists(prevScene))
        {
            EditorSceneManager.OpenScene(prevScene, OpenSceneMode.Single);
        }
        else if (File.Exists(MainMenuScenePath))
        {
            EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);
        }

        string summary = $"[SettingsMenuSetup Validation] Passed: {passed.Count}, Issues: {issues.Count}\n" +
                         string.Join("\n", passed.Select(p => "  [OK] " + p)) +
                         (issues.Count > 0 ? "\n" + string.Join("\n", issues.Select(i => "  [ISSUE] " + i)) : "");

        if (issues.Count == 0)
            Debug.Log(summary);
        else
            Debug.LogWarning(summary);
    }

    // -------------------------------------------------------------------------
    // 1. Sprite Configuration
    // -------------------------------------------------------------------------
    private static void ConfigurePixelSprites()
    {
        AssetDatabase.Refresh();

        var configs = new Dictionary<string, Vector4>
        {
            { "PixelPanelFrame.png", new Vector4(6, 6, 6, 6) },
            { "PixelInnerBox.png", new Vector4(4, 4, 4, 4) },
            { "PixelButtonFrame.png", new Vector4(4, 4, 4, 4) },
            { "PixelSliderTrack.png", new Vector4(4, 4, 4, 4) },
            { "PixelSliderFill.png", new Vector4(3, 3, 3, 3) },
            { "PixelSliderHandle.png", Vector4.zero },
            { "PixelAccentBar.png", Vector4.zero },
        };

        foreach (var kvp in configs)
        {
            string path = $"{SpriteFolderPath}/{kvp.Key}";
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.spritePixelsPerUnit = 16;
            importer.spriteBorder = kvp.Value;
            importer.SaveAndReimport();
        }
    }

    // -------------------------------------------------------------------------
    // 2. Native AudioMixer Creation via Reflection
    // -------------------------------------------------------------------------
    private static AudioMixer CreateOrUpdateAudioMixer(out AudioMixerGroup musicGroup, out AudioMixerGroup sfxGroup, out bool paramsExposed)
    {
        musicGroup = null;
        sfxGroup = null;
        paramsExposed = false;

        Type controllerType = FindEditorType("UnityEditor.Audio.AudioMixerController");
        Type groupType = FindEditorType("UnityEditor.Audio.AudioMixerGroupController");
        Type exposedParamType = FindEditorType("UnityEditor.Audio.ExposedAudioParameter");

        AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);

        if (controllerType == null || groupType == null)
        {
            Debug.LogWarning("[SettingsMenuSetup] Could not locate internal AudioMixerController types via reflection.");
            if (mixer != null)
            {
                musicGroup = mixer.FindMatchingGroups("Music").FirstOrDefault();
                sfxGroup = mixer.FindMatchingGroups("SFX").FirstOrDefault();
            }
            return mixer;
        }

        object controllerObj = mixer;
        if (controllerObj == null)
        {
            MethodInfo createMethod = controllerType.GetMethod(
                "CreateMixerControllerAtPath",
                BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            if (createMethod != null)
            {
                controllerObj = createMethod.Invoke(null, new object[] { MixerAssetPath });
                mixer = controllerObj as AudioMixer;
            }
        }

        if (mixer == null || controllerObj == null)
        {
            return null;
        }

        PropertyInfo masterProp = controllerType.GetProperty("masterGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        object masterGroupObj = masterProp?.GetValue(controllerObj);

        musicGroup = mixer.FindMatchingGroups("Music").FirstOrDefault();
        if (musicGroup == null)
        {
            musicGroup = CreateChildMixerGroup(controllerType, controllerObj, masterGroupObj, "Music");
        }

        sfxGroup = mixer.FindMatchingGroups("SFX").FirstOrDefault();
        if (sfxGroup == null)
        {
            sfxGroup = CreateChildMixerGroup(controllerType, controllerObj, masterGroupObj, "SFX");
        }

        // Expose MusicVolume and SFXVolume parameters
        bool musicExposed = ExposeGroupVolume(controllerType, groupType, exposedParamType, controllerObj, musicGroup, AudioSettingsManager.MusicVolumeParam);
        bool sfxExposed = ExposeGroupVolume(controllerType, groupType, exposedParamType, controllerObj, sfxGroup, AudioSettingsManager.SfxVolumeParam);

        EditorUtility.SetDirty(mixer);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        // Reload and verify via public Unity AudioMixer API
        mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);
        musicGroup = mixer.FindMatchingGroups("Music").FirstOrDefault();
        sfxGroup = mixer.FindMatchingGroups("SFX").FirstOrDefault();

        bool verifiedMusic = mixer.GetFloat(AudioSettingsManager.MusicVolumeParam, out _);
        bool verifiedSfx = mixer.GetFloat(AudioSettingsManager.SfxVolumeParam, out _);
        paramsExposed = (musicExposed && sfxExposed) || (verifiedMusic && verifiedSfx);

        return mixer;
    }

    private static AudioMixerGroup CreateChildMixerGroup(Type controllerType, object controllerObj, object parentGroupObj, string groupName)
    {
        MethodInfo createGroup = controllerType.GetMethod("CreateNewGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        MethodInfo addChild = controllerType.GetMethod("AddChildToParent", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        if (createGroup == null || addChild == null || parentGroupObj == null)
            return null;

        object childObj = createGroup.GetParameters().Length == 2
            ? createGroup.Invoke(controllerObj, new object[] { groupName, false })
            : createGroup.Invoke(controllerObj, new object[] { groupName });
        if (childObj == null) return null;

        addChild.Invoke(controllerObj, new object[] { childObj, parentGroupObj });

        // Note: Do NOT call AddGroupToCurrentView here — freshly created AudioMixers
        // have an empty m_AudioMixerGroupViews array until opened in the Mixer window.
        return childObj as AudioMixerGroup;
    }

    private static bool ExposeGroupVolume(
        Type controllerType,
        Type groupType,
        Type exposedParamType,
        object controllerObj,
        AudioMixerGroup group,
        string exposedName)
    {
        try
        {
            if (group == null || exposedParamType == null) return false;

            MethodInfo getVolumeGuid = groupType.GetMethod("GetGUIDForVolume", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            PropertyInfo exposedParamsProp = controllerType.GetProperty("exposedParameters", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            if (getVolumeGuid == null || exposedParamsProp == null) return false;

            object volumeGuid = getVolumeGuid.Invoke(group, null);
            if (volumeGuid == null) return false;

            FieldInfo guidField = exposedParamType.GetField("guid", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            FieldInfo nameField = exposedParamType.GetField("name", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (guidField == null || nameField == null) return false;

            Array existing = exposedParamsProp.GetValue(controllerObj) as Array;
            bool alreadyExists = false;
            if (existing != null)
            {
                for (int i = 0; i < existing.Length; i++)
                {
                    object item = existing.GetValue(i);
                    object itemGuid = guidField.GetValue(item);
                    string itemName = nameField.GetValue(item) as string;
                    if (Equals(itemGuid, volumeGuid) || itemName == exposedName)
                    {
                        guidField.SetValue(item, volumeGuid);
                        nameField.SetValue(item, exposedName);
                        existing.SetValue(item, i);
                        alreadyExists = true;
                        break;
                    }
                }
            }

            if (alreadyExists)
            {
                exposedParamsProp.SetValue(controllerObj, existing);
                return true;
            }

            object newParam = Activator.CreateInstance(exposedParamType);
            guidField.SetValue(newParam, volumeGuid);
            nameField.SetValue(newParam, exposedName);

            int oldLen = existing?.Length ?? 0;
            Array expanded = Array.CreateInstance(exposedParamType, oldLen + 1);
            if (existing != null && oldLen > 0)
            {
                Array.Copy(existing, expanded, oldLen);
            }
            expanded.SetValue(newParam, oldLen);
            exposedParamsProp.SetValue(controllerObj, expanded);

            MethodInfo onChanged = controllerType.GetMethod("OnChangedExposedParameter", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            onChanged?.Invoke(controllerObj, null);
            return true;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[SettingsMenuSetup] Could not auto-expose '{exposedName}': {ex.Message}");
            return false;
        }
    }

    private static Type FindEditorType(string fullName)
    {
        return typeof(Editor).Assembly.GetType(fullName);
    }

    // -------------------------------------------------------------------------
    // 3. AudioSettingsManager Prefab
    // -------------------------------------------------------------------------
    private static GameObject CreateOrUpdateAudioManagerPrefab(AudioMixer mixer, AudioMixerGroup musicGroup, AudioMixerGroup sfxGroup)
    {
        AudioClip hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(HoverClipPath);
        AudioClip clickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);

        GameObject temp = new GameObject("AudioSettingsManager");
        AudioSettingsManager mgr = temp.AddComponent<AudioSettingsManager>();

        SerializedObject so = new SerializedObject(mgr);
        so.FindProperty("audioMixer").objectReferenceValue = mixer;
        so.FindProperty("musicMixerGroup").objectReferenceValue = musicGroup;
        so.FindProperty("sfxMixerGroup").objectReferenceValue = sfxGroup;
        so.FindProperty("defaultHoverClip").objectReferenceValue = hoverClip;
        so.FindProperty("defaultClickClip").objectReferenceValue = clickClip;
        so.ApplyModifiedPropertiesWithoutUndo();

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(temp, AudioManagerPrefabPath);
        UnityEngine.Object.DestroyImmediate(temp);
        return prefab;
    }

    // -------------------------------------------------------------------------
    // 4. Main Menu Scene Setup
    // -------------------------------------------------------------------------
    private static void SetupMainMenuScene(AudioMixer mixer, AudioMixerGroup musicGroup, AudioMixerGroup sfxGroup, GameObject audioManagerPrefab)
    {
        Scene scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);

        // 4a. Ensure AudioSettingsManager exists in Main Menu scene
        EnsureAudioSettingsManagerInScene(scene, audioManagerPrefab, mixer, musicGroup, sfxGroup);

        // 4b. Route VideoBackground VideoPlayer audio -> Music AudioMixerGroup
        VideoPlayer videoPlayer = FindInScene<VideoPlayer>(scene);
        if (videoPlayer != null)
        {
            AudioSource videoAudio = videoPlayer.GetComponent<AudioSource>();
            if (videoAudio == null)
            {
                videoAudio = videoPlayer.gameObject.AddComponent<AudioSource>();
            }
            videoAudio.playOnAwake = false;
            videoAudio.loop = false;
            videoAudio.spatialBlend = 0f;
            videoAudio.volume = 1f;
            videoAudio.outputAudioMixerGroup = musicGroup;

            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.controlledAudioTrackCount = 1;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, videoAudio);

            EditorUtility.SetDirty(videoAudio);
            EditorUtility.SetDirty(videoPlayer);
        }

        // 4c. Locate root Canvas, MenuContainer, MainMenu, and existing buttons
        Canvas rootCanvas = scene.GetRootGameObjects()
            .Select(g => g.GetComponent<Canvas>())
            .FirstOrDefault(c => c != null);

        if (rootCanvas == null)
        {
            Debug.LogError("[SettingsMenuSetup] Root Canvas not found in Main Menu.unity.");
            return;
        }

        Transform menuContainerT = rootCanvas.transform.Find("MenuContainer");
        MainMenu mainMenu = FindInScene<MainMenu>(scene);

        // 4d. Build or rebuild SettingsPanel directly under root Canvas (sibling of MenuContainer)
        Transform existingPanel = rootCanvas.transform.Find("SettingsPanel");
        if (existingPanel != null)
        {
            UnityEngine.Object.DestroyImmediate(existingPanel.gameObject);
        }

        GameObject settingsPanelGo = BuildSettingsPanelHierarchy(rootCanvas.transform, mainMenu, out SettingsMenuUI settingsUI);

        // Save a reusable prefab asset copy (for future Pause Menu reuse)
        PrefabUtility.SaveAsPrefabAsset(settingsPanelGo, SettingsPanelPrefabPath);

        // Wire Back button to MainMenu.CloseSettings on the scene instance
        Button backBtn = settingsPanelGo.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Btn_Back");
        if (backBtn != null && mainMenu != null)
        {
            ClearPersistentListeners(backBtn.onClick);
            UnityEventTools.AddPersistentListener(backBtn.onClick, mainMenu.CloseSettings);
            EditorUtility.SetDirty(backBtn);
        }

        // Start inactive so the Main Menu opens cleanly
        settingsPanelGo.SetActive(false);

        // 4e. Wire MainMenu component & existing menu buttons
        AudioClip hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(HoverClipPath);
        AudioClip clickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);

        Transform btnSettingsT = menuContainerT != null ? menuContainerT.Find("Btn_Settings") : null;
        Transform btnExitT = menuContainerT != null ? menuContainerT.Find("Btn_Exit") : null;
        Transform btnStartT = menuContainerT != null ? menuContainerT.Find("Btn_Start") : null;

        if (mainMenu != null)
        {
            SerializedObject mmSo = new SerializedObject(mainMenu);
            mmSo.FindProperty("menuContainer").objectReferenceValue = menuContainerT != null ? menuContainerT.gameObject : null;
            mmSo.FindProperty("settingsPanel").objectReferenceValue = settingsPanelGo;
            mmSo.FindProperty("settingsMenuUI").objectReferenceValue = settingsUI;
            mmSo.FindProperty("settingsReturnButton").objectReferenceValue = btnSettingsT != null ? btnSettingsT.gameObject : null;
            mmSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(mainMenu);
        }

        if (btnSettingsT != null && mainMenu != null)
        {
            Button btnSettings = btnSettingsT.GetComponent<Button>();
            if (btnSettings != null)
            {
                ClearPersistentListeners(btnSettings.onClick);
                UnityEventTools.AddPersistentListener(btnSettings.onClick, mainMenu.OpenSettings);
                EditorUtility.SetDirty(btnSettings);
            }
        }

        if (btnExitT != null && mainMenu != null)
        {
            Button btnExit = btnExitT.GetComponent<Button>();
            if (btnExit != null && btnExit.onClick.GetPersistentEventCount() == 0)
            {
                UnityEventTools.AddPersistentListener(btnExit.onClick, mainMenu.ExitGame);
                EditorUtility.SetDirty(btnExit);
            }
        }

        // Assign retro hover/click clips on existing RetroMenuButton components (routed via AudioSettingsManager SFX group)
        foreach (Transform t in new[] { btnStartT, btnSettingsT, btnExitT })
        {
            if (t == null) continue;
            RetroMenuButton rmb = t.GetComponent<RetroMenuButton>();
            if (rmb == null) continue;

            SerializedObject rmbSo = new SerializedObject(rmb);
            if (rmbSo.FindProperty("hoverClip").objectReferenceValue == null)
                rmbSo.FindProperty("hoverClip").objectReferenceValue = hoverClip;
            if (rmbSo.FindProperty("clickClip").objectReferenceValue == null)
                rmbSo.FindProperty("clickClip").objectReferenceValue = clickClip;

            SerializedProperty normalTintProp = rmbSo.FindProperty("normalTint");
            SerializedProperty hoverTintProp = rmbSo.FindProperty("hoverTint");
            if (normalTintProp != null && hoverTintProp != null && normalTintProp.colorValue == hoverTintProp.colorValue)
            {
                Color brightened = Color.Lerp(normalTintProp.colorValue, Color.white, 0.55f);
                brightened.a = 1f;
                hoverTintProp.colorValue = brightened;
            }

            rmbSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(rmb);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static GameObject BuildSettingsPanelHierarchy(Transform canvasParent, MainMenu mainMenu, out SettingsMenuUI settingsUI)
    {
        TMP_FontAsset pixelFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontAssetPath);
        Sprite panelSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelPanelFrame.png");
        Sprite innerBoxSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelInnerBox.png");
        Sprite buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelButtonFrame.png");
        Sprite trackSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelSliderTrack.png");
        Sprite fillSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelSliderFill.png");
        Sprite handleSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelSliderHandle.png");
        Sprite accentBarSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{SpriteFolderPath}/PixelAccentBar.png");
        AudioClip hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(HoverClipPath);

        // Root overlay: full-screen translucent deep space backdrop
        GameObject panelRoot = CreateUIObject("SettingsPanel", canvasParent);
        StretchFull(panelRoot.GetComponent<RectTransform>());
        Image backdrop = panelRoot.AddComponent<Image>();
        backdrop.color = new Color(0.02f, 0.03f, 0.10f, 0.72f);
        backdrop.raycastTarget = true;

        settingsUI = panelRoot.AddComponent<SettingsMenuUI>();

        // Centered pixel-art window frame
        GameObject window = CreateUIObject("PanelWindow", panelRoot.transform);
        RectTransform windowRt = window.GetComponent<RectTransform>();
        windowRt.anchorMin = new Vector2(0.5f, 0.5f);
        windowRt.anchorMax = new Vector2(0.5f, 0.5f);
        windowRt.pivot = new Vector2(0.5f, 0.5f);
        windowRt.anchoredPosition = Vector2.zero;
        windowRt.sizeDelta = new Vector2(900f, 640f);

        Image windowImg = window.AddComponent<Image>();
        windowImg.sprite = panelSprite;
        windowImg.type = Image.Type.Sliced;
        windowImg.pixelsPerUnitMultiplier = 0.25f; // Crisp chunky 4x pixel borders!
        windowImg.color = Color.white;

        VerticalLayoutGroup windowLayout = window.AddComponent<VerticalLayoutGroup>();
        windowLayout.padding = new RectOffset(52, 52, 42, 42);
        windowLayout.spacing = 24f;
        windowLayout.childAlignment = TextAnchor.UpperCenter;
        windowLayout.childControlWidth = true;
        windowLayout.childControlHeight = true;
        windowLayout.childForceExpandWidth = true;
        windowLayout.childForceExpandHeight = false;

        // --- TITLE SECTION ---
        GameObject header = CreateUIObject("Header", window.transform);
        AddLayoutElement(header, preferredHeight: 82f);
        VerticalLayoutGroup headerLayout = header.AddComponent<VerticalLayoutGroup>();
        headerLayout.spacing = 14f;
        headerLayout.childAlignment = TextAnchor.MiddleCenter;
        headerLayout.childControlWidth = true;
        headerLayout.childControlHeight = true;
        headerLayout.childForceExpandWidth = false;
        headerLayout.childForceExpandHeight = false;

        TextMeshProUGUI titleTmp = CreateTMP("Title_Settings", header.transform, "SETTINGS", pixelFont, 42f, new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.Center, FontStyles.Bold);
        AddLayoutElement(titleTmp.gameObject, preferredWidth: 740f, preferredHeight: 52f);

        GameObject accentBarGo = CreateUIObject("AccentBar", header.transform);
        AddLayoutElement(accentBarGo, preferredWidth: 560f, preferredHeight: 8f);
        Image accentImg = accentBarGo.AddComponent<Image>();
        accentImg.sprite = accentBarSprite;
        accentImg.type = Image.Type.Simple;
        accentImg.color = Color.white;

        // --- MUSIC VOLUME ROW ---
        BuildVolumeRow(
            window.transform,
            "MusicRow",
            "MUSIC VOLUME",
            new Color(0.85f, 0.36f, 0.95f, 1f), // Purple-Pink
            new Color(0.95f, 0.58f, 1f, 1f),    // Light Pink-Purple label
            pixelFont, innerBoxSprite, trackSprite, fillSprite, handleSprite, buttonSprite,
            out Slider musicSlider,
            out TextMeshProUGUI musicValueText,
            out Image musicFillImage,
            out Button musicMuteBtn,
            out Image musicMuteImg,
            out TextMeshProUGUI musicMuteLabel);

        // --- SOUND EFFECTS VOLUME ROW ---
        BuildVolumeRow(
            window.transform,
            "SfxRow",
            "SOUND EFFECTS VOLUME",
            new Color(0.26f, 0.91f, 1f, 1f),    // Electric Cyan
            new Color(0.30f, 0.88f, 0.54f, 1f), // Retro Arcade Green label
            pixelFont, innerBoxSprite, trackSprite, fillSprite, handleSprite, buttonSprite,
            out Slider sfxSlider,
            out TextMeshProUGUI sfxValueText,
            out Image sfxFillImage,
            out Button sfxMuteBtn,
            out Image sfxMuteImg,
            out TextMeshProUGUI sfxMuteLabel);

        // --- FOOTER / BACK BUTTON ---
        GameObject footer = CreateUIObject("Footer", window.transform);
        AddLayoutElement(footer, preferredHeight: 74f);
        HorizontalLayoutGroup footerLayout = footer.AddComponent<HorizontalLayoutGroup>();
        footerLayout.childAlignment = TextAnchor.MiddleCenter;
        footerLayout.childControlWidth = false;
        footerLayout.childControlHeight = false;
        footerLayout.childForceExpandWidth = false;
        footerLayout.childForceExpandHeight = false;

        GameObject backBtnGo = CreateUIObject("Btn_Back", footer.transform);
        RectTransform backRt = backBtnGo.GetComponent<RectTransform>();
        backRt.sizeDelta = new Vector2(300f, 64f);

        Image backImg = backBtnGo.AddComponent<Image>();
        backImg.sprite = buttonSprite;
        backImg.type = Image.Type.Sliced;
        backImg.pixelsPerUnitMultiplier = 0.25f;
        backImg.color = Color.white;

        Button backBtn = backBtnGo.AddComponent<Button>();
        backBtn.targetGraphic = backImg;
        ColorBlock backColors = backBtn.colors;
        backColors.normalColor = new Color(0.36f, 0.20f, 0.62f, 1f);      // Deep Arcade Purple
        backColors.highlightedColor = new Color(0.86f, 0.30f, 0.72f, 1f); // Vivid Neon Pink hover
        backColors.selectedColor = new Color(0.86f, 0.30f, 0.72f, 1f);    // Vivid Neon Pink selected
        backColors.pressedColor = new Color(1f, 0.80f, 0.28f, 1f);        // Starlight Yellow press
        backColors.fadeDuration = 0.08f;
        backBtn.colors = backColors;

        backBtnGo.AddComponent<PixelButtonFeedback>();

        TextMeshProUGUI backLabel = CreateTMP("Label_Back", backBtnGo.transform, "< BACK", pixelFont, 24f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        StretchFull(backLabel.rectTransform);

        // Wire persistent slider & mute events to SettingsMenuUI
        UnityEventTools.AddPersistentListener(musicSlider.onValueChanged, settingsUI.OnMusicSliderChanged);
        UnityEventTools.AddPersistentListener(sfxSlider.onValueChanged, settingsUI.OnSfxSliderChanged);
        UnityEventTools.AddPersistentListener(musicMuteBtn.onClick, settingsUI.ToggleMusicMute);
        UnityEventTools.AddPersistentListener(sfxMuteBtn.onClick, settingsUI.ToggleSfxMute);

        // Wire SerializedObject fields on SettingsMenuUI
        SerializedObject uiSo = new SerializedObject(settingsUI);
        uiSo.FindProperty("musicSlider").objectReferenceValue = musicSlider;
        uiSo.FindProperty("musicValueText").objectReferenceValue = musicValueText;
        uiSo.FindProperty("musicFillImage").objectReferenceValue = musicFillImage;
        uiSo.FindProperty("musicMuteButton").objectReferenceValue = musicMuteBtn;
        uiSo.FindProperty("musicMuteButtonImage").objectReferenceValue = musicMuteImg;
        uiSo.FindProperty("musicMuteLabel").objectReferenceValue = musicMuteLabel;

        uiSo.FindProperty("sfxSlider").objectReferenceValue = sfxSlider;
        uiSo.FindProperty("sfxValueText").objectReferenceValue = sfxValueText;
        uiSo.FindProperty("sfxFillImage").objectReferenceValue = sfxFillImage;
        uiSo.FindProperty("sfxMuteButton").objectReferenceValue = sfxMuteBtn;
        uiSo.FindProperty("sfxMuteButtonImage").objectReferenceValue = sfxMuteImg;
        uiSo.FindProperty("sfxMuteLabel").objectReferenceValue = sfxMuteLabel;

        uiSo.FindProperty("backButton").objectReferenceValue = backBtn;
        uiSo.FindProperty("sfxPreviewClip").objectReferenceValue = hoverClip;
        uiSo.ApplyModifiedPropertiesWithoutUndo();

        return panelRoot;
    }

    private static void BuildVolumeRow(
        Transform parent,
        string rowName,
        string labelText,
        Color fillColor,
        Color labelColor,
        TMP_FontAsset font,
        Sprite innerBoxSprite,
        Sprite trackSprite,
        Sprite fillSprite,
        Sprite handleSprite,
        Sprite buttonSprite,
        out Slider slider,
        out TextMeshProUGUI valueText,
        out Image fillImage,
        out Button muteButton,
        out Image muteImage,
        out TextMeshProUGUI muteLabel)
    {
        GameObject rowGo = CreateUIObject(rowName, parent);
        AddLayoutElement(rowGo, preferredHeight: 148f);

        Image rowBg = rowGo.AddComponent<Image>();
        rowBg.sprite = innerBoxSprite;
        rowBg.type = Image.Type.Sliced;
        rowBg.pixelsPerUnitMultiplier = 0.25f;
        rowBg.color = Color.white;

        VerticalLayoutGroup rowLayout = rowGo.AddComponent<VerticalLayoutGroup>();
        rowLayout.padding = new RectOffset(28, 28, 20, 22);
        rowLayout.spacing = 18f;
        rowLayout.childAlignment = TextAnchor.MiddleCenter;
        rowLayout.childControlWidth = true;
        rowLayout.childControlHeight = true;
        rowLayout.childForceExpandWidth = true;
        rowLayout.childForceExpandHeight = false;

        // Top sub-row: Label + Percentage
        GameObject topRow = CreateUIObject("HeaderRow", rowGo.transform);
        AddLayoutElement(topRow, preferredHeight: 36f);
        HorizontalLayoutGroup topLayout = topRow.AddComponent<HorizontalLayoutGroup>();
        topLayout.childAlignment = TextAnchor.MiddleLeft;
        topLayout.childControlWidth = true;
        topLayout.childControlHeight = true;
        topLayout.childForceExpandWidth = false;
        topLayout.childForceExpandHeight = true;

        TextMeshProUGUI titleLabel = CreateTMP("Label", topRow.transform, labelText, font, 20f, labelColor, TextAlignmentOptions.MidlineLeft, FontStyles.Bold);
        titleLabel.enableAutoSizing = true;
        titleLabel.fontSizeMin = 13f;
        titleLabel.fontSizeMax = 20f;
        LayoutElement titleLe = titleLabel.gameObject.AddComponent<LayoutElement>();
        titleLe.flexibleWidth = 1f;

        valueText = CreateTMP("ValuePercent", topRow.transform, "80%", font, 22f, new Color(1f, 0.85f, 0.35f, 1f), TextAlignmentOptions.MidlineRight, FontStyles.Bold);
        AddLayoutElement(valueText.gameObject, preferredWidth: 140f);

        // Bottom sub-row: Pixel Slider + Mute Toggle Button
        GameObject controlRow = CreateUIObject("ControlRow", rowGo.transform);
        AddLayoutElement(controlRow, preferredHeight: 48f);
        HorizontalLayoutGroup ctrlLayout = controlRow.AddComponent<HorizontalLayoutGroup>();
        ctrlLayout.spacing = 22f;
        ctrlLayout.childAlignment = TextAnchor.MiddleCenter;
        ctrlLayout.childControlWidth = true;
        ctrlLayout.childControlHeight = false;
        ctrlLayout.childForceExpandWidth = false;
        ctrlLayout.childForceExpandHeight = false;

        // Pixel Slider
        string sliderName = rowName.StartsWith("Music") ? "Slider_Music" : "Slider_SFX";
        GameObject sliderGo = CreateUIObject(sliderName, controlRow.transform);
        RectTransform sliderRt = sliderGo.GetComponent<RectTransform>();
        sliderRt.sizeDelta = new Vector2(540f, 40f);
        LayoutElement sliderLe = sliderGo.AddComponent<LayoutElement>();
        sliderLe.flexibleWidth = 1f;
        sliderLe.preferredHeight = 40f;

        slider = sliderGo.AddComponent<Slider>();
        slider.minValue = 0f;
        slider.maxValue = 100f;
        slider.wholeNumbers = true;
        slider.value = 80f;

        // Background track
        GameObject bgGo = CreateUIObject("Background", sliderGo.transform);
        RectTransform bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.15f);
        bgRt.anchorMax = new Vector2(1f, 0.85f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bgImg = bgGo.AddComponent<Image>();
        bgImg.sprite = trackSprite;
        bgImg.type = Image.Type.Sliced;
        bgImg.pixelsPerUnitMultiplier = 0.35f;
        bgImg.color = Color.white;

        // Fill Area
        GameObject fillAreaGo = CreateUIObject("Fill Area", sliderGo.transform);
        RectTransform fillAreaRt = fillAreaGo.GetComponent<RectTransform>();
        fillAreaRt.anchorMin = new Vector2(0f, 0.22f);
        fillAreaRt.anchorMax = new Vector2(1f, 0.78f);
        fillAreaRt.offsetMin = new Vector2(8f, 0f);
        fillAreaRt.offsetMax = new Vector2(-8f, 0f);

        GameObject fillGo = CreateUIObject("Fill", fillAreaGo.transform);
        RectTransform fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        fillImage = fillGo.AddComponent<Image>();
        fillImage.sprite = fillSprite;
        fillImage.type = Image.Type.Sliced;
        fillImage.pixelsPerUnitMultiplier = 0.35f;
        fillImage.color = fillColor;

        // Handle Slide Area
        GameObject handleAreaGo = CreateUIObject("Handle Slide Area", sliderGo.transform);
        RectTransform handleAreaRt = handleAreaGo.GetComponent<RectTransform>();
        handleAreaRt.anchorMin = Vector2.zero;
        handleAreaRt.anchorMax = Vector2.one;
        handleAreaRt.offsetMin = new Vector2(12f, 0f);
        handleAreaRt.offsetMax = new Vector2(-12f, 0f);

        GameObject handleGo = CreateUIObject("Handle", handleAreaGo.transform);
        RectTransform handleRt = handleGo.GetComponent<RectTransform>();
        handleRt.sizeDelta = new Vector2(26f, 40f);
        Image handleImg = handleGo.AddComponent<Image>();
        handleImg.sprite = handleSprite;
        handleImg.type = Image.Type.Simple;
        handleImg.preserveAspect = true;
        handleImg.color = Color.white;

        slider.fillRect = fillRt;
        slider.handleRect = handleRt;
        slider.targetGraphic = handleImg;
        slider.direction = Slider.Direction.LeftToRight;

        ColorBlock sliderColors = slider.colors;
        sliderColors.normalColor = new Color(1f, 0.90f, 0.45f, 1f);      // Starlight Yellow
        sliderColors.highlightedColor = new Color(0.95f, 0.42f, 0.85f, 1f); // Neon Pink hover
        sliderColors.selectedColor = new Color(0.95f, 0.42f, 0.85f, 1f);
        sliderColors.pressedColor = Color.white;
        sliderColors.fadeDuration = 0.06f;
        slider.colors = sliderColors;

        // Mute Button
        string muteBtnName = rowName.StartsWith("Music") ? "Btn_MusicMute" : "Btn_SfxMute";
        GameObject muteGo = CreateUIObject(muteBtnName, controlRow.transform);
        RectTransform muteRt = muteGo.GetComponent<RectTransform>();
        muteRt.sizeDelta = new Vector2(118f, 44f);
        AddLayoutElement(muteGo, preferredWidth: 118f, preferredHeight: 44f);

        muteImage = muteGo.AddComponent<Image>();
        muteImage.sprite = buttonSprite;
        muteImage.type = Image.Type.Sliced;
        muteImage.pixelsPerUnitMultiplier = 0.3f;
        muteImage.color = new Color(0.24f, 0.72f, 0.56f, 1f);

        muteButton = muteGo.AddComponent<Button>();
        muteButton.targetGraphic = muteImage;
        ColorBlock muteColors = muteButton.colors;
        muteColors.normalColor = Color.white;
        muteColors.highlightedColor = new Color(1f, 0.82f, 0.95f, 1f);
        muteColors.selectedColor = new Color(1f, 0.82f, 0.95f, 1f);
        muteColors.pressedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        muteColors.fadeDuration = 0.08f;
        muteButton.colors = muteColors;

        muteGo.AddComponent<PixelButtonFeedback>();

        muteLabel = CreateTMP("Label_Mute", muteGo.transform, "ON", font, 16f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold);
        StretchFull(muteLabel.rectTransform);
    }

    // -------------------------------------------------------------------------
    // 5. Player Scene Setup (MusicManager + PlayerController + AudioSettingsManager)
    // -------------------------------------------------------------------------
    private static void SetupPlayerScene(AudioMixerGroup musicGroup, AudioMixerGroup sfxGroup, GameObject audioManagerPrefab)
    {
        if (!File.Exists(PlayerScenePath)) return;

        Scene scene = EditorSceneManager.OpenScene(PlayerScenePath, OpenSceneMode.Single);
        AudioMixer mixer = AssetDatabase.LoadAssetAtPath<AudioMixer>(MixerAssetPath);

        // Ensure AudioSettingsManager exists for direct-play testing in Player.unity
        EnsureAudioSettingsManagerInScene(scene, audioManagerPrefab, mixer, musicGroup, sfxGroup);

        // Wire existing MusicManager -> Music group
        MusicManager musicMgr = FindInScene<MusicManager>(scene);
        if (musicMgr != null)
        {
            AudioSource src = musicMgr.GetComponent<AudioSource>();
            if (src != null)
            {
                src.outputAudioMixerGroup = musicGroup;
                EditorUtility.SetDirty(src);
            }

            SerializedObject mmSo = new SerializedObject(musicMgr);
            mmSo.FindProperty("musicMixerGroup").objectReferenceValue = musicGroup;
            mmSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(musicMgr);
        }

        // Wire existing PlayerController -> SFX group
        PlayerController playerCtrl = FindInScene<PlayerController>(scene);
        if (playerCtrl != null)
        {
            SerializedObject pcSo = new SerializedObject(playerCtrl);
            pcSo.FindProperty("sfxMixerGroup").objectReferenceValue = sfxGroup;
            pcSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(playerCtrl);
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static void EnsureAudioSettingsManagerInScene(
        Scene scene,
        GameObject prefab,
        AudioMixer mixer,
        AudioMixerGroup musicGroup,
        AudioMixerGroup sfxGroup)
    {
        AudioSettingsManager existing = FindInScene<AudioSettingsManager>(scene);
        if (existing == null)
        {
            GameObject instance = prefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)
                : new GameObject("AudioSettingsManager");

            existing = instance.GetComponent<AudioSettingsManager>();
            if (existing == null) existing = instance.AddComponent<AudioSettingsManager>();
        }

        AudioClip hoverClip = AssetDatabase.LoadAssetAtPath<AudioClip>(HoverClipPath);
        AudioClip clickClip = AssetDatabase.LoadAssetAtPath<AudioClip>(ClickClipPath);

        SerializedObject so = new SerializedObject(existing);
        so.FindProperty("audioMixer").objectReferenceValue = mixer;
        so.FindProperty("musicMixerGroup").objectReferenceValue = musicGroup;
        so.FindProperty("sfxMixerGroup").objectReferenceValue = sfxGroup;
        so.FindProperty("defaultHoverClip").objectReferenceValue = hoverClip;
        so.FindProperty("defaultClickClip").objectReferenceValue = clickClip;
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(existing);
    }

    // -------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------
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

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }
        return null;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path)?.Replace("\\", "/");
        string name = Path.GetFileName(path);
        if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }
        AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
