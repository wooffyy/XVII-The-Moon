using System;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

/// <summary>
/// Persistent manager that loads, saves, and applies independent Music and SFX
/// AudioMixer volumes across all scenes, and provides SFX-routed 2D audio playback.
/// </summary>
public class AudioSettingsManager : MonoBehaviour
{
    public static AudioSettingsManager Instance { get; private set; }

    public const string MusicVolumeParam = "MusicVolume";
    public const string SfxVolumeParam = "SFXVolume";

    public const string MusicVolumePrefKey = "XVII_Settings_MusicVolume";
    public const string SfxVolumePrefKey = "XVII_Settings_SFXVolume";
    public const string MusicMutedPrefKey = "XVII_Settings_MusicMuted";
    public const string SfxMutedPrefKey = "XVII_Settings_SFXMuted";

    public const float DefaultMusicVolume = 0.8f;
    public const float DefaultSfxVolume = 0.8f;
    public const float MinDecibels = -80f;

    [Header("Audio Mixer")]
    [SerializeField] private AudioMixer audioMixer;
    [SerializeField] private AudioMixerGroup musicMixerGroup;
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Header("Default UI SFX (Optional)")]
    [SerializeField] private AudioClip defaultHoverClip;
    [SerializeField] private AudioClip defaultClickClip;

    private AudioSource uiSfxSource;
    private AudioSource gameplaySfxSource;

    public AudioMixer AudioMixer => audioMixer;
    public AudioMixerGroup MusicMixerGroup => musicMixerGroup;
    public AudioMixerGroup SfxMixerGroup => sfxMixerGroup;
    public AudioClip DefaultHoverClip => defaultHoverClip;
    public AudioClip DefaultClickClip => defaultClickClip;

    /// <summary>Normalized music volume in [0, 1].</summary>
    public float MusicVolume { get; private set; } = DefaultMusicVolume;

    /// <summary>Normalized SFX volume in [0, 1].</summary>
    public float SfxVolume { get; private set; } = DefaultSfxVolume;

    public bool IsMusicMuted { get; private set; }
    public bool IsSfxMuted { get; private set; }

    public int MusicPercent => Mathf.RoundToInt(MusicVolume * 100f);
    public int SfxPercent => Mathf.RoundToInt(SfxVolume * 100f);

    public event Action OnSettingsChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        ResolveMixerGroupsIfMissing();
        EnsureInternalAudioSources();
        LoadSettings();
        ApplyAllToMixer();
    }

    private void OnEnable()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }
    }

    private void Start()
    {
        // Re-apply in Start to ensure AudioMixer initialization in frame 0 does not override SetFloat.
        ApplyAllToMixer();
    }

    private void OnDisable()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyAllToMixer();
    }

    private void ResolveMixerGroupsIfMissing()
    {
        if (audioMixer == null) return;

        if (musicMixerGroup == null)
        {
            AudioMixerGroup[] groups = audioMixer.FindMatchingGroups("Music");
            if (groups != null && groups.Length > 0)
            {
                musicMixerGroup = groups[0];
            }
        }

        if (sfxMixerGroup == null)
        {
            AudioMixerGroup[] groups = audioMixer.FindMatchingGroups("SFX");
            if (groups != null && groups.Length > 0)
            {
                sfxMixerGroup = groups[0];
            }
        }
    }

    private void EnsureInternalAudioSources()
    {
        AudioSource[] existing = GetComponents<AudioSource>();
        uiSfxSource = existing.Length > 0 ? existing[0] : gameObject.AddComponent<AudioSource>();
        gameplaySfxSource = existing.Length > 1 ? existing[1] : gameObject.AddComponent<AudioSource>();

        ConfigureSfxSource(uiSfxSource);
        ConfigureSfxSource(gameplaySfxSource);
    }

    private void ConfigureSfxSource(AudioSource src)
    {
        src.playOnAwake = false;
        src.loop = false;
        src.spatialBlend = 0f;
        src.volume = 1f;
        if (sfxMixerGroup != null)
        {
            src.outputAudioMixerGroup = sfxMixerGroup;
        }
    }

    public void LoadSettings()
    {
        MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicVolumePrefKey, DefaultMusicVolume));
        SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxVolumePrefKey, DefaultSfxVolume));
        IsMusicMuted = PlayerPrefs.GetInt(MusicMutedPrefKey, 0) == 1;
        IsSfxMuted = PlayerPrefs.GetInt(SfxMutedPrefKey, 0) == 1;
    }

    public void SetMusicPercent(float percent0To100, bool save = true)
    {
        SetMusicVolume(Mathf.Clamp(percent0To100, 0f, 100f) / 100f, save);
    }

    public void SetSfxPercent(float percent0To100, bool save = true)
    {
        SetSfxVolume(Mathf.Clamp(percent0To100, 0f, 100f) / 100f, save);
    }

    public void SetMusicVolume(float normalized01, bool save = true)
    {
        MusicVolume = Mathf.Clamp01(normalized01);
        if (MusicVolume > 0f && IsMusicMuted)
        {
            IsMusicMuted = false;
        }

        ApplyMusicToMixer();

        if (save)
        {
            SaveSettings();
        }

        OnSettingsChanged?.Invoke();
    }

    public void SetSfxVolume(float normalized01, bool save = true)
    {
        SfxVolume = Mathf.Clamp01(normalized01);
        if (SfxVolume > 0f && IsSfxMuted)
        {
            IsSfxMuted = false;
        }

        ApplySfxToMixer();

        if (save)
        {
            SaveSettings();
        }

        OnSettingsChanged?.Invoke();
    }

    public void SetMusicMuted(bool muted, bool save = true)
    {
        IsMusicMuted = muted;
        ApplyMusicToMixer();

        if (save)
        {
            SaveSettings();
        }

        OnSettingsChanged?.Invoke();
    }

    public void SetSfxMuted(bool muted, bool save = true)
    {
        IsSfxMuted = muted;
        ApplySfxToMixer();

        if (save)
        {
            SaveSettings();
        }

        OnSettingsChanged?.Invoke();
    }

    public void ToggleMusicMute()
    {
        SetMusicMuted(!IsMusicMuted);
    }

    public void ToggleSfxMute()
    {
        SetSfxMuted(!IsSfxMuted);
    }

    public void SaveSettings()
    {
        PlayerPrefs.SetFloat(MusicVolumePrefKey, MusicVolume);
        PlayerPrefs.SetFloat(SfxVolumePrefKey, SfxVolume);
        PlayerPrefs.SetInt(MusicMutedPrefKey, IsMusicMuted ? 1 : 0);
        PlayerPrefs.SetInt(SfxMutedPrefKey, IsSfxMuted ? 1 : 0);
        PlayerPrefs.Save();
    }

    public void ApplyAllToMixer()
    {
        ApplyMusicToMixer();
        ApplySfxToMixer();
    }

    private void ApplyMusicToMixer()
    {
        if (audioMixer == null) return;
        float effective = IsMusicMuted ? 0f : MusicVolume;
        audioMixer.SetFloat(MusicVolumeParam, NormalizedToDecibels(effective));
    }

    private void ApplySfxToMixer()
    {
        if (audioMixer == null) return;
        float effective = IsSfxMuted ? 0f : SfxVolume;
        audioMixer.SetFloat(SfxVolumeParam, NormalizedToDecibels(effective));
    }

    /// <summary>
    /// Converts linear [0..1] slider volume to AudioMixer decibels [-80..0 dB].
    /// </summary>
    public static float NormalizedToDecibels(float normalized01)
    {
        if (normalized01 <= 0.0001f)
        {
            return MinDecibels;
        }

        return Mathf.Clamp(Mathf.Log10(Mathf.Clamp(normalized01, 0.0001f, 1f)) * 20f, MinDecibels, 0f);
    }

    /// <summary>Plays a 2D gameplay SFX clip routed through the SFX AudioMixer group.</summary>
    public void PlaySfx(AudioClip clip, float volumeScale = 1f, float pitch = 1f)
    {
        if (clip == null) return;
        if (gameplaySfxSource == null) EnsureInternalAudioSources();
        if (sfxMixerGroup != null && gameplaySfxSource.outputAudioMixerGroup == null)
        {
            gameplaySfxSource.outputAudioMixerGroup = sfxMixerGroup;
        }

        gameplaySfxSource.pitch = pitch;
        gameplaySfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
    }

    /// <summary>Plays a 2D UI SFX clip routed through the SFX AudioMixer group.</summary>
    public void PlayUiSfx(AudioClip clip, float volumeScale = 1f)
    {
        if (clip == null) return;
        if (uiSfxSource == null) EnsureInternalAudioSources();
        if (sfxMixerGroup != null && uiSfxSource.outputAudioMixerGroup == null)
        {
            uiSfxSource.outputAudioMixerGroup = sfxMixerGroup;
        }

        uiSfxSource.pitch = 1f;
        uiSfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale));
    }

    public void PlayDefaultHoverSfx()
    {
        PlayUiSfx(defaultHoverClip, 0.7f);
    }

    public void PlayDefaultClickSfx()
    {
        PlayUiSfx(defaultClickClip, 0.85f);
    }
}
