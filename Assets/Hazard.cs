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

        // Putar di posisi kamera supaya volumenya penuh.
        // (Kalau diputar di posisi hazard, suara 3D bisa terdengar sangat pelan di game 2D)
        Vector3 pos = Camera.main != null ? Camera.main.transform.position : transform.position;
        AudioSource.PlayClipAtPoint(hitSfx, pos, volume);
    }
}