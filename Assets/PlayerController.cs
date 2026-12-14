using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerController : MonoBehaviour
{

    public static event System.Action<Vector2> OnSpaceFlip;
    float lastBeamTime;

    [Header("Movement")]
    public float walkSpeed = 3f;
    public float runSpeed = 6f;

    [Header("Gravity Flip")]
    public bool onlyFlipWhenGrounded = true;

    [Header("Audio")]
    public AudioClip flipSfx;                 // file suara angin
    [Range(0f, 1f)] public float flipVolume = 0.8f;
    public Vector2 pitchRange = new Vector2(0.95f, 1.05f);
    [SerializeField] private AudioMixerGroup sfxMixerGroup;

    [Header("Ground Check")]
    public Transform groundCheck;
    public float groundRadius = 0.15f;
    public LayerMask groundLayer;

    [Header("Manual Reset")]
    public float resetHoldTime = 1.5f;

    PlayerRespawn respawn;
    float resetHeld;
    bool resetDone;
    AudioSource audioSource;
    Rigidbody2D rb;
    Animator anim;
    SpriteRenderer sr;

    float moveInput;
    bool running;
    bool flipPressed;
    bool isGrounded;

    float baseGravity;
    float gravityDir = 1f;   // 1 = normal, -1 = flipped

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        anim = GetComponent<Animator>();
        sr = GetComponent<SpriteRenderer>();
        baseGravity = rb.gravityScale;
        respawn = GetComponent<PlayerRespawn>();

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        AssignSfxMixerGroup();
    }

    void Start()
    {
        AssignSfxMixerGroup();
    }

    void AssignSfxMixerGroup()
    {
        if (audioSource == null || audioSource.outputAudioMixerGroup != null) return;

        if (sfxMixerGroup != null)
        {
            audioSource.outputAudioMixerGroup = sfxMixerGroup;
        }
        else if (AudioSettingsManager.Instance != null && AudioSettingsManager.Instance.SfxMixerGroup != null)
        {
            audioSource.outputAudioMixerGroup = AudioSettingsManager.Instance.SfxMixerGroup;
        }
    }

    void Update()
    {
        if (PauseMenuController.ShouldBlockGameplayInput)
        {
            moveInput = 0f;
            flipPressed = false;
            return;
        }

        var kb = Keyboard.current;
        if (kb == null) return;

        // Hold R to reset the level
        if (kb.rKey.isPressed)
        {
            resetHeld += Time.deltaTime;
            if (!resetDone && resetHeld >= resetHoldTime)
            {
                resetDone = true;   // only fires once per hold
                respawn.Die();
            }
        }
        else
        {
            resetHeld = 0f;
            resetDone = false;
        }
        moveInput = 0f;
        if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) moveInput -= 1f;
        if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) moveInput += 1f;

        running = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;

        if (kb.spaceKey.wasPressedThisFrame) flipPressed = true;

        // Face movement direction
        if (moveInput != 0f) sr.flipX = moveInput < 0f;

        anim.SetFloat("Speed", Mathf.Abs(rb.linearVelocity.x));

        Debug.Log($"running={running}, speed={Mathf.Abs(rb.linearVelocity.x)}");
    }

    void FixedUpdate()
    {
        isGrounded = Physics2D.OverlapCircle(groundCheck.position, groundRadius, groundLayer);

        float speed = running ? runSpeed : walkSpeed;
        rb.linearVelocity = new Vector2(moveInput * speed, rb.linearVelocity.y);

        if (flipPressed && (isGrounded || !onlyFlipWhenGrounded))
        {
            FlipGravity();
            PlayFlipSfx();                         // <-- tambahan
            OnSpaceFlip?.Invoke(transform.position);
        }

        flipPressed = false;   // <-- this was missing
    }

    public void BeamFlip()
    {
        if (Time.time - lastBeamTime < 0.3f) return;   // stops double triggers
        lastBeamTime = Time.time;
        FlipGravity();
    }

    void FlipGravity()
    {
        gravityDir *= -1f;
        rb.gravityScale = baseGravity * gravityDir;

        // Mirror the whole player vertically (sprite, collider and GroundCheck together)
        Vector3 s = transform.localScale;
        s.y = Mathf.Abs(s.y) * gravityDir;
        transform.localScale = s;

        // Clear leftover vertical speed so the flip feels snappy
        rb.linearVelocity = new Vector2(rb.linearVelocity.x, 0f);
    }

    void OnDrawGizmosSelected()
    {
        if (groundCheck == null) return;
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(groundCheck.position, groundRadius);
    }

    public void ResetGravity()
    {
        gravityDir = 1f;
        rb.gravityScale = baseGravity;
        flipPressed = false;

        Vector3 s = transform.localScale;
        s.y = Mathf.Abs(s.y);
        transform.localScale = s;
    }
    void PlayFlipSfx()
    {
        if (flipSfx == null) return;
        audioSource.pitch = Random.Range(pitchRange.x, pitchRange.y);
        audioSource.PlayOneShot(flipSfx, flipVolume);
    }
}