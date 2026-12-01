using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sistema de VFX eléctrico neón de 3 capas para el dash de la nave:
/// - Layer 1: Fantasmas pixel-clean en espacio de mundo con sortingOrder por debajo de la nave.
/// - Layer 2: Chispas cuadradas pixel-friendly y arcos eléctricos LineRenderer en espacio de mundo.
/// - Layer 3: Pulso de brillo neón detrás de la nave al iniciar el dash.
/// Todos los parámetros son editables en el Inspector y los efectos en mundo se limpian solos.
/// </summary>
public class DashElectricVFX : MonoBehaviour
{
    [Header("Layer 1 — Fantasmas (Afterimages)")]
    [Tooltip("Segundos entre fantasmas generados durante el dash.")]
    [SerializeField] private float intervaloFantasma = 0.035f;
    [Tooltip("Duración del desvanecimiento de cada fantasma.")]
    [SerializeField] private float duracionFadeFantasma = 0.22f;
    [Tooltip("Azul eléctrico neón (más frío/azulado que el cian del láser Plazma).")]
    [SerializeField] private Color colorFantasma = new Color(0.28f, 0.68f, 1.0f, 0.75f);
    [Tooltip("Opcional: material Unlit/Additive. Si está vacío se usa Sprite-Unlit-Default.")]
    [SerializeField] private Material materialFantasma;

    [Header("Layer 2 — Chispas y Arcos Eléctricos")]
    [Tooltip("Sprite cuadrado nítido para chispas pixel-friendly (p. ej. LaserPlaceholder).")]
    [SerializeField] private Sprite spriteChispa;
    [SerializeField] private int chispasPorPulso = 3;
    [SerializeField] private int chispasBurstInicio = 6;
    [SerializeField] private float tamanoChispaMin = 0.08f;
    [SerializeField] private float tamanoChispaMax = 0.16f;
    [SerializeField] private float velocidadChispa = 3.5f;
    [SerializeField] private float duracionChispa = 0.25f;
    [SerializeField] private Color colorChispa = new Color(0.55f, 0.85f, 1.0f, 0.95f);

    [SerializeField, Range(0, 3)] private int cantidadArcos = 2;
    [SerializeField] private float anchoArco = 0.07f;
    [SerializeField] private float amplitudJitterArco = 0.28f;
    [SerializeField] private float duracionFadeArco = 0.25f;
    [SerializeField] private Color colorArco = new Color(0.32f, 0.72f, 1.0f, 0.95f);
    [SerializeField] private Color colorArcoNucleo = new Color(0.85f, 0.95f, 1.0f, 1.0f);
    [Tooltip("Opcional: material para arcos. Si está vacío se usa Sprite-Unlit-Default.")]
    [SerializeField] private Material materialArco;

    [Header("Layer 3 — Pulso de Brillo en la Nave")]
    [SerializeField] private Sprite spriteGlow;
    [SerializeField] private Color colorGlow = new Color(0.24f, 0.62f, 1.0f, 0.62f);
    [SerializeField] private Vector2 escalaGlow = new Vector2(4.2f, 2.6f);
    [SerializeField] private float duracionFadeGlow = 0.24f;

    private static Material materialUnlitCacheado;

    private Coroutine rutinaDashVFX;
    private Coroutine rutinaGlow;
    private SpriteRenderer glowRenderer;
    private readonly List<Vector3> puntosTrayectoria = new List<Vector3>();
    private Vector2 ultimaDireccion = Vector2.right;
    private int ultimoSortingLayerID;
    private int ultimoPlayerSortingOrder = 4;

    private void OnDisable()
    {
        DetenerSpawning();
    }

    /// <summary>Inicia las 3 capas de VFX eléctrico al arrancar un dash.</summary>
    public void IniciarDash(float duracionDash, Func<SpriteRenderer> obtenerSpriteActivo, Vector2 direccionDash)
    {
        // Detenemos únicamente nuestras corrutinas previas (nunca StopAllCoroutines).
        if (rutinaDashVFX != null)
        {
            StopCoroutine(rutinaDashVFX);
            rutinaDashVFX = null;
        }
        if (rutinaGlow != null)
        {
            StopCoroutine(rutinaGlow);
            rutinaGlow = null;
        }

        ultimaDireccion = direccionDash.sqrMagnitude > 0.001f ? direccionDash.normalized : Vector2.right;
        puntosTrayectoria.Clear();
        puntosTrayectoria.Add(transform.position);

        SpriteRenderer srInicial = obtenerSpriteActivo != null ? obtenerSpriteActivo() : null;
        if (srInicial != null)
        {
            ultimoSortingLayerID = srInicial.sortingLayerID;
            ultimoPlayerSortingOrder = srInicial.sortingOrder;
        }

        // Emisión inicial instantánea (fantasma + estallido de chispas + pulso de brillo en la nave)
        SpawnFantasma(srInicial);
        EmitirChispas(transform.position, chispasBurstInicio, srInicial);
        rutinaGlow = StartCoroutine(RutinaPulsoGlow(duracionDash + duracionFadeGlow, ultimoSortingLayerID, ultimoPlayerSortingOrder - 1));

        rutinaDashVFX = StartCoroutine(RutinaDuranteDash(duracionDash, obtenerSpriteActivo));
    }

    /// <summary>Cierra el trail del dash y genera los arcos eléctricos en espacio de mundo.</summary>
    public void FinalizarDash(Func<SpriteRenderer> obtenerSpriteActivo)
    {
        if (rutinaDashVFX != null)
        {
            StopCoroutine(rutinaDashVFX);
            rutinaDashVFX = null;
        }

        puntosTrayectoria.Add(transform.position);
        SpriteRenderer srFinal = obtenerSpriteActivo != null ? obtenerSpriteActivo() : null;
        SpawnFantasma(srFinal);
        EmitirChispas(transform.position, chispasPorPulso, srFinal);
        SpawnArcos(srFinal);
        puntosTrayectoria.Clear();
    }

    /// <summary>Detiene limpiamente la emisión de VFX si el jugador muere o se desactiva sin tocar efectos ya lanzados.</summary>
    public void DetenerSpawning()
    {
        if (rutinaDashVFX != null)
        {
            StopCoroutine(rutinaDashVFX);
            rutinaDashVFX = null;
        }
        if (rutinaGlow != null)
        {
            StopCoroutine(rutinaGlow);
            rutinaGlow = null;
        }

        if (glowRenderer != null) glowRenderer.enabled = false;
        puntosTrayectoria.Clear();
    }

    private IEnumerator RutinaDuranteDash(float duracionDash, Func<SpriteRenderer> obtenerSpriteActivo)
    {
        float intervalo = Mathf.Max(0.01f, intervaloFantasma);
        float tiempoRestante = duracionDash;

        while (tiempoRestante > 0f)
        {
            yield return new WaitForSeconds(intervalo);
            tiempoRestante -= intervalo;

            puntosTrayectoria.Add(transform.position);
            SpriteRenderer sr = obtenerSpriteActivo != null ? obtenerSpriteActivo() : null;
            SpawnFantasma(sr);
            EmitirChispas(transform.position, chispasPorPulso, sr);
        }

        rutinaDashVFX = null;
    }

    // ---------------- Layer 1: Fantasmas ----------------

    private void SpawnFantasma(SpriteRenderer origen)
    {
        if (origen == null || origen.sprite == null) return;

        ultimoSortingLayerID = origen.sortingLayerID;
        ultimoPlayerSortingOrder = origen.sortingOrder;

        GameObject go = new GameObject("DashGhost");
        go.transform.position = origen.transform.position;
        go.transform.rotation = origen.transform.rotation;
        go.transform.localScale = origen.transform.lossyScale;

        DashGhost ghost = go.AddComponent<DashGhost>();
        ghost.Iniciar(
            origen.sprite,
            colorFantasma,
            duracionFadeFantasma,
            ObtenerMaterial(materialFantasma),
            origen.sortingLayerID,
            origen.sortingOrder - 1,
            origen.flipX,
            origen.flipY);
    }

    // ---------------- Layer 2: Chispas y Arcos ----------------

    private void EmitirChispas(Vector3 centro, int cantidad, SpriteRenderer referencia)
    {
        if (spriteChispa == null || cantidad <= 0) return;

        int layerID = referencia != null ? referencia.sortingLayerID : ultimoSortingLayerID;
        int order = (referencia != null ? referencia.sortingOrder : ultimoPlayerSortingOrder) - 1;
        Material mat = ObtenerMaterial(materialFantasma);

        for (int i = 0; i < cantidad; i++)
        {
            Vector3 offset = new Vector3(
                UnityEngine.Random.Range(-0.55f, 0.55f),
                UnityEngine.Random.Range(-0.42f, 0.42f),
                0f);

            float tam = UnityEngine.Random.Range(tamanoChispaMin, tamanoChispaMax);
            // Dirección principal opuesta al dash con dispersión lateral
            Vector2 dir = (-ultimaDireccion + UnityEngine.Random.insideUnitCircle * 0.85f).normalized;
            float vel = UnityEngine.Random.Range(velocidadChispa * 0.6f, velocidadChispa * 1.3f);

            GameObject go = new GameObject("DashSpark");
            go.transform.position = centro + offset;
            go.transform.localScale = new Vector3(tam, tam, 1f);

            DashGhost spark = go.AddComponent<DashGhost>();
            spark.Iniciar(
                spriteChispa,
                colorChispa,
                duracionChispa,
                mat,
                layerID,
                order,
                velocidad: dir * vel,
                arrastre: 6f,
                escalaFinalFactor: 0.25f);
        }
    }

    private void SpawnArcos(SpriteRenderer referencia)
    {
        if (cantidadArcos <= 0 || puntosTrayectoria.Count < 2) return;

        int layerID = referencia != null ? referencia.sortingLayerID : ultimoSortingLayerID;
        int order = (referencia != null ? referencia.sortingOrder : ultimoPlayerSortingOrder) - 1;
        Material mat = ObtenerMaterial(materialArco);

        for (int i = 0; i < cantidadArcos; i++)
        {
            GameObject go = new GameObject("DashArcoElectrico_" + i);
            DashArcoElectrico arco = go.AddComponent<DashArcoElectrico>();

            bool esNucleo = i > 0;
            arco.Iniciar(
                puntosTrayectoria,
                esNucleo ? amplitudJitterArco * 0.65f : amplitudJitterArco,
                esNucleo ? anchoArco * 0.55f : anchoArco,
                esNucleo ? colorArcoNucleo : colorArco,
                colorArco,
                duracionFadeArco,
                mat,
                layerID,
                order);
        }
    }

    // ---------------- Layer 3: Pulso de Brillo en la Nave ----------------

    private IEnumerator RutinaPulsoGlow(float duracionTotal, int sortingLayerID, int sortingOrder)
    {
        if (spriteGlow == null)
        {
            rutinaGlow = null;
            yield break;
        }

        if (glowRenderer == null)
        {
            GameObject glowGO = new GameObject("DashGlowPulse");
            glowGO.transform.SetParent(transform, false);
            glowGO.transform.localPosition = Vector3.zero;
            glowRenderer = glowGO.AddComponent<SpriteRenderer>();
        }

        glowRenderer.sprite = spriteGlow;
        glowRenderer.sharedMaterial = ObtenerMaterial(materialFantasma);
        glowRenderer.sortingLayerID = sortingLayerID;
        glowRenderer.sortingOrder = sortingOrder;
        glowRenderer.transform.localScale = new Vector3(escalaGlow.x, escalaGlow.y, 1f);
        glowRenderer.color = colorGlow;
        glowRenderer.enabled = true;

        float duracion = Mathf.Max(0.05f, duracionTotal);
        float t = 0f;
        while (t < duracion)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duracion);
            if (glowRenderer != null)
            {
                Color c = colorGlow;
                c.a = colorGlow.a * (1f - k);
                glowRenderer.color = c;
                float s = Mathf.Lerp(1.12f, 0.85f, k);
                glowRenderer.transform.localScale = new Vector3(escalaGlow.x * s, escalaGlow.y * s, 1f);
            }
            yield return null;
        }

        if (glowRenderer != null) glowRenderer.enabled = false;
        rutinaGlow = null;
    }

    private static Material ObtenerMaterial(Material overrideMat)
    {
        if (overrideMat != null) return overrideMat;

        if (materialUnlitCacheado == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                materialUnlitCacheado = new Material(sh);
                materialUnlitCacheado.name = "DashElectricUnlit_Runtime";
            }
        }
        return materialUnlitCacheado;
    }
}
