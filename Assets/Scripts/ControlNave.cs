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

    [Header("Plazma (láser perforante)")]
    [SerializeField] private GameObject laserPrefab;
    [Tooltip("Disparos de láser que se obtienen al recoger Plazma.")]
    [SerializeField] private int municionPlasma = 5;
    [SerializeField] private float velocidadLaser = 25f;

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
    private int plasmaRestante = 0; // Munición de láser restante (0 = arma normal)
    private int estadoVisual = 0;
    private bool muerto = false;
    private Vector2 mitadTamano; // Mitad del tamaño de la nave (en unidades de mundo)

    private void Awake()
    {
        controles = new ControlesJuego();
        if (camara == null) camara = Camera.main;
        CalcularTamano();
    }

    private void OnEnable()
    {
        controles.Jugador.Enable();
    }

    private void OnDisable()
    {
        controles.Jugador.Disable();
        estaHaciendoDash = false;
    }

    private void Start()
    {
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
        if (muerto) return;

        Vector2 direccion = controles.Jugador.Movimiento.ReadValue<Vector2>();

        // Temporizador de enfriamiento del dash
        if (dashCooldownTimer > 0f) dashCooldownTimer -= Time.deltaTime;

        // Iniciar Dash con la acción Boost (Shift)
        if (controles.Jugador.Boost.WasPressedThisFrame() && !estaHaciendoDash && dashCooldownTimer <= 0f)
        {
            Vector2 dirDash = direccion.sqrMagnitude > (umbralInput * umbralInput)
                ? direccion.normalized
                : Vector2.right;
            StartCoroutine(DashCoroutine(dirDash));
        }

        if (!estaHaciendoDash) MovimientoNave(direccion);

        LimitarAPantalla();

        // Disparo continuo y sprite de disparo mientras se mantiene presionado el botón
        bool disparando = controles.Jugador.Disparar.IsPressed();
        ActualizarSpriteNave(disparando);
        ActualizarLlamas(direccion);

        fireTimer -= Time.deltaTime;
        if (disparando && fireTimer <= 0f)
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

        float duracion = Mathf.Max(0.01f, dashDuration);
        float velocidadDash = dashDistance / duracion;
        float tiempoTranscurrido = 0f;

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
        estaHaciendoDash = false;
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

        if (plasmaRestante > 0) DispararLaser();
        else DispararBalas();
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

    private void DispararLaser()
    {
        if (laserPrefab == null) return;

        plasmaRestante--; // Cada disparo consume 1 de munición; al llegar a 0 se vuelve al arma normal
        GameObject laser = Instantiate(laserPrefab, puntoDisparo.position, puntoDisparo.rotation);
        Rigidbody2D rb = laser.GetComponent<Rigidbody2D>();
        if (rb != null) rb.linearVelocity = (Vector2)transform.right * velocidadLaser;
    }

    /// <summary>Llamado por PowerUp (Plazma): carga la munición del láser perforante.</summary>
    public void ActivarPlasma()
    {
        plasmaRestante = municionPlasma; // Recoger otra Plazma recarga a 5, no acumula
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
