using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controls the retro pixel-art Settings Menu panel (Music Volume, SFX Volume,
/// optional Mute toggles, percentage readouts, and Back navigation).
/// </summary>
public class SettingsMenuUI : MonoBehaviour
{
    [Header("Music Controls")]
    [SerializeField] private Slider musicSlider;
    [SerializeField] private TextMeshProUGUI musicValueText;
    [SerializeField] private Image musicFillImage;
    [SerializeField] private Button musicMuteButton;
    [SerializeField] private Image musicMuteButtonImage;
    [SerializeField] private TextMeshProUGUI musicMuteLabel;

    [Header("Sound Effects Controls")]
    [SerializeField] private Slider sfxSlider;
    [SerializeField] private TextMeshProUGUI sfxValueText;
    [SerializeField] private Image sfxFillImage;
    [SerializeField] private Button sfxMuteButton;
    [SerializeField] private Image sfxMuteButtonImage;
    [SerializeField] private TextMeshProUGUI sfxMuteLabel;

    [Header("Navigation")]
    [SerializeField] private Button backButton;

    [Header("SFX Slider Preview")]
    [SerializeField] private AudioClip sfxPreviewClip;
    [SerializeField] private float previewCooldown = 0.14f;

    [Header("Retro Theme Colors")]
    [SerializeField] private Color musicActiveColor = new Color(0.85f, 0.36f, 0.95f, 1f); // Purple-Pink
    [SerializeField] private Color sfxActiveColor = new Color(0.26f, 0.91f, 1f, 1f);     // Electric Cyan
    [SerializeField] private Color mutedBarColor = new Color(0.32f, 0.34f, 0.48f, 1f);   // Muted Slate
    [SerializeField] private Color muteBtnOnColor = new Color(0.24f, 0.72f, 0.56f, 1f);  // Arcade Green
    [SerializeField] private Color muteBtnMutedColor = new Color(0.86f, 0.24f, 0.45f, 1f); // Arcade Pink-Red
    [SerializeField] private Color activeValueTextColor = new Color(1f, 0.85f, 0.35f, 1f); // Starlight Yellow
    [SerializeField] private Color mutedValueTextColor = new Color(0.95f, 0.38f, 0.55f, 1f);

    private float lastSfxPreviewTime = -10f;
    private bool runtimeMusicListenerBound;
    private bool runtimeSfxListenerBound;
    private bool runtimeMusicMuteBound;
    private bool runtimeSfxMuteBound;

    private void Awake()
    {
        ConfigureSliderRanges();
        BindFallbackListenersIfNeeded();
    }

    private void OnEnable()
    {
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.OnSettingsChanged += RefreshUI;
        }

        RefreshUI();
    }

    private void OnDisable()
    {
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.OnSettingsChanged -= RefreshUI;
        }
    }

    private void ConfigureSliderRanges()
    {
        if (musicSlider != null)
        {
            musicSlider.minValue = 0f;
            musicSlider.maxValue = 100f;
            musicSlider.wholeNumbers = true;
        }

        if (sfxSlider != null)
        {
            sfxSlider.minValue = 0f;
            sfxSlider.maxValue = 100f;
            sfxSlider.wholeNumbers = true;
        }
    }

    /// <summary>
    /// Only registers runtime listeners when no persistent Inspector listener is configured,
    /// avoiding duplicate callbacks while keeping manual setup resilient.
    /// </summary>
    private void BindFallbackListenersIfNeeded()
    {
        if (musicSlider != null && musicSlider.onValueChanged.GetPersistentEventCount() == 0 && !runtimeMusicListenerBound)
        {
            musicSlider.onValueChanged.AddListener(OnMusicSliderChanged);
            runtimeMusicListenerBound = true;
        }

        if (sfxSlider != null && sfxSlider.onValueChanged.GetPersistentEventCount() == 0 && !runtimeSfxListenerBound)
        {
            sfxSlider.onValueChanged.AddListener(OnSfxSliderChanged);
            runtimeSfxListenerBound = true;
        }

        if (musicMuteButton != null && musicMuteButton.onClick.GetPersistentEventCount() == 0 && !runtimeMusicMuteBound)
        {
            musicMuteButton.onClick.AddListener(ToggleMusicMute);
            runtimeMusicMuteBound = true;
        }

        if (sfxMuteButton != null && sfxMuteButton.onClick.GetPersistentEventCount() == 0 && !runtimeSfxMuteBound)
        {
            sfxMuteButton.onClick.AddListener(ToggleSfxMute);
            runtimeSfxMuteBound = true;
        }
    }

    public GameObject GetInitialFocusObject()
    {
        if (musicSlider != null) return musicSlider.gameObject;
        if (backButton != null) return backButton.gameObject;
        return gameObject;
    }

    public void RefreshUI()
    {
        float musicVol = AudioSettingsManager.DefaultMusicVolume;
        float sfxVol = AudioSettingsManager.DefaultSfxVolume;
        bool musicMuted = false;
        bool sfxMuted = false;

        if (AudioSettingsManager.Instance != null)
        {
            musicVol = AudioSettingsManager.Instance.MusicVolume;
            sfxVol = AudioSettingsManager.Instance.SfxVolume;
            musicMuted = AudioSettingsManager.Instance.IsMusicMuted;
            sfxMuted = AudioSettingsManager.Instance.IsSfxMuted;
        }
        else
        {
            musicVol = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioSettingsManager.MusicVolumePrefKey, AudioSettingsManager.DefaultMusicVolume));
            sfxVol = Mathf.Clamp01(PlayerPrefs.GetFloat(AudioSettingsManager.SfxVolumePrefKey, AudioSettingsManager.DefaultSfxVolume));
            musicMuted = PlayerPrefs.GetInt(AudioSettingsManager.MusicMutedPrefKey, 0) == 1;
            sfxMuted = PlayerPrefs.GetInt(AudioSettingsManager.SfxMutedPrefKey, 0) == 1;
        }

        int musicPercent = Mathf.RoundToInt(musicVol * 100f);
        int sfxPercent = Mathf.RoundToInt(sfxVol * 100f);

        if (musicSlider != null)
        {
            musicSlider.SetValueWithoutNotify(musicPercent);
        }

        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(sfxPercent);
        }

        UpdateMusicVisuals(musicPercent, musicMuted);
        UpdateSfxVisuals(sfxPercent, sfxMuted);
    }

    public void OnMusicSliderChanged(float value)
    {
        int percent = Mathf.RoundToInt(Mathf.Clamp(value, 0f, 100f));

        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.SetMusicPercent(percent, save: true);
        }
        else
        {
            PlayerPrefs.SetFloat(AudioSettingsManager.MusicVolumePrefKey, percent / 100f);
            PlayerPrefs.Save();
            UpdateMusicVisuals(percent, false);
        }
    }

    public void OnSfxSliderChanged(float value)
    {
        int percent = Mathf.RoundToInt(Mathf.Clamp(value, 0f, 100f));

        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.SetSfxPercent(percent, save: true);
            PlayThrottledSfxPreview(percent);
        }
        else
        {
            PlayerPrefs.SetFloat(AudioSettingsManager.SfxVolumePrefKey, percent / 100f);
            PlayerPrefs.Save();
            UpdateSfxVisuals(percent, false);
        }
    }

    public void ToggleMusicMute()
    {
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.ToggleMusicMute();
        }
    }

    public void ToggleSfxMute()
    {
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.ToggleSfxMute();
        }
    }

    private void UpdateMusicVisuals(int percent, bool muted)
    {
        bool effectivelyMuted = muted || percent <= 0;

        if (musicValueText != null)
        {
            musicValueText.text = muted ? "MUTE" : $"{percent}%";
            musicValueText.color = effectivelyMuted ? mutedValueTextColor : activeValueTextColor;
        }

        if (musicFillImage != null)
        {
            musicFillImage.color = effectivelyMuted ? mutedBarColor : musicActiveColor;
        }

        if (musicMuteLabel != null)
        {
            musicMuteLabel.text = muted ? "OFF" : "ON";
        }

        if (musicMuteButtonImage != null)
        {
            musicMuteButtonImage.color = muted ? muteBtnMutedColor : muteBtnOnColor;
        }
    }

    private void UpdateSfxVisuals(int percent, bool muted)
    {
        bool effectivelyMuted = muted || percent <= 0;

        if (sfxValueText != null)
        {
            sfxValueText.text = muted ? "MUTE" : $"{percent}%";
            sfxValueText.color = effectivelyMuted ? mutedValueTextColor : activeValueTextColor;
        }

        if (sfxFillImage != null)
        {
            sfxFillImage.color = effectivelyMuted ? mutedBarColor : sfxActiveColor;
        }

        if (sfxMuteLabel != null)
        {
            sfxMuteLabel.text = muted ? "OFF" : "ON";
        }

        if (sfxMuteButtonImage != null)
        {
            sfxMuteButtonImage.color = muted ? muteBtnMutedColor : muteBtnOnColor;
        }
    }

    private void PlayThrottledSfxPreview(int percent)
    {
        if (percent <= 0 || AudioSettingsManager.Instance == null || AudioSettingsManager.Instance.IsSfxMuted)
            return;

        if (Time.unscaledTime - lastSfxPreviewTime < previewCooldown)
            return;

        lastSfxPreviewTime = Time.unscaledTime;

        AudioClip clip = sfxPreviewClip != null ? sfxPreviewClip : AudioSettingsManager.Instance.DefaultHoverClip;
        if (clip != null)
        {
            AudioSettingsManager.Instance.PlayUiSfx(clip, 0.75f);
        }
    }
}
