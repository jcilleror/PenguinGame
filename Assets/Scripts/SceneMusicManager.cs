using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

[Serializable]
public class SceneMusicTrack
{
    public string sceneName;
    public AudioClip musicClip;
    [Range(0f, 1f)]
    public float volume = 0.3f;
}

public class SceneMusicManager : MonoBehaviour
{
    public static SceneMusicManager Instance { get; private set; }

    [Header("Scene Music Tracks")]
    [SerializeField] private List<SceneMusicTrack> sceneTracks = new List<SceneMusicTrack>();

    [Header("Ambient Playback Settings")]
    [SerializeField] private float fadeDuration = 0.8f;

    private AudioSource musicSource;
    private AudioListener fallbackAudioListener;
    private AudioClip currentClip;
    private Coroutine fadeCoroutine;
    private bool hasStartedInitialMusic = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null)
        {
            transform.SetParent(null);
        }
        DontDestroyOnLoad(gameObject);

        musicSource = GetComponent<AudioSource>();
        if (musicSource == null)
        {
            musicSource = gameObject.AddComponent<AudioSource>();
        }

        fallbackAudioListener = GetComponent<AudioListener>();
        if (fallbackAudioListener == null)
        {
            fallbackAudioListener = gameObject.AddComponent<AudioListener>();
        }

        EnsureSingleActiveAudioListener();
        ConfigureLoopingAudioSource();
        ApplyMusicForScene(SceneManager.GetActiveScene().name);
    }

    private void ConfigureLoopingAudioSource()
    {
        if (musicSource == null) return;

        musicSource.loop = true;
        musicSource.playOnAwake = false;
        musicSource.spatialBlend = 0f;
        musicSource.ignoreListenerPause = true;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void Start()
    {
        EnsureSingleActiveAudioListener();
        ApplyMusicForScene(SceneManager.GetActiveScene().name);
    }

    private void Update()
    {
        EnsureSingleActiveAudioListener();

        if (currentClip != null && musicSource != null && !musicSource.isPlaying && fadeCoroutine == null)
        {
            musicSource.loop = true;
            musicSource.clip = currentClip;
            musicSource.Play();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        EnsureSingleActiveAudioListener();
        ApplyMusicForScene(scene.name);
    }

    /// <summary>
    /// Ensures there is always exactly one active AudioListener in the scene.
    /// Enables the fallback listener in camera-less scenes (like Lobby) and disables it
    /// whenever a scene or player camera provides its own AudioListener.
    /// </summary>
    private void EnsureSingleActiveAudioListener()
    {
        if (fallbackAudioListener == null) return;

        AudioListener[] listeners = FindObjectsByType<AudioListener>();
        bool hasExternalActiveListener = false;

        for (int i = 0; i < listeners.Length; i++)
        {
            AudioListener listener = listeners[i];
            if (listener != null && listener != fallbackAudioListener && listener.enabled && listener.gameObject.activeInHierarchy)
            {
                hasExternalActiveListener = true;
                break;
            }
        }

        bool shouldEnableFallback = !hasExternalActiveListener;
        if (fallbackAudioListener.enabled != shouldEnableFallback)
        {
            fallbackAudioListener.enabled = shouldEnableFallback;
        }
    }

    public void ApplyMusicForScene(string sceneName)
    {
        SceneMusicTrack matchedTrack = FindTrackForScene(sceneName);
        if (matchedTrack == null || matchedTrack.musicClip == null)
        {
            return;
        }

        ConfigureLoopingAudioSource();

        // Keep playing seamlessly if the new scene uses the exact same track (Cover -> Lobby)
        if (currentClip == matchedTrack.musicClip && musicSource.isPlaying)
        {
            musicSource.volume = matchedTrack.volume;
            return;
        }

        if (fadeCoroutine != null)
        {
            StopCoroutine(fadeCoroutine);
            fadeCoroutine = null;
        }

        // Play immediately at full target volume on initial startup so music is heard right away on the cover screen
        if (!hasStartedInitialMusic)
        {
            hasStartedInitialMusic = true;
            currentClip = matchedTrack.musicClip;
            musicSource.clip = matchedTrack.musicClip;
            musicSource.volume = matchedTrack.volume;
            musicSource.Play();
            return;
        }

        fadeCoroutine = StartCoroutine(SwitchTrackRoutine(matchedTrack.musicClip, matchedTrack.volume));
    }

    private SceneMusicTrack FindTrackForScene(string sceneName)
    {
        string cleanName = sceneName != null ? sceneName.Trim() : string.Empty;

        for (int i = 0; i < sceneTracks.Count; i++)
        {
            if (sceneTracks[i] != null &&
                string.Equals(sceneTracks[i].sceneName?.Trim(), cleanName, StringComparison.OrdinalIgnoreCase))
            {
                return sceneTracks[i];
            }
        }

        // Fallback on initial startup to the first configured track so cover music always plays
        if (!hasStartedInitialMusic && sceneTracks.Count > 0 && sceneTracks[0] != null && sceneTracks[0].musicClip != null)
        {
            return sceneTracks[0];
        }

        return null;
    }

    private IEnumerator SwitchTrackRoutine(AudioClip nextClip, float targetVolume)
    {
        if (musicSource.isPlaying && fadeDuration > 0f)
        {
            float startVol = musicSource.volume;
            float elapsed = 0f;
            while (elapsed < fadeDuration * 0.5f)
            {
                elapsed += Time.unscaledDeltaTime;
                musicSource.volume = Mathf.Lerp(startVol, 0f, elapsed / (fadeDuration * 0.5f));
                yield return null;
            }
        }

        ConfigureLoopingAudioSource();
        currentClip = nextClip;
        musicSource.clip = nextClip;
        musicSource.volume = 0f;
        musicSource.Play();

        if (fadeDuration > 0f)
        {
            float elapsed = 0f;
            while (elapsed < fadeDuration * 0.5f)
            {
                elapsed += Time.unscaledDeltaTime;
                musicSource.volume = Mathf.Lerp(0f, targetVolume, elapsed / (fadeDuration * 0.5f));
                yield return null;
            }
        }

        musicSource.volume = targetVolume;
        fadeCoroutine = null;
    }
}