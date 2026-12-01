using System.Collections;
using UnityEngine;

/// <summary>Llamas del motor de un estado visual de la nave (normal, dañado 1, dañado 2).</summary>
[System.Serializable]
public class LlamasEstado
{
    [Tooltip("Objeto padre que agrupa estas llamas (se activa solo en su estado).")]
    public GameObject raiz;
    public GameObject arriba1;
    public GameObject arriba2;
    public GameObject derecha;
    public GameObject izquierda;
}

public class ControlNave : MonoBehaviour
{
    [Header("Movimiento")]
    [SerializeField] private float velocidad = 5f;
    [Tooltip("Cámara usada para limitar el movimiento. Si está vacía se usa Camera.main.")]
    [SerializeField] private Camera camara;

    [Header("Dash / Boost")]
    [Tooltip("Distancia recorrida en el dash (~1/3 del ancho de pantalla = 6 unidades).")]
    [SerializeField] private float dashDistance = 6f;
    [Tooltip("Duración del desplazamiento del dash en segundos.")]
    [SerializeField] private float dashDuration = 0.12f;
    [Tooltip("Tiempo de enfriamiento entre dashes en segundos.")]
    [SerializeField] private float dashCooldown = 0.8f;
    [SerializeField] private DashElectricVFX dashVFX;

    [Header("Disparo")]
    [SerializeField] private GameObject proyectilPrefab;
    [SerializeField] private Transform puntoDisparo;
    [SerializeField] private float velocidadProyectil = 10f;
    [Tooltip("Cadencia base: segundos entre disparos mientras se mantiene pulsado.")]
    [SerializeField] private float tiempoEntreDisparos = 0.25f;

    [Header("Mejoras de arma (CapsulPistol)")]
    [Tooltip("0 = disparo simple, 1 = doble, 2 = doble + cadencia, 3 = triple + cadencia.")]
    [SerializeField, Range(0, 3)] private int nivelArma = 0;
    [Tooltip("Multiplicador del tiempo entre disparos a partir del nivel 2 (menor = más rápido).")]
    [SerializeField] private float multiplicadorCadenciaNivel2 = 0.6f;
    [Tooltip("Separación vertical entre las balas paralelas.")]
    [SerializeField] private float separacionBalas = 0.3f;
    [Tooltip("Ángulo (grados) de las balas laterales del disparo triple.")]
    [SerializeField] private float anguloDispersion = 8f;

    [Header("Plazma (Carga + Haz Instantáneo)")]
    [SerializeField] private GameObject laserPrefab;
    [Tooltip("Objeto visual LazerGun sobre la nave (visible solo cuando hay munición de plasma).")]
    [SerializeField] private GameObject lazerGun;
    [Tooltip("Punto de origen del láser (LazerPoint).")]
    [SerializeField] private Transform lazerPoint;
    [Tooltip("Efecto visual de carga acoplado a LazerPoint (p. ej. el objeto Plazma o un brillo).")]
    [SerializeField] private GameObject efectoCargaPlasma;
    [Tooltip("Disparos de láser que se obtienen al recoger Plazma (máx. 5).")]
    [SerializeField] private int municionPlasma = 5;
    [Tooltip("Daño perforante único que recibe cada enemigo/jefe atravesado por el haz.")]
    [SerializeField] private int danioPlasma = 18;
    [Tooltip("Segundos de carga brillante en LazerPoint antes de disparar el haz.")]
    [SerializeField] private float tiempoCargaPlasma = 0.25f;
    [Tooltip("Segundos que tarda el haz en desvanecerse en el mundo.")]
    [SerializeField] private float duracionHazPlasma = 0.25f;
    [Tooltip("Ventana inicial (segundos) durante la cual el núcleo visible del haz sigue aplicando daño único a enemigos que entren.")]
    [SerializeField] private float duracionActivaHaz = 0.14f;
    [Tooltip("Altura/grosor del haz en unidades de mundo.")]
    [SerializeField] private float grosorHazPlasma = 0.45f;
    [SerializeField] private float velocidadLaser = 25f;

    [Header("UI Barra de Láser (Lazer0 .. Lazer5)")]
    [Tooltip("Los 6 objetos de imagen dentro de LazerBar para 0, 1, 2, 3, 4 y 5 cargas.")]
    [SerializeField] private GameObject[] nivelesBarraLaser = new GameObject[6];

    [Header("Estados visuales: [0] Normal, [1] Dañado 1, [2] Dañado 2")]
    [SerializeField] private GameObject[] spritesBase = new GameObject[3];
    [SerializeField] private GameObject[] spritesDisparo = new GameObject[3];
    [SerializeField] private LlamasEstado[] llamas = new LlamasEstado[3];
    [Tooltip("Valor mínimo del input para considerar que hay movimiento en un eje.")]
    [SerializeField] private float umbralInput = 0.1f;
    [Tooltip("Fracción de vida (<=) a partir de la cual se muestra el estado Dañado 1.")]
    [SerializeField] private float umbralDanado1 = 0.6f;
    [Tooltip("Fracción de vida (<=) a partir de la cual se muestra el estado Dañado 2.")]
    [SerializeField] private float umbralDanado2 = 0.3f;

    [Header("Muerte")]
    [SerializeField] private GameObject bigExplosionPrefab;
    [SerializeField] private float duracionBigExplosion = 1.1f;

    private ControlesJuego controles;
    private float fireTimer = 0f;
    private float dashCooldownTimer = 0f;
    private bool estaHaciendoDash = false;
    private Coroutine rutinaDash;
    private int plasmaRestante = 0; // Munición de láser restante (0 = arma normal)
    private bool cargandoPlasma = false;
    private int hacesActivos = 0;
    private Coroutine rutinaCargaPlasma;
    private int estadoVisual = 0;
    private bool muerto = false;
    private Vector2 mitadTamano; // Mitad del tamaño de la nave (en unidades de mundo)

    private void Awake()
    {
        controles = new ControlesJuego();
        if (camara == null) camara = Camera.main;
        if (dashVFX == null) dashVFX = GetComponent<DashElectricVFX>();

        if (lazerGun == null)
        {
            Transform t = transform.Find("LazerGun");
            if (t != null) lazerGun = t.gameObject;
        }
        if (lazerPoint == null) lazerPoint = transform.Find("LazerPoint");
        if (efectoCargaPlasma == null)
        {
            Transform t = transform.Find("Plazma");
            if (t != null) efectoCargaPlasma = t.gameObject;
        }
        BuscarBarraLaserSiFalta();

        ResetearEstadoPlasma(reiniciarMunicion: true);
        CalcularTamano();
    }

    private void OnEnable()
    {
        controles.Jugador.Enable();
    }

    private void OnDisable()
    {
        controles.Jugador.Disable();
        DetenerDash();
        ResetearEstadoPlasma(reiniciarMunicion: false);
    }

    private void Start()
    {
        ResetearEstadoPlasma(reiniciarMunicion: true);

        GameManager gm = GameManager.Instancia;
        if (gm != null)
        {
            gm.OnVidaCambiada += AlCambiarVida;
            gm.OnJugadorMuerto += AlMorir;
            AlCambiarVida(gm.Vida);
        }
    }

    private void OnDestroy()
    {
        if (GameManager.Instancia != null)
        {
            GameManager.Instancia.OnVidaCambiada -= AlCambiarVida;
            GameManager.Instancia.OnJugadorMuerto -= AlMorir;
        }
        controles?.Dispose();
    }

    private void Update()
    {
        if (muerto || GameplayPauseAndInstructions.IsGameplayFrozen) return;

        Vector2 direccion = controles.Jugador.Movimiento.ReadValue<Vector2>();

        // Temporizador de enfriamiento del dash
        if (dashCooldownTimer > 0f) dashCooldownTimer -= Time.deltaTime;

        // Iniciar Dash con la acción Boost (Shift)
        if (controles.Jugador.Boost.WasPressedThisFrame() && !estaHaciendoDash && dashCooldownTimer <= 0f)
        {
            Vector2 dirDash = direccion.sqrMagnitude > (umbralInput * umbralInput)
                ? direccion.normalized
                : Vector2.right;
            rutinaDash = StartCoroutine(DashCoroutine(dirDash));
        }

        if (!estaHaciendoDash) MovimientoNave(direccion);

        LimitarAPantalla();

        // Disparo continuo y sprite de disparo mientras se mantiene presionado el botón
        bool disparando = controles.Jugador.Disparar.IsPressed();
        ActualizarSpriteNave(disparando || cargandoPlasma);
        ActualizarLlamas(direccion);

        fireTimer -= Time.deltaTime;
        if (disparando && fireTimer <= 0f && !cargandoPlasma)
        {
            Disparar();
            fireTimer = CadenciaActual();
        }
    }

    private void MovimientoNave(Vector2 direccion)
    {
        transform.Translate(direccion * velocidad * Time.deltaTime);
    }

    private IEnumerator DashCoroutine(Vector2 direccionDash)
    {
        estaHaciendoDash = true;
        dashCooldownTimer = dashCooldown;
        SoundEffectsManager.Instance?.PlayDash();

        float duracion = Mathf.Max(0.01f, dashDuration);
        float velocidadDash = dashDistance / duracion;
        float tiempoTranscurrido = 0f;

        dashVFX?.IniciarDash(duracion, ObtenerSpriteActivo, direccionDash);

        while (tiempoTranscurrido < duracion)
        {
            float dt = Time.deltaTime;
            if (tiempoTranscurrido + dt > duracion) dt = duracion - tiempoTranscurrido;

            transform.Translate(direccionDash * velocidadDash * dt);
            LimitarAPantalla();

            tiempoTranscurrido += Time.deltaTime;
            yield return null;
        }

        LimitarAPantalla();
        dashVFX?.FinalizarDash(ObtenerSpriteActivo);
        estaHaciendoDash = false;
        rutinaDash = null;
    }

    private void DetenerDash()
    {
        if (rutinaDash != null)
        {
            StopCoroutine(rutinaDash);
            rutinaDash = null;
        }
        estaHaciendoDash = false;
        dashVFX?.DetenerSpawning();
    }

    /// <summary>Devuelve el SpriteRenderer activo actual de la nave (normal/dañado y base/disparo).</summary>
    public SpriteRenderer ObtenerSpriteActivo()
    {
        GameObject disparo = Elemento(spritesDisparo, estadoVisual);
        if (disparo != null && disparo.activeInHierarchy)
        {
            SpriteRenderer srDisparo = disparo.GetComponent<SpriteRenderer>();
            if (srDisparo != null) return srDisparo;
        }

        GameObject baseObj = Elemento(spritesBase, estadoVisual);
        if (baseObj != null)
        {
            SpriteRenderer srBase = baseObj.GetComponent<SpriteRenderer>();
            if (srBase != null) return srBase;
        }

        return GetComponentInChildren<SpriteRenderer>();
    }

    // ---------------- Estados visuales ----------------

    // Calcula el estado visual a partir de la vida: 10-7 normal, 6-4 dañado 1, 3-1 dañado 2.
    private void AlCambiarVida(int vidaActual)
    {
        int max = GameManager.Instancia != null ? GameManager.Instancia.VidaMaxima : 10;
        float fraccion = max > 0 ? (float)vidaActual / max : 0f;

        if (fraccion <= umbralDanado2 + 0.001f) estadoVisual = 2;
        else if (fraccion <= umbralDanado1 + 0.001f) estadoVisual = 1;
        else estadoVisual = 0;
    }

    // Muestra solo el sprite del estado actual: base o disparo (TaxiShoot) mientras se mantiene Disparar.
    private void ActualizarSpriteNave(bool disparando)
    {
        for (int i = 0; i < 3; i++)
        {
            bool esEstado = i == estadoVisual;
            Activar(Elemento(spritesBase, i), esEstado && !disparando);
            Activar(Elemento(spritesDisparo, i), esEstado && disparando);
        }
    }

    // Activa solo las llamas del estado actual y de la dirección actual. En reposo, todas apagadas.
    private void ActualizarLlamas(Vector2 direccion)
    {
        bool arriba = direccion.y > umbralInput;
        bool derecha = direccion.x > umbralInput;
        bool izquierda = direccion.x < -umbralInput;

        for (int i = 0; i < llamas.Length; i++)
        {
            LlamasEstado l = llamas[i];
            if (l == null) continue;

            bool esEstado = i == estadoVisual;
            Activar(l.raiz, esEstado);
            if (!esEstado) continue;

            Activar(l.arriba1, arriba);
            Activar(l.arriba2, arriba);
            Activar(l.derecha, derecha);
            Activar(l.izquierda, izquierda);
        }
    }

    // ---------------- Disparo y armas ----------------

    // La cadencia es siempre la del arma normal actual (incluida la mejora de nivel 2).
    private float CadenciaActual()
    {
        return nivelArma >= 2 ? tiempoEntreDisparos * multiplicadorCadenciaNivel2 : tiempoEntreDisparos;
    }

    private void Disparar()
    {
        if (puntoDisparo == null) return;

        if (plasmaRestante > 0)
        {
            if (!cargandoPlasma) rutinaCargaPlasma = StartCoroutine(RutinaDisparoPlasma());
        }
        else
        {
            DispararBalas();
        }
    }

    private void DispararBalas()
    {
        if (proyectilPrefab == null) return;

        if (nivelArma >= 3)
        {
            // Triple: una recta y dos en abanico.
            CrearBala(0f, 0f);
            CrearBala(separacionBalas, anguloDispersion);
            CrearBala(-separacionBalas, -anguloDispersion);
        }
        else if (nivelArma >= 1)
        {
            // Doble: dos balas paralelas.
            CrearBala(separacionBalas * 0.5f, 0f);
            CrearBala(-separacionBalas * 0.5f, 0f);
        }
        else
        {
            CrearBala(0f, 0f);
        }
    }

    private void CrearBala(float desfaseY, float anguloGrados)
    {
        Vector3 pos = puntoDisparo.position + transform.up * desfaseY;
        Quaternion rot = puntoDisparo.rotation * Quaternion.Euler(0f, 0f, anguloGrados);
        GameObject proyectil = Instantiate(proyectilPrefab, pos, rot);

        Rigidbody2D rb = proyectil.GetComponent<Rigidbody2D>();
        if (rb != null) rb.linearVelocity = (Vector2)(rot * Vector3.right) * velocidadProyectil;
    }

    // Secuencia de disparo Plazma:
    // 1) Carga brillante en LazerPoint (~0.25 s, sigue a la nave mientras carga y evita dobles disparos).
    // 2) Instancia un HazPlazma independiente en el mundo (Y bloqueada aunque el jugador se mueva).
    // 3) HazPlazma aplica daño perforante único durante duracionActivaHaz (hitbox limitado al viewport) y se desvanece.
    private IEnumerator RutinaDisparoPlasma()
    {
        cargandoPlasma = true;
        ActualizarVisualesPlasma();

        Transform origenT = lazerPoint != null ? lazerPoint : puntoDisparo;

        // 1. Carga acoplada a LazerPoint
        if (efectoCargaPlasma != null && origenT != null)
        {
            efectoCargaPlasma.transform.position = origenT.position;
            Activar(efectoCargaPlasma, true);
            Animator an = efectoCargaPlasma.GetComponent<Animator>();
            if (an != null) an.Play(0, 0, 0f);
        }

        float tCarga = 0f;
        while (tCarga < tiempoCargaPlasma)
        {
            if (muerto)
            {
                ResetearEstadoPlasma(reiniciarMunicion: false);
                yield break;
            }
            if (efectoCargaPlasma != null && origenT != null)
                efectoCargaPlasma.transform.position = origenT.position;

            tCarga += Time.deltaTime;
            yield return null;
        }

        Activar(efectoCargaPlasma, false);

        // 2. Consumir 1 carga y actualizar LazerBar
        plasmaRestante = Mathf.Max(0, plasmaRestante - 1);
        ActualizarBarraLaserUI();

        // 3. Crear haz independiente en coordenadas de mundo (sobrevive incluso si la nave muere después)
        Vector3 origen = origenT != null ? origenT.position : transform.position;
        Sprite spriteHaz = null;
        int sortingOrder = 6;
        if (laserPrefab != null)
        {
            SpriteRenderer prefabSR = laserPrefab.GetComponent<SpriteRenderer>();
            if (prefabSR != null)
            {
                spriteHaz = prefabSR.sprite;
                sortingOrder = prefabSR.sortingOrder;
            }
        }

        hacesActivos++;
        SoundEffectsManager.Instance?.PlayLazerGun();
        GameObject hazGO = new GameObject("HazPlazma_Mundo");
        HazPlazma haz = hazGO.AddComponent<HazPlazma>();
        haz.Iniciar(
            origen,
            grosorHazPlasma,
            duracionHazPlasma,
            duracionActivaHaz,
            danioPlasma,
            camara,
            spriteHaz,
            sortingOrder,
            alTerminar: () =>
            {
                hacesActivos = Mathf.Max(0, hacesActivos - 1);
                if (this != null) ActualizarVisualesPlasma();
            });

        // Reinicia el temporizador de disparo para respetar la cadencia normal tras soltar el haz
        fireTimer = CadenciaActual();
        cargandoPlasma = false;
        rutinaCargaPlasma = null;
        ActualizarVisualesPlasma();
    }

    /// <summary>Llamado por PowerUp (Plazma): carga la munición del láser perforante a 5.</summary>
    public void ActivarPlasma()
    {
        int maxBarra = (nivelesBarraLaser != null && nivelesBarraLaser.Length > 0)
            ? nivelesBarraLaser.Length - 1
            : municionPlasma;
        plasmaRestante = Mathf.Clamp(municionPlasma, 0, maxBarra);
        ActualizarVisualesPlasma();
    }

    // Restablece de forma segura el estado de carga y visibilidad de LazerGun / efectoCargaPlasma.
    private void ResetearEstadoPlasma(bool reiniciarMunicion)
    {
        if (rutinaCargaPlasma != null)
        {
            StopCoroutine(rutinaCargaPlasma);
            rutinaCargaPlasma = null;
        }
        cargandoPlasma = false;
        hacesActivos = 0;
        if (reiniciarMunicion) plasmaRestante = 0;

        Activar(efectoCargaPlasma, false);
        Activar(lazerGun, false);
        ActualizarBarraLaserUI();
    }

    private void ActualizarVisualesPlasma()
    {
        // LazerGun permanece visible mientras quede munición, esté cargando o siga activo el último haz.
        bool mostrarArma = !muerto && (plasmaRestante > 0 || cargandoPlasma || hacesActivos > 0);
        Activar(lazerGun, mostrarArma);
        ActualizarBarraLaserUI();
    }

    private void ActualizarBarraLaserUI()
    {
        if (!gameObject.scene.isLoaded) return;

        BuscarBarraLaserSiFalta();
        if (nivelesBarraLaser == null || nivelesBarraLaser.Length == 0) return;

        int indiceActivo = Mathf.Clamp(plasmaRestante, 0, nivelesBarraLaser.Length - 1);
        for (int i = 0; i < nivelesBarraLaser.Length; i++)
        {
            Activar(nivelesBarraLaser[i], i == indiceActivo);
        }
    }

    private void BuscarBarraLaserSiFalta()
    {
        if (!Application.isPlaying || !gameObject.scene.isLoaded || !gameObject.activeInHierarchy) return;
        if (nivelesBarraLaser != null && nivelesBarraLaser.Length > 0 && nivelesBarraLaser[0] != null) return;

        GameObject barra = GameObject.Find("LazerBar");
        if (barra == null) return;

        nivelesBarraLaser = new GameObject[6];
        for (int i = 0; i < 6; i++)
        {
            Transform t = barra.transform.Find("Lazer" + i);
            if (t != null) nivelesBarraLaser[i] = t.gameObject;
        }
    }

    /// <summary>Llamado por PowerUp (CapsulPistol): sube un nivel de arma (máx. 3).</summary>
    public void SubirNivelArma()
    {
        nivelArma = Mathf.Min(3, nivelArma + 1);
    }

    // ---------------- Daño y muerte ----------------

    // Llamado por MisilBehaviour (SendMessage) cuando un misil enemigo impacta.
    public void RecibirDanio(int cantidad)
    {
        if (muerto) return;
        if (GameManager.Instancia != null) GameManager.Instancia.RecibirDanio(cantidad);
    }

    // La vida llegó a 0: gran explosión en la posición del jugador, y la nave desaparece
    // hasta que el GameManager reinicie la escena.
    private void AlMorir()
    {
        if (muerto) return;
        muerto = true;

        Efectos.Crear(bigExplosionPrefab, transform.position, duracionBigExplosion);
        DetenerDash();
        ResetearEstadoPlasma(reiniciarMunicion: true);

        for (int i = 0; i < 3; i++)
        {
            Activar(Elemento(spritesBase, i), false);
            Activar(Elemento(spritesDisparo, i), false);
            if (llamas[i] != null) Activar(llamas[i].raiz, false);
        }

        Collider2D col = GetComponent<Collider2D>();
        if (col != null) col.enabled = false;
    }

    // ---------------- Utilidades ----------------

    // Mantiene a la nave dentro del viewport de la cámara (que avanza con el scroll).
    private void LimitarAPantalla()
    {
        if (camara == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        Vector3 pos = transform.position;
        pos.x = Mathf.Clamp(pos.x, min.x + mitadTamano.x, max.x - mitadTamano.x);
        pos.y = Mathf.Clamp(pos.y, min.y + mitadTamano.y, max.y - mitadTamano.y);
        transform.position = pos;
    }

    // Calcula el tamaño de la nave a partir de su collider (o sus sprites hijos).
    private void CalcularTamano()
    {
        Collider2D col = GetComponent<Collider2D>();
        if (col != null)
        {
            mitadTamano = col.bounds.extents;
            return;
        }
        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>();
        if (sr != null) mitadTamano = sr.bounds.extents;
    }

    private static GameObject Elemento(GameObject[] lista, int i)
    {
        return lista != null && i < lista.Length ? lista[i] : null;
    }

    private static void Activar(GameObject go, bool activo)
    {
        if (go != null && go.activeSelf != activo) go.SetActive(activo);
    }
}
