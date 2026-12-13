using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Retro arcade hover and pressed visual + SFX feedback for pixel-art UI buttons
/// inside the Settings Menu (e.g., Mute toggles and Back button).
/// </summary>
[RequireComponent(typeof(Selectable))]
public class PixelButtonFeedback : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    IPointerDownHandler,
    IPointerUpHandler,
    IPointerClickHandler,
    ISelectHandler,
    IDeselectHandler,
    ISubmitHandler
{
    [Header("Scale Feedback")]
    [SerializeField] private float hoverScale = 1.06f;
    [SerializeField] private float pressedScale = 0.95f;
    [SerializeField] private float animSpeed = 16f;

    [Header("SFX (Routed via SFX Mixer Group)")]
    [SerializeField] private AudioClip hoverClip;
    [SerializeField] private AudioClip clickClip;
    [SerializeField] private bool playHoverSfx = true;
    [SerializeField] private bool playClickSfx = true;

    private RectTransform rectTransform;
    private Vector3 baseScale = Vector3.one;
    private Vector3 targetScale = Vector3.one;
    private bool isHovered;
    private bool isPressed;
    private bool initialized;

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();
        if (rectTransform != null)
        {
            baseScale = rectTransform.localScale;
            targetScale = baseScale;
        }
        initialized = true;
    }

    private void OnEnable()
    {
        ResetVisualState();
    }

    private void OnDisable()
    {
        ResetVisualState();
    }

    private void Update()
    {
        if (rectTransform == null) return;
        float dt = Mathf.Clamp01(Time.unscaledDeltaTime * animSpeed);
        rectTransform.localScale = Vector3.Lerp(rectTransform.localScale, targetScale, dt);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        UpdateTargetScale();
        PlayHoverAudio();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        isPressed = false;
        UpdateTargetScale();
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        isPressed = true;
        UpdateTargetScale();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        isPressed = false;
        UpdateTargetScale();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        PlayClickAudio();
    }

    public void OnSelect(BaseEventData eventData)
    {
        isHovered = true;
        UpdateTargetScale();
        PlayHoverAudio();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        isHovered = false;
        isPressed = false;
        UpdateTargetScale();
    }

    public void OnSubmit(BaseEventData eventData)
    {
        PlayClickAudio();
    }

    private void UpdateTargetScale()
    {
        if (isPressed)
        {
            targetScale = baseScale * pressedScale;
        }
        else if (isHovered)
        {
            targetScale = baseScale * hoverScale;
        }
        else
        {
            targetScale = baseScale;
        }
    }

    private void ResetVisualState()
    {
        isHovered = false;
        isPressed = false;
        targetScale = baseScale;
        if (initialized && rectTransform != null)
        {
            rectTransform.localScale = baseScale;
        }
    }

    private void PlayHoverAudio()
    {
        if (!playHoverSfx || AudioSettingsManager.Instance == null) return;
        if (hoverClip != null)
        {
            AudioSettingsManager.Instance.PlayUiSfx(hoverClip, 0.7f);
        }
        else
        {
            AudioSettingsManager.Instance.PlayDefaultHoverSfx();
        }
    }

    private void PlayClickAudio()
    {
        if (!playClickSfx || AudioSettingsManager.Instance == null) return;
        if (clickClip != null)
        {
            AudioSettingsManager.Instance.PlayUiSfx(clickClip, 0.85f);
        }
        else
        {
            AudioSettingsManager.Instance.PlayDefaultClickSfx();
        }
    }
}
