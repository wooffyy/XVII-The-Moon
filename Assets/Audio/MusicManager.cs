using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.SceneManagement;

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

  void OnEnable()
  {
    if (Instance == this)
    {
      SceneManager.sceneLoaded += HandleSceneLoaded;
    }
  }

  void OnDisable()
  {
    if (Instance == this)
    {
      SceneManager.sceneLoaded -= HandleSceneLoaded;
    }
  }

  void Start()
  {
    AssignMixerGroup();
  }

  void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
  {
    if (source == null) return;

    // Pause gameplay BGM on Main Menu / Cutscene to prevent overlapping with video audio;
    // resume automatically when returning to gameplay (Player).
    if (scene.name == "Main Menu" || scene.name == "OpeningCutscene")
    {
      source.Pause();
    }
    else if (!source.isPlaying && source.clip != null)
    {
      AssignMixerGroup();
      source.UnPause();
      if (!source.isPlaying)
      {
        source.Play();
      }
    }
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