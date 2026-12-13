using UnityEngine;

public class Hazard : MonoBehaviour
{
    [Header("Audio")]
    public AudioClip hitSfx;
    [Range(0f, 1f)] public float volume = 1f;

    void OnTriggerEnter2D(Collider2D other)
    {
        var respawn = other.GetComponentInParent<PlayerRespawn>();
        if (respawn == null) return;

        PlaySfx();
        respawn.Die();
    }

    void PlaySfx()
    {
        if (hitSfx == null) return;

        // Route through AudioSettingsManager so hazard SFX obeys the SFX AudioMixer channel.
        if (AudioSettingsManager.Instance != null)
        {
            AudioSettingsManager.Instance.PlaySfx(hitSfx, volume);
            return;
        }

        // Fallback if AudioSettingsManager is not present in the scene.
        Vector3 pos = Camera.main != null ? Camera.main.transform.position : transform.position;
        AudioSource.PlayClipAtPoint(hitSfx, pos, volume);
    }
}