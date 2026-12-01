using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ZorgGunship: jefe de la oleada 10. Máquina de estados de 3 fases según el % de vida.
/// Fase 1 (100-65%): alterna volea en abanico y ráfagas de misiles Replay (homing suave).
/// Fase 2 (65-30%): bloquea su Y, avisa 1 s y dispara un haz horizontal; entre haces, fuego de torretas.
/// Fase 3 (&lt;30%): vuelve a los ataques de fase 1 con más cadencia y llama refuerzos MangaloreRaider.
/// </summary>
public class BossBehavior : MonoBehaviour, IDanable
{
    [Header("Salud")]
    [Tooltip("Vida total del jefe (editable en el Inspector).")]
    [SerializeField] private int salud = 320;
    [SerializeField] private int puntos = 500;

    [Header("Fases (fracción de vida restante)")]
    [Range(0f, 1f)] [SerializeField] private float umbralFase2 = 0.65f;
    [Range(0f, 1f)] [SerializeField] private float umbralFase3 = 0.30f;

    [Header("Movimiento")]
    [SerializeField] private float velocidadEntrada = 2.5f;
    [Tooltip("Posición horizontal (viewport 0-1) donde se coloca el jefe.")]
    [SerializeField, Range(0f, 1f)] private float viewportXObjetivo = 0.78f;
    [SerializeField] private float velocidadPatrulla = 1.6f;
    [Tooltip("Margen vertical respecto a los bordes de pantalla para la patrulla (mitad de la altura del jefe).")]
    [SerializeField] private float margenVertical = 2.4f;
    [Tooltip("Velocidad con la que se alinea con el jugador antes del haz.")]
    [SerializeField] private float velocidadApuntado = 6f;

    [Header("Referencias")]
    [SerializeField] private Transform jugador;
    [SerializeField] private Transform canonCentral;
    [SerializeField] private Transform[] puntosTorreta;
    [SerializeField] private SpriteRenderer spriteJefe;
    [Tooltip("Brillo de aviso sobre el cañón central (sprite provisional).")]
    [SerializeField] private SpriteRenderer telegrafia;
    [SerializeField] private HazBoss hazPrefab;
    [SerializeField] private Color colorAviso = new Color(1f, 0.55f, 0.4f, 1f);

    [Header("Proyectiles")]
    [SerializeField] private GameObject proyectilPrefab;
    [Tooltip("Misil 'Replay' con homing suave (configura homingStrength/homingDuration en su prefab).")]
    [SerializeField] private GameObject misilReplayPrefab;
    [SerializeField] private float velocidadProyectil = 9f;
    [SerializeField] private float velocidadMisil = 7f;

    [Header("Fase 1 y 3: voleas")]
    [SerializeField] private int balasAbanico = 7;
    [Tooltip("Ángulo entre balas consecutivas del abanico.")]
    [SerializeField] private float anguloAbanico = 14f;
    [SerializeField] private int misilesPorRafaga = 3;
    [SerializeField] private float intervaloMisiles = 0.4f;
    [SerializeField] private float pausaEntreAtaques = 1.4f;

    [Header("Fase 2: haz")]
    [SerializeField] private float duracionFuegoTorretas = 3f;
    [SerializeField] private float intervaloTorretas = 0.8f;
    [SerializeField] private float velocidadBalaTorreta = 8f;
    [SerializeField] private float tiempoApuntado = 0.7f;
    [SerializeField] private float tiempoTelegrafia = 1.0f;
    [SerializeField] private float duracionHaz = 1.2f;
    [SerializeField] private float altoHaz = 1.5f;
    [SerializeField] private float pausaTrasHaz = 1f;

    [Header("Fase 3: refuerzos")]
    [SerializeField] private GameObject refuerzoPrefab;
    [Tooltip("Máximo de refuerzos vivos a la vez.")]
    [SerializeField] private int maxRefuerzos = 3;
    [SerializeField] private float intervaloRefuerzos = 7f;
    [Tooltip("Multiplicador de las pausas entre ataques en fase 3 (menor = más cadencia).")]
    [SerializeField] private float multiplicadorCadenciaFase3 = 0.65f;

    [Header("Daño por contacto")]
    [SerializeField] private int danioContacto = 2;
    [SerializeField] private float cooldownContacto = 1f;

    [Header("Muerte")]
    [SerializeField] private GameObject explosionPrefab;
    [SerializeField] private float duracionExplosion = 0.4f;
    [SerializeField] private GameObject bigExplosionPrefab;
    [SerializeField] private float duracionBigExplosion = 1.1f;
    [SerializeField] private int explosionesEncadenadas = 8;

    private Slider barra;
    private HazBoss haz;
    private Camera camara;
    private int saludMax;
    private bool muerto;
    private bool bloqueadoY;
    private bool hazVisible;
    private bool telegrafiando;
    private bool refuerzosIniciados;
    private float dirPatrulla = 1f;
    private float proximoContacto;
    private readonly List<GameObject> refuerzos = new List<GameObject>();

    private int Fase
    {
        get
        {
            float f = saludMax > 0 ? (float)salud / saludMax : 0f;
            if (f <= umbralFase3) return 3;
            if (f <= umbralFase2) return 2;
            return 1;
        }
    }

    /// <summary>Datos de escena que un prefab no puede guardar: jugador y barra de vida del jefe.</summary>
    public void Inicializar(Transform objetivo, Slider barraVida)
    {
        saludMax = Mathf.Max(1, salud);
        jugador = objetivo;
        barra = barraVida;
        if (barra != null)
        {
            barra.interactable = false;
            barra.wholeNumbers = true;
            barra.minValue = 0;
            barra.maxValue = saludMax;
            barra.value = salud;
            barra.gameObject.SetActive(true);
        }
    }

    private void Awake()
    {
        saludMax = salud;
        camara = Camera.main;
        if (telegrafia != null) telegrafia.enabled = false;
    }

    private void Start()
    {
        if (jugador == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Nave");
            if (p != null) jugador = p.transform;
        }

        if (hazPrefab != null)
        {
            haz = Instantiate(hazPrefab);
            haz.Apagar();
        }

        StartCoroutine(Rutina());
    }

    private void Update()
    {
        if (muerto || camara == null) return;

        // Entrada y mantenimiento de la posición horizontal (acompaña al scroll de la cámara).
        Vector3 pos = transform.position;
        pos.x = Mathf.MoveTowards(pos.x, ObjetivoX(), velocidadEntrada * Time.deltaTime);

        // Patrulla vertical lenta (se detiene mientras el haz está bloqueado).
        GetLimitesY(out float minY, out float maxY);
        if (!bloqueadoY)
        {
            pos.y += dirPatrulla * velocidadPatrulla * Time.deltaTime;
            if (pos.y >= maxY) { pos.y = maxY; dirPatrulla = -1f; }
            else if (pos.y <= minY) { pos.y = minY; dirPatrulla = 1f; }
        }
        transform.position = pos;

        if (!refuerzosIniciados && Fase == 3)
        {
            refuerzosIniciados = true;
            StartCoroutine(RutinaRefuerzos());
        }
    }

    private void LateUpdate()
    {
        // El haz se recoloca cada frame: del cañón al borde izquierdo de la pantalla.
        if (haz != null && hazVisible && camara != null && canonCentral != null)
        {
            float izq = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).x - 1f;
            haz.Colocar(izq, canonCentral.position.x, canonCentral.position.y, telegrafiando ? altoHaz * 0.25f : altoHaz);
        }
    }

    private float ObjetivoX()
    {
        return camara.ViewportToWorldPoint(new Vector3(viewportXObjetivo, 0.5f, -camara.transform.position.z)).x;
    }

    private void GetLimitesY(out float minY, out float maxY)
    {
        minY = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).y + margenVertical;
        maxY = camara.ViewportToWorldPoint(new Vector3(0f, 1f, -camara.transform.position.z)).y - margenVertical;
    }

    // ---------------- Máquina de estados ----------------

    private IEnumerator Rutina()
    {
        // Espera a llegar a su posición de combate.
        while (!muerto && Mathf.Abs(transform.position.x - ObjetivoX()) > 0.2f) yield return null;
        yield return new WaitForSeconds(1f);

        bool alternar = false;
        while (!muerto)
        {
            if (Fase == 2)
            {
                yield return CicloHaz();
            }
            else
            {
                // Fases 1 y 3: alterna volea en abanico y ráfaga de misiles Replay.
                if (alternar) yield return RafagaMisiles();
                else yield return VoleaAbanico();
                alternar = !alternar;
                yield return new WaitForSeconds(pausaEntreAtaques * MultiplicadorCadencia());
            }
        }
    }

    private float MultiplicadorCadencia()
    {
        return Fase == 3 ? multiplicadorCadenciaFase3 : 1f;
    }

    // Volea ancha desde el cañón central (en fase 3 son dos voleas seguidas, la segunda desfasada).
    private IEnumerator VoleaAbanico()
    {
        int voleas = Fase == 3 ? 2 : 1;
        for (int v = 0; v < voleas; v++)
        {
            int n = Mathf.Max(1, balasAbanico);
            float desfase = v == 1 ? anguloAbanico * 0.5f : 0f;
            for (int i = 0; i < n; i++)
            {
                float angulo = (i - (n - 1) * 0.5f) * anguloAbanico + desfase;
                Disparar(proyectilPrefab, PuntoCanon(), Rotar(Vector2.left, angulo), velocidadProyectil, null);
            }
            if (v < voleas - 1) yield return new WaitForSeconds(0.35f);
        }
    }

    // Misiles Replay: salen de las torretas en ángulo y giran suavemente hacia el jugador.
    private IEnumerator RafagaMisiles()
    {
        int n = Mathf.Max(1, misilesPorRafaga);
        for (int i = 0; i < n; i++)
        {
            Vector3 origen = puntosTorreta != null && puntosTorreta.Length > 0
                ? puntosTorreta[i % puntosTorreta.Length].position
                : PuntoCanon();
            float angulo = (i % 2 == 0 ? 1f : -1f) * 25f;
            Disparar(misilReplayPrefab, origen, Rotar(Vector2.left, angulo), velocidadMisil, jugador);
            yield return new WaitForSeconds(intervaloMisiles * MultiplicadorCadencia());
        }
    }

    // Fase 2: fuego ligero de torretas -> alinear con el jugador -> aviso (1 s) -> haz (~1.2 s).
    private IEnumerator CicloHaz()
    {
        float t = 0f;
        while (t < duracionFuegoTorretas && Fase == 2 && !muerto)
        {
            if (puntosTorreta != null)
                foreach (Transform p in puntosTorreta)
                    Disparar(proyectilPrefab, p.position, Vector2.left, velocidadBalaTorreta, null);

            yield return new WaitForSeconds(intervaloTorretas);
            t += intervaloTorretas;
        }
        if (Fase != 2 || muerto) yield break;

        // Se alinea con la Y del jugador y la bloquea.
        bloqueadoY = true;
        float ta = 0f;
        while (ta < tiempoApuntado && jugador != null)
        {
            GetLimitesY(out float minY, out float maxY);
            float objetivoY = Mathf.Clamp(jugador.position.y - (canonCentral != null ? canonCentral.position.y - transform.position.y : 0f), minY, maxY);
            Vector3 pos = transform.position;
            pos.y = Mathf.MoveTowards(pos.y, objetivoY, velocidadApuntado * Time.deltaTime);
            transform.position = pos;
            ta += Time.deltaTime;
            yield return null;
        }

        // Aviso: brillo en el cañón + línea tenue del haz + tinte del jefe.
        telegrafiando = true;
        hazVisible = true;
        if (haz != null) haz.Previsualizar();
        if (telegrafia != null) telegrafia.enabled = true;
        float tt = 0f;
        while (tt < tiempoTelegrafia)
        {
            float pulso = Mathf.PingPong(tt * 6f, 1f);
            if (telegrafia != null)
            {
                telegrafia.transform.localScale = Vector3.one * Mathf.Lerp(1f, 1.8f, pulso);
                telegrafia.transform.position = PuntoCanon();
            }
            if (spriteJefe != null) spriteJefe.color = Color.Lerp(Color.white, colorAviso, pulso);
            tt += Time.deltaTime;
            yield return null;
        }

        // Haz activo.
        telegrafiando = false;
        if (telegrafia != null) telegrafia.enabled = false;
        if (spriteJefe != null) spriteJefe.color = Color.white;
        if (haz != null) haz.Activar();
        yield return new WaitForSeconds(duracionHaz);

        if (haz != null) haz.Apagar();
        hazVisible = false;
        bloqueadoY = false;
        yield return new WaitForSeconds(pausaTrasHaz);
    }

    // Fase 3: llama 1-2 MangaloreRaider cada cierto tiempo, con un tope de refuerzos vivos.
    private IEnumerator RutinaRefuerzos()
    {
        while (!muerto)
        {
            refuerzos.RemoveAll(r => r == null);
            int libres = maxRefuerzos - refuerzos.Count;
            if (libres > 0)
            {
                int n = Mathf.Min(libres, Random.Range(1, 3));
                for (int i = 0; i < n; i++) SpawnearRefuerzo();
            }
            yield return new WaitForSeconds(intervaloRefuerzos);
        }
    }

    private void SpawnearRefuerzo()
    {
        if (refuerzoPrefab == null || camara == null) return;

        float x = camara.ViewportToWorldPoint(new Vector3(1f, 0.5f, -camara.transform.position.z)).x + 3f;
        float minY = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).y + 1.5f;
        float maxY = camara.ViewportToWorldPoint(new Vector3(0f, 1f, -camara.transform.position.z)).y - 1.5f;

        GameObject go = Instantiate(refuerzoPrefab, new Vector3(x, Random.Range(minY, maxY), 0f), Quaternion.identity);
        EnemyBehavior eb = go.GetComponent<EnemyBehavior>();
        if (eb != null)
        {
            eb.Inicializar(jugador);
            eb.MarcarComoRefuerzo(); // No cuenta para el contador de la oleada
        }
        refuerzos.Add(go);
    }

    // ---------------- Utilidades de disparo ----------------

    private Vector3 PuntoCanon()
    {
        return canonCentral != null ? canonCentral.position : transform.position;
    }

    private static void Disparar(GameObject prefab, Vector3 origen, Vector2 direccion, float velocidad, Transform objetivo)
    {
        MisilBehaviour.Disparar(prefab, origen, direccion, velocidad, objetivo);
    }

    private static Vector2 Rotar(Vector2 v, float grados)
    {
        return (Vector2)(Quaternion.Euler(0f, 0f, grados) * (Vector3)v);
    }

    // ---------------- Daño, contacto y muerte ----------------

    public void RecibirDanio(int cantidad)
    {
        if (muerto) return;
        salud = Mathf.Max(0, salud - cantidad);
        ActualizarBarra();
        if (salud <= 0) Morir();
    }

    private void ActualizarBarra()
    {
        if (barra == null) return;
        barra.interactable = false;
        barra.wholeNumbers = true;
        barra.minValue = 0;
        barra.maxValue = saludMax > 0 ? saludMax : salud;
        barra.value = salud;
    }

    // El jefe daña al jugador por contacto (con cooldown) y NO se destruye al chocar.
    private void OnTriggerStay2D(Collider2D other)
    {
        if (muerto || !other.CompareTag("Nave")) return;
        if (Time.time < proximoContacto) return;

        proximoContacto = Time.time + cooldownContacto;
        other.SendMessage("RecibirDanio", danioContacto, SendMessageOptions.DontRequireReceiver);
    }

    private void Morir()
    {
        if (muerto) return;
        muerto = true;
        StopAllCoroutines();

        hazVisible = false;
        if (haz != null) Destroy(haz.gameObject);
        if (telegrafia != null) telegrafia.enabled = false;
        if (spriteJefe != null) spriteJefe.color = Color.white;
        if (barra != null) barra.gameObject.SetActive(false);

        // Los refuerzos desaparecen con el jefe (no cuentan para la oleada).
        foreach (GameObject r in refuerzos) if (r != null) Destroy(r);
        refuerzos.Clear();

        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.enabled = false;

        StartCoroutine(SecuenciaMuerte());
    }

    // Explosiones encadenadas sobre el casco y una gran explosión final.
    private IEnumerator SecuenciaMuerte()
    {
        if (GameManager.Instancia != null) GameManager.Instancia.SumarPuntuacion(puntos);

        Bounds b = spriteJefe != null ? spriteJefe.bounds : new Bounds(transform.position, Vector3.one * 3f);
        for (int i = 0; i < explosionesEncadenadas; i++)
        {
            Vector3 p = new Vector3(
                Random.Range(b.min.x, b.max.x) * 0.9f + b.center.x * 0.1f,
                Random.Range(b.min.y, b.max.y) * 0.9f + b.center.y * 0.1f, 0f);
            Efectos.Crear(explosionPrefab, p, duracionExplosion);
            yield return new WaitForSeconds(0.15f);
        }

        SoundEffectsManager.Instance?.PlayBossExplode();
        Efectos.Crear(bigExplosionPrefab, b.center, duracionBigExplosion);
        if (spriteJefe != null) spriteJefe.enabled = false;
        yield return new WaitForSeconds(duracionBigExplosion * 0.6f);

        if (GameManager.Instancia != null && !GameManager.Instancia.JugadorMuerto)
        {
            GameManager.Instancia.NotificarJefeDerrotado();
        }
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (haz != null) Destroy(haz.gameObject);
        if (barra != null) barra.gameObject.SetActive(false);
        // No resolvemos la oleada en OnDestroy para evitar activar la transición durante limpieza de escena o muerte del jugador.
    }
}
