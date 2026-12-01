using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Reproduce una única secuencia de sprites sin bucle (p. ej. Explosion_v2) en la posición
/// del barril detonado y se destruye automáticamente al acabar o al reiniciar el nivel.
/// </summary>
public class FuelExplosionVFX : MonoBehaviour
{
    private static readonly List<FuelExplosionVFX> ActiveInstances = new List<FuelExplosionVFX>();

    public static int ActiveCount => ActiveInstances.Count;
    public static int TotalSpawnedCount { get; private set; }

    public static void ResetDiagnostics()
    {
        TotalSpawnedCount = 0;
    }

    public static void DestroyAllActive()
    {
        for (int i = ActiveInstances.Count - 1; i >= 0; i--)
        {
            FuelExplosionVFX inst = ActiveInstances[i];
            if (inst != null) Destroy(inst.gameObject);
        }
        ActiveInstances.Clear();
    }

    public static FuelExplosionVFX Spawn(
        Vector3 worldCenter,
        Sprite[] frames,
        float fps = 15f,
        float scale = 2.2f,
        int sortingOrder = 9,
        string sortingLayerName = "Default")
    {
        if (frames == null || frames.Length == 0) return null;

        GameObject go = new GameObject("FuelExplosionVFX");
        go.transform.position = new Vector3(worldCenter.x, worldCenter.y, 0f);
        go.transform.localScale = Vector3.one * Mathf.Max(0.1f, scale);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = frames[0];
        sr.sortingLayerName = string.IsNullOrEmpty(sortingLayerName) ? "Default" : sortingLayerName;
        sr.sortingOrder = sortingOrder;

        FuelExplosionVFX vfx = go.AddComponent<FuelExplosionVFX>();
        vfx.Initialize(sr, frames, fps);
        TotalSpawnedCount++;
        return vfx;
    }

    private SpriteRenderer spriteRenderer;
    private Sprite[] frames;
    private float frameDuration;
    private float timer;
    private int frameIndex;

    public int FrameCount => frames != null ? frames.Length : 0;
    public int CurrentFrameIndex => frameIndex;

    private void Awake()
    {
        if (!ActiveInstances.Contains(this))
        {
            ActiveInstances.Add(this);
        }
    }

    private void OnDestroy()
    {
        ActiveInstances.Remove(this);
    }

    private void Initialize(SpriteRenderer sr, Sprite[] sprites, float fps)
    {
        spriteRenderer = sr;
        frames = sprites;
        frameDuration = 1f / Mathf.Max(1f, fps);
        timer = 0f;
        frameIndex = 0;
        if (spriteRenderer != null && frames != null && frames.Length > 0)
        {
            spriteRenderer.sprite = frames[0];
        }
    }

    private void Update()
    {
        if (frames == null || frames.Length == 0 || spriteRenderer == null)
        {
            Destroy(gameObject);
            return;
        }

        timer += Time.deltaTime;
        while (timer >= frameDuration)
        {
            timer -= frameDuration;
            frameIndex++;
            if (frameIndex >= frames.Length)
            {
                Destroy(gameObject);
                return;
            }
            spriteRenderer.sprite = frames[frameIndex];
        }
    }
}
