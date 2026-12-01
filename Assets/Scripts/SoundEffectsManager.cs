using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gestor persistente de efectos de sonido 2D con pool de AudioSources.
/// Sobrevive a la destrucción/desactivación de emisores (explosiones) y se pausa/reanuda
/// de forma coherente con el menú de pausa sin afectar nunca a BackgroundMusicManager.
/// </summary>
public class SoundEffectsManager : MonoBehaviour
{
    public static SoundEffectsManager Instance { get; private set; }

    [Header("Volumen maestro SFX")]
    [SerializeField, Range(0f, 1f)] private float sfxMasterVolume = 1.0f;

    [Header("Fase 1 (NaveShooting)")]
    [SerializeField] private AudioClip baseEnemiesExplosionClip;
    [SerializeField, Range(0f, 1f)] private float baseEnemiesExplosionVolume = 0.75f;
    [SerializeField] private AudioClip bossExplodeClip;
    [SerializeField, Range(0f, 1f)] private float bossExplodeVolume = 0.85f;
    [SerializeField] private AudioClip dashClip;
    [SerializeField, Range(0f, 1f)] private float dashVolume = 0.70f;
    [SerializeField] private AudioClip lazerGunClip;
    [SerializeField, Range(0f, 1f)] private float lazerGunVolume = 0.75f;

    [Header("Fase 2 (Plataformer) y compartidos")]
    [SerializeField] private AudioClip hitClip;
    [SerializeField, Range(0f, 1f)] private float hitVolume = 0.65f;
    [SerializeField] private AudioClip normalShotClip;
    [SerializeField, Range(0f, 1f)] private float normalShotVolume = 0.70f;
    [SerializeField] private AudioClip fuelExplosionClip;
    [SerializeField, Range(0f, 1f)] private float fuelExplosionVolume = 0.85f;
    [SerializeField] private AudioClip rocketExplosionClip;
    [SerializeField, Range(0f, 1f)] private float rocketExplosionVolume = 0.85f;

    [Header("Pool")]
    [SerializeField, Range(4, 24)] private int poolSize = 12;
    [SerializeField] private float hitDebounceSeconds = 0.06f;

    private AudioSource[] sfxPool;
    private bool[] pausedSlots;
    private bool isPaused;
    private int nextPoolIndex;
    private float lastHitTime = -999f;

    private readonly Dictionary<string, int> playCounts = new Dictionary<string, int>();

    public int TotalPlays { get; private set; }
    public string LastPlayedEventName { get; private set; } = string.Empty;
    public bool IsPaused => isPaused;

    public float MasterVolume
    {
        get => sfxMasterVolume;
        set => sfxMasterVolume = Mathf.Clamp01(value);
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
        EnsurePool();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            StopAllSFX();
            Instance = null;
        }
    }

    private void OnValidate()
    {
        sfxMasterVolume = Mathf.Clamp01(sfxMasterVolume);
    }

    private void EnsurePool()
    {
        if (sfxPool != null && sfxPool.Length > 0) return;

        int count = Mathf.Clamp(poolSize, 4, 24);
        sfxPool = new AudioSource[count];
        pausedSlots = new bool[count];

        GameObject poolRoot = transform.Find("SFXPool")?.gameObject;
        if (poolRoot == null)
        {
            poolRoot = new GameObject("SFXPool");
            poolRoot.transform.SetParent(transform, false);
        }

        AudioSource[] existing = poolRoot.GetComponents<AudioSource>();
        for (int i = 0; i < count; i++)
        {
            AudioSource src = i < existing.Length ? existing[i] : poolRoot.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = false;
            src.spatialBlend = 0f;
            src.dopplerLevel = 0f;
            sfxPool[i] = src;
        }
    }

    public int GetPlayCount(string eventName)
    {
        return !string.IsNullOrEmpty(eventName) && playCounts.TryGetValue(eventName, out int c) ? c : 0;
    }

    public void ResetDiagnostics()
    {
        TotalPlays = 0;
        LastPlayedEventName = string.Empty;
        playCounts.Clear();
    }

    public void PlayBaseEnemyExplosion() => PlayEvent("BaseEnemiesExplosion", baseEnemiesExplosionClip, baseEnemiesExplosionVolume);
    public void PlayBossExplode() => PlayEvent("BossExplode", bossExplodeClip, bossExplodeVolume);
    public void PlayFuelExplosion() => PlayEvent("FuelExplosion", fuelExplosionClip, fuelExplosionVolume);
    public void PlayLazerGun() => PlayEvent("LazerGun", lazerGunClip, lazerGunVolume);
    public void PlayNormalShot() => PlayEvent("NormalShot", normalShotClip, normalShotVolume);
    public void PlayDash() => PlayEvent("Dash", dashClip, dashVolume);
    public void PlayRocketExplosion() => PlayEvent("RocketExplosion", rocketExplosionClip, rocketExplosionVolume);

    public void PlayHit()
    {
        if (Time.unscaledTime - lastHitTime < hitDebounceSeconds) return;
        lastHitTime = Time.unscaledTime;
        PlayEvent("Hit", hitClip, hitVolume);
    }

    private void PlayEvent(string eventName, AudioClip clip, float volume)
    {
        EnsurePool();

        TotalPlays++;
        LastPlayedEventName = eventName;
        playCounts[eventName] = GetPlayCount(eventName) + 1;

        if (clip == null || sfxPool == null || sfxPool.Length == 0) return;

        int chosenIdx = -1;
        for (int i = 0; i < sfxPool.Length; i++)
        {
            int idx = (nextPoolIndex + i) % sfxPool.Length;
            AudioSource candidate = sfxPool[idx];
            if (candidate != null && !candidate.isPlaying && !pausedSlots[idx])
            {
                chosenIdx = idx;
                break;
            }
        }

        if (chosenIdx < 0)
        {
            chosenIdx = nextPoolIndex % sfxPool.Length;
        }
        nextPoolIndex = (chosenIdx + 1) % sfxPool.Length;

        AudioSource src = sfxPool[chosenIdx];
        if (src == null) return;

        pausedSlots[chosenIdx] = false;
        src.Stop();
        src.clip = clip;
        src.volume = Mathf.Clamp01(volume) * Mathf.Clamp01(sfxMasterVolume);
        src.spatialBlend = 0f;
        src.loop = false;
        src.Play();

        if (isPaused)
        {
            src.Pause();
            pausedSlots[chosenIdx] = true;
        }
    }

    public void PauseAllSFX()
    {
        EnsurePool();
        isPaused = true;
        if (sfxPool == null) return;

        for (int i = 0; i < sfxPool.Length; i++)
        {
            AudioSource src = sfxPool[i];
            if (src != null && src.isPlaying)
            {
                src.Pause();
                pausedSlots[i] = true;
            }
        }
    }

    public void ResumeAllSFX()
    {
        EnsurePool();
        isPaused = false;
        if (sfxPool == null) return;

        for (int i = 0; i < sfxPool.Length; i++)
        {
            AudioSource src = sfxPool[i];
            if (src != null && pausedSlots[i])
            {
                src.UnPause();
            }
            pausedSlots[i] = false;
        }
    }

    public void StopAllSFX()
    {
        isPaused = false;
        if (sfxPool == null) return;

        for (int i = 0; i < sfxPool.Length; i++)
        {
            if (sfxPool[i] != null)
            {
                sfxPool[i].Stop();
                sfxPool[i].clip = null;
            }
            if (pausedSlots != null && i < pausedSlots.Length)
            {
                pausedSlots[i] = false;
            }
        }
    }
}
