using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Gestor persistente de música de fondo 2D.
/// Controla una única pista activa por escena sin duplicados entre recargas ni transiciones:
/// - MainMenu: bucle continuo de MainMenu.mp3
/// - NaveShooting (Fase 1): alternancia completa Fase1_1.mp3 -> Fase1_2.mp3 -> Fase1_1.mp3 sin AudioSource.loop
/// - Plataformer (Fase 2): bucle continuo de Fase2.mp3 en los 4 niveles
/// </summary>
public class BackgroundMusicManager : MonoBehaviour
{
    public static BackgroundMusicManager Instance { get; private set; }

    [Header("Pistas de música")]
    [SerializeField] private AudioClip mainMenuClip;
    [SerializeField] private AudioClip fase1Track1Clip;
    [SerializeField] private AudioClip fase1Track2Clip;
    [SerializeField] private AudioClip fase2Clip;

    [Header("Escenas")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private string fase1SceneName = "NaveShooting";
    [SerializeField] private string fase2SceneName = "Plataformer";

    [Header("Audio 2D")]
    [SerializeField, Range(0f, 1f)] private float musicVolume = 0.6f;

    private AudioSource musicSource;
    private bool isPhase1SequenceActive;
    private int currentPhase1TrackIndex;
    private string currentMusicSceneName;
    private bool isAppPaused;
    private bool hasAppFocus = true;
    private bool isPausedByMenu;

    public AudioSource MusicSource => musicSource;
    public AudioClip CurrentClip => musicSource != null ? musicSource.clip : null;
    public bool IsPlaying => musicSource != null && musicSource.isPlaying;
    public bool IsLooping => musicSource != null && musicSource.loop;
    public bool IsPhase1SequenceActive => isPhase1SequenceActive;
    public bool IsPausedByMenu => isPausedByMenu;
    public int CurrentPhase1TrackIndex => currentPhase1TrackIndex;
    public int Phase1TrackSwitchCount { get; private set; }

    public float Volume
    {
        get => musicVolume;
        set
        {
            musicVolume = Mathf.Clamp01(value);
            if (musicSource != null) musicSource.volume = musicVolume;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureAudioSource();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void Start()
    {
        if (Instance != this) return;
        ApplyMusicForScene(SceneManager.GetActiveScene().name);
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        StopMusic();
        Instance = null;
    }

    private void OnValidate()
    {
        musicVolume = Mathf.Clamp01(musicVolume);
        if (musicSource != null) musicSource.volume = musicVolume;
    }

    private void EnsureAudioSource()
    {
        if (musicSource == null)
        {
            musicSource = GetComponent<AudioSource>();
        }
        if (musicSource == null)
        {
            musicSource = gameObject.AddComponent<AudioSource>();
        }

        musicSource.playOnAwake = false;
        musicSource.loop = false;
        musicSource.spatialBlend = 0f;
        musicSource.dopplerLevel = 0f;
        musicSource.volume = musicVolume;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance != this) return;
        ApplyMusicForScene(scene.name);
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        isAppPaused = pauseStatus;
    }

    private void OnApplicationFocus(bool focusStatus)
    {
        hasAppFocus = focusStatus;
    }

    public void PauseMusic()
    {
        if (musicSource != null && musicSource.isPlaying)
        {
            isPausedByMenu = true;
            musicSource.Pause();
        }
    }

    public void ResumeMusic()
    {
        if (!isPausedByMenu) return;
        isPausedByMenu = false;
        if (musicSource != null && musicSource.clip != null)
        {
            musicSource.UnPause();
        }
    }

    public void StopMusic()
    {
        isPhase1SequenceActive = false;
        isPausedByMenu = false;
        currentPhase1TrackIndex = 0;
        currentMusicSceneName = null;

        if (musicSource != null)
        {
            musicSource.Stop();
            musicSource.loop = false;
            if (musicSource.clip != null) musicSource.time = 0f;
            musicSource.clip = null;
        }
    }

    public void ApplyMusicForScene(string sceneName)
    {
        EnsureAudioSource();
        StopMusic();

        if (string.IsNullOrEmpty(sceneName)) return;
        currentMusicSceneName = sceneName;

        if (sceneName == mainMenuSceneName)
        {
            PlayLoopingClip(mainMenuClip);
        }
        else if (sceneName == fase1SceneName)
        {
            isPhase1SequenceActive = true;
            currentPhase1TrackIndex = 0;
            Phase1TrackSwitchCount = 0;
            PlayPhase1Track(currentPhase1TrackIndex);
        }
        else if (sceneName == fase2SceneName)
        {
            PlayLoopingClip(fase2Clip);
        }
    }

    private void PlayLoopingClip(AudioClip clip)
    {
        if (musicSource == null || clip == null) return;

        musicSource.loop = true;
        musicSource.clip = clip;
        musicSource.time = 0f;
        musicSource.volume = musicVolume;
        musicSource.Play();
    }

    private void PlayPhase1Track(int trackIndex)
    {
        if (musicSource == null) return;

        AudioClip nextClip = trackIndex == 0 ? fase1Track1Clip : fase1Track2Clip;
        if (nextClip == null)
        {
            nextClip = trackIndex == 0 ? fase1Track2Clip : fase1Track1Clip;
        }
        if (nextClip == null) return;

        // Prohibido usar loop=true en las pistas individuales de Fase 1 para alternarlas al completo.
        musicSource.Stop();
        musicSource.loop = false;
        musicSource.clip = nextClip;
        musicSource.time = 0f;
        musicSource.volume = musicVolume;
        musicSource.Play();
    }

    private void Update()
    {
        if (Instance != this || musicSource == null) return;

        if (!Mathf.Approximately(musicSource.volume, musicVolume))
        {
            musicSource.volume = musicVolume;
        }

        if (!isPhase1SequenceActive || currentMusicSceneName != fase1SceneName) return;
        if (isPausedByMenu || AudioListener.pause || isAppPaused || (!Application.runInBackground && !hasAppFocus)) return;
        if (musicSource.clip == null) return;

        if (!musicSource.isPlaying)
        {
            currentPhase1TrackIndex = currentPhase1TrackIndex == 0 ? 1 : 0;
            Phase1TrackSwitchCount++;
            PlayPhase1Track(currentPhase1TrackIndex);
        }
    }
}
