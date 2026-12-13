using System.Collections;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

/// <summary>
/// Plays the opening cinematic video fullscreen via VideoPlayer + RenderTexture + RawImage,
/// routes video audio through the existing Music AudioMixer channel without duplicating audio,
/// provides a Skip button (and optional keyboard skip), handles prepare/playback errors,
/// prevents duplicate scene loads, and prevents unintended replays within the same playthrough.
/// </summary>
[RequireComponent(typeof(VideoPlayer))]
[RequireComponent(typeof(AudioSource))]
public class OpeningCutsceneController : MonoBehaviour
{
    private static bool cutscenePlayedThisRun;

    [Header("Video & Display")]
    [SerializeField] private VideoPlayer videoPlayer;
    [SerializeField] private VideoClip cutsceneClip;
    [SerializeField] private RenderTexture targetRenderTexture;
    [SerializeField] private RawImage videoDisplay;

    [Header("Audio")]
    [SerializeField] private AudioSource cutsceneAudioSource;
    [SerializeField] private AudioMixerGroup musicMixerGroup;

    [Header("Skip UI")]
    [SerializeField] private Button skipButton;
    [SerializeField] private bool allowKeyboardSkip = true;
    [SerializeField] private float skipKeyGracePeriod = 0.35f;

    [Header("Scene Transition")]
    [SerializeField] private string gameplaySceneName = "Player";
    [SerializeField] private float prepareTimeoutSeconds = 8f;

    private bool isTransitioning;
    private bool isPrepared;
    private bool pausedExistingMusicManager;
    private float sceneStartUnscaledTime;
    private Coroutine prepareTimeoutRoutine;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        cutscenePlayedThisRun = false;
    }

    /// <summary>
    /// Called by MainMenu.PlayGame() when the player explicitly starts a new game from the Main Menu.
    /// </summary>
    public static void RequestCutsceneForNewGame()
    {
        cutscenePlayedThisRun = false;
    }

    private void Awake()
    {
        if (videoPlayer == null) videoPlayer = GetComponent<VideoPlayer>();
        if (cutsceneAudioSource == null) cutsceneAudioSource = GetComponent<AudioSource>();

        sceneStartUnscaledTime = Time.unscaledTime;

        // Clear RenderTexture to black before the first frame so no stale video frame flashes.
        ClearRenderTexture();

        if (videoDisplay != null)
        {
            if (targetRenderTexture != null)
            {
                videoDisplay.texture = targetRenderTexture;
            }
            videoDisplay.color = Color.black;
        }

        // Bind fallback Skip button listener only if no persistent Inspector listener exists.
        if (skipButton != null && skipButton.onClick.GetPersistentEventCount() == 0)
        {
            skipButton.onClick.AddListener(SkipCutscene);
        }
    }

    private void Start()
    {
        // Prevent unintended repeat playback if this scene is somehow reloaded mid-run
        // without returning to the Main Menu and clicking Start.
        if (cutscenePlayedThisRun)
        {
            TransitionToGameplay();
            return;
        }

        // Ensure timeScale is normal if returning from a paused state.
        if (Time.timeScale == 0f)
        {
            Time.timeScale = 1f;
        }

        // Pause persistent gameplay BGM if the player returned from gameplay to Main Menu -> Start.
        if (MusicManager.Instance != null)
        {
            MusicManager.Instance.Pause();
            pausedExistingMusicManager = true;
        }

        PrepareAndPlayCutscene();
    }

    private void Update()
    {
        if (isTransitioning || !allowKeyboardSkip) return;
        if (Time.unscaledTime - sceneStartUnscaledTime < skipKeyGracePeriod) return;

        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame))
        {
            SkipCutscene();
        }
    }

    private void OnDestroy()
    {
        UnsubscribeVideoEvents();
    }

    private void PrepareAndPlayCutscene()
    {
        if (videoPlayer == null)
        {
            Debug.LogError("[OpeningCutscene] Missing VideoPlayer component. Skipping directly to gameplay.");
            TransitionToGameplay();
            return;
        }

        if (cutsceneClip != null)
        {
            videoPlayer.clip = cutsceneClip;
        }

        if (videoPlayer.source == VideoSource.VideoClip && videoPlayer.clip == null)
        {
            Debug.LogError("[OpeningCutscene] No VideoClip assigned (expected Assets/Videos/OpeningCutscene.mp4). Skipping directly to gameplay.");
            TransitionToGameplay();
            return;
        }

        // Configure RenderTexture output
        videoPlayer.playOnAwake = false;
        videoPlayer.isLooping = false;
        videoPlayer.waitForFirstFrame = true;
        videoPlayer.skipOnDrop = true;
        videoPlayer.renderMode = VideoRenderMode.RenderTexture;

        if (targetRenderTexture != null)
        {
            videoPlayer.targetTexture = targetRenderTexture;
        }

        // Configure audio BEFORE Prepare() so Unity binds the video audio track reliably on all platforms.
        ConfigureCutsceneAudio();

        SubscribeVideoEvents();

        prepareTimeoutRoutine = StartCoroutine(PrepareTimeoutWatchdog());
        videoPlayer.Prepare();
    }

    private void ConfigureCutsceneAudio()
    {
        if (cutsceneAudioSource == null) return;

        cutsceneAudioSource.playOnAwake = false;
        cutsceneAudioSource.loop = false;
        cutsceneAudioSource.spatialBlend = 0f;
        cutsceneAudioSource.volume = 1f;

        if (cutsceneAudioSource.outputAudioMixerGroup == null)
        {
            if (musicMixerGroup != null)
            {
                cutsceneAudioSource.outputAudioMixerGroup = musicMixerGroup;
            }
            else if (AudioSettingsManager.Instance != null && AudioSettingsManager.Instance.MusicMixerGroup != null)
            {
                cutsceneAudioSource.outputAudioMixerGroup = AudioSettingsManager.Instance.MusicMixerGroup;
            }
        }

        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.ApplyAllToMixer();
        }

        ushort audioTracks = videoPlayer.clip != null ? videoPlayer.clip.audioTrackCount : (ushort)1;
        if (audioTracks > 0)
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
            videoPlayer.controlledAudioTrackCount = 1;
            videoPlayer.EnableAudioTrack(0, true);
            videoPlayer.SetTargetAudioSource(0, cutsceneAudioSource);
        }
        else
        {
            videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
        }
    }

    private void SubscribeVideoEvents()
    {
        UnsubscribeVideoEvents();
        if (videoPlayer == null) return;

        videoPlayer.prepareCompleted += OnVideoPrepared;
        videoPlayer.loopPointReached += OnVideoCompleted;
        videoPlayer.errorReceived += OnVideoError;
    }

    private void UnsubscribeVideoEvents()
    {
        if (videoPlayer == null) return;

        videoPlayer.prepareCompleted -= OnVideoPrepared;
        videoPlayer.loopPointReached -= OnVideoCompleted;
        videoPlayer.errorReceived -= OnVideoError;
    }

    private void OnVideoPrepared(VideoPlayer source)
    {
        if (isTransitioning) return;

        isPrepared = true;
        if (prepareTimeoutRoutine != null)
        {
            StopCoroutine(prepareTimeoutRoutine);
            prepareTimeoutRoutine = null;
        }

        if (videoDisplay != null)
        {
            videoDisplay.color = Color.white;
        }

        source.Play();
    }

    private void OnVideoCompleted(VideoPlayer source)
    {
        TransitionToGameplay();
    }

    private void OnVideoError(VideoPlayer source, string message)
    {
        Debug.LogError($"[OpeningCutscene] VideoPlayer error: {message}. Transitioning to '{gameplaySceneName}'.");
        TransitionToGameplay();
    }

    private IEnumerator PrepareTimeoutWatchdog()
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(1f, prepareTimeoutSeconds));

        if (!isPrepared && !isTransitioning)
        {
            Debug.LogWarning($"[OpeningCutscene] Video preparation timed out after {prepareTimeoutSeconds:0.0}s. Transitioning to '{gameplaySceneName}'.");
            TransitionToGameplay();
        }
    }

    /// <summary>
    /// Connected to the top-right SKIP button (and Escape/Space/Enter keys).
    /// </summary>
    public void SkipCutscene()
    {
        if (isTransitioning) return;
        TransitionToGameplay();
    }

    private void TransitionToGameplay()
    {
        if (isTransitioning) return;
        isTransitioning = true;
        cutscenePlayedThisRun = true;

        if (prepareTimeoutRoutine != null)
        {
            StopCoroutine(prepareTimeoutRoutine);
            prepareTimeoutRoutine = null;
        }

        if (skipButton != null)
        {
            skipButton.interactable = false;
        }

        UnsubscribeVideoEvents();

        if (videoPlayer != null && videoPlayer.isPlaying)
        {
            videoPlayer.Stop();
        }

        if (cutsceneAudioSource != null && cutsceneAudioSource.isPlaying)
        {
            cutsceneAudioSource.Stop();
        }

        if (pausedExistingMusicManager && MusicManager.Instance != null)
        {
            MusicManager.Instance.Resume();
        }

        if (string.IsNullOrEmpty(gameplaySceneName))
        {
            Debug.LogError("[OpeningCutscene] gameplaySceneName is empty. Cannot load Level 1 scene.");
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(gameplaySceneName))
        {
            Debug.LogError($"[OpeningCutscene] Scene '{gameplaySceneName}' is not in Build Settings! Add Assets/Scenes/Player.unity to Build Settings.");
            return;
        }

        SceneManager.LoadSceneAsync(gameplaySceneName);
    }

    private void ClearRenderTexture()
    {
        if (targetRenderTexture == null) return;

        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = targetRenderTexture;
        GL.Clear(true, true, Color.black);
        RenderTexture.active = previous;
    }
}
