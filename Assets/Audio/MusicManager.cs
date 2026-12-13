using UnityEngine;
using UnityEngine.Audio;

[RequireComponent(typeof(AudioSource))]
public class MusicManager : MonoBehaviour
{
  public static MusicManager Instance { get; private set; }

  [Header("Music")]
  public AudioClip backsound;
  [Range(0f, 1f)] public float volume = 0.4f;

  [Header("Audio Mixer")]
  [SerializeField] private AudioMixerGroup musicMixerGroup;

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
    AssignMixerGroup();
    source.clip = backsound;
    source.loop = true;
    source.playOnAwake = false;
    source.volume = volume;
    source.Play();
  }

  void Start()
  {
    AssignMixerGroup();
  }

  void AssignMixerGroup()
  {
    if (source == null || source.outputAudioMixerGroup != null) return;

    if (musicMixerGroup != null)
    {
      source.outputAudioMixerGroup = musicMixerGroup;
    }
    else if (AudioSettingsManager.Instance != null && AudioSettingsManager.Instance.MusicMixerGroup != null)
    {
      source.outputAudioMixerGroup = AudioSettingsManager.Instance.MusicMixerGroup;
    }
  }

  public void SetVolume(float v)
  {
    volume = Mathf.Clamp01(v);
    source.volume = volume;
  }

  public void Pause() => source.Pause();
  public void Resume() => source.UnPause();
}