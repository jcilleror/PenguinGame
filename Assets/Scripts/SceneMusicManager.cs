using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Associates a scene name with its looping music clip and playback volume.</summary>
[Serializable]
public class SceneMusicTrack
{
    /// <summary>The scene name associated with this music track.</summary>
    public string sceneName;
    /// <summary>The audio clip to play while the associated scene is active.</summary>
    public AudioClip musicClip;
    /// <summary>The playback volume for the configured clip, from zero to one.</summary>
    [Range(0f, 1f)]
    public float volume = 0.3f;
}

/// <summary>Maintains scene-specific background music and a single active audio listener.</summary>
public class SceneMusicManager : MonoBehaviour
{
    /// <summary>Gets the persistent scene music manager, if one exists.</summary>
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

    /// <summary>Initializes the persistent music source and listener and selects music for the active scene.</summary>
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

    /// <summary>Configures the music audio source for non-spatial looping playback.</summary>
    private void ConfigureLoopingAudioSource()
    {
        if (musicSource == null) return;

        musicSource.loop = true;
        musicSource.playOnAwake = false;
        musicSource.spatialBlend = 0f;
        musicSource.ignoreListenerPause = true;
    }

    /// <summary>Subscribes to scene-loaded notifications while this manager is enabled.</summary>
    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>Unsubscribes from scene-loaded notifications while this manager is disabled.</summary>
    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    /// <summary>Reconciles the active listener and music track after startup.</summary>
    private void Start()
    {
        EnsureSingleActiveAudioListener();
        ApplyMusicForScene(SceneManager.GetActiveScene().name);
    }

    /// <summary>Keeps the fallback listener and current music playback active.</summary>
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

    /// <summary>Updates the active listener and music track after a scene finishes loading.</summary>
    /// <param name="scene">The scene that finished loading.</param>
    /// <param name="mode">The mode used to load the scene.</param>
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

    /// <summary>Applies the configured music track for a scene, fading between tracks when necessary.</summary>
    /// <param name="sceneName">The name of the scene whose music should be selected.</param>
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

    /// <summary>Finds the configured music track whose scene name matches the supplied name.</summary>
    /// <param name="sceneName">The scene name to match, ignoring surrounding whitespace and letter casing.</param>
    /// <returns>The matching track, the initial fallback track, or <see langword="null"/> if none is available.</returns>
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

    /// <summary>Fades out the current track, starts the requested clip, and fades it to its target volume.</summary>
    /// <param name="nextClip">The audio clip to play after the current track fades out.</param>
    /// <param name="targetVolume">The volume to reach when the fade-in completes.</param>
    /// <returns>An enumerator that yields while the track fades out and back in.</returns>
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