using UnityEngine;

[RequireComponent(typeof(AudioSource))]
public class MusicManager : MonoBehaviour
{
  public static MusicManager Instance { get; private set; }

  [Header("Music")]
  public AudioClip backsound;
  [Range(0f, 1f)] public float volume = 0.4f;

  AudioSource source;

  void Awake()
  {
    // Kalau sudah ada MusicManager lain (misal pindah scene), hancurkan yang baru
    if (Instance != null && Instance != this)
    {
      Destroy(gameObject);
      return;
    }

    Instance = this;
    DontDestroyOnLoad(gameObject);

    source = GetComponent<AudioSource>();
    source.clip = backsound;
    source.loop = true;
    source.playOnAwake = false;
    source.volume = volume;
    source.Play();
  }

  public void SetVolume(float v)
  {
    volume = Mathf.Clamp01(v);
    source.volume = volume;
  }

  public void Pause() => source.Pause();
  public void Resume() => source.UnPause();
}