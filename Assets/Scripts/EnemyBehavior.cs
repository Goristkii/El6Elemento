using System;
using System.Collections;
using UnityEngine;

public enum PatronMovimiento
{
    SeguirJugador,     // Ciclo intermitente suave (ease-in/ease-out): quieto en Y -> desliza a Y del jugador -> quieto (Police Car)
    MantenerPosicion,  // Entra y se queda quieto en Y (SWATHoverVan)
    OndaSeno           // Sigue rápido la Y del jugador con oscilación senoidal legible (MangaloreRaider)
}

public enum PatronDisparo
{
    Recto,           // Una bala hacia la izquierda
    Abanico,         // Varias balas en abanico (centro recto, laterales en ángulo)
    RafagaApuntada   // Ráfaga de balas dirigidas a la posición del jugador en el momento de disparar
}

public class EnemyBehavior : MonoBehaviour, IDanable
{
    [Header("Movimiento")]
    [Tooltip("Velocidad horizontal al entrar en pantalla.")]
    [SerializeField] private float velocidad = 4f;
    [Tooltip("Rango de posición horizontal (viewport 0-1) donde se detiene cada enemigo respecto a la cámara.")]
    [SerializeField] private Vector2 rangoViewportX = new Vector2(0.6f, 0.9f);
    [SerializeField] private PatronMovimiento patronMovimiento = PatronMovimiento.SeguirJugador;

    [Header("Seguimiento del jugador (eje Y)")]
    [SerializeField] private Transform jugador;
    [Tooltip("Cuanto mayor, más rápido sigue la Y del jugador (Lerp en OndaSeno).")]
    [SerializeField] private float suavizadoSeguimiento = 4f;
    [Tooltip("Velocidad vertical máxima de referencia.")]
    [SerializeField] private float velocidadMaxY = 6f;
    [Tooltip("Desfase vertical aleatorio (±) respecto al jugador para que los enemigos no se apilen.")]
    [SerializeField] private float desfaseYMax = 0.5f;
    [Tooltip("Margen respecto al borde inferior de la cámara.")]
    [SerializeField] private float margenVertical = 0.9f;
    [Tooltip("Margen respecto al borde superior de la cámara (deja espacio para la barra de vida superior).")]
    [SerializeField] private float margenSuperior = 1.55f;

    [Header("Seguimiento intermitente suave (Police Car)")]
    [Tooltip("Segundos (mín, máx) que permanece completamente quieto en Y antes de reposicionarse.")]
    [SerializeField] private Vector2 tiempoEstaticoRango = new Vector2(1.2f, 1.8f);
    [Tooltip("Duración (segundos) del desplazamiento suave ease-in/ease-out hacia la nueva Y.")]
    [SerializeField] private float duracionMovimientoY = 0.9f;

    [Header("Onda senoidal + seguimiento rápido (MangaloreRaider)")]
    [Tooltip("Amplitud de la oscilación senoidal (editable en Inspector).")]
    [SerializeField] private float amplitudOnda = 1.15f;
    [Tooltip("Radianes por segundo de la oscilación.")]
    [SerializeField] private float frecuenciaOnda = 2.8f;

    [Header("Disparo")]
    [SerializeField] private GameObject proyectilPrefab;
    [SerializeField] private Transform puntoDisparo;
    [SerializeField] private float velocidadProyectil = 12f;
    [Tooltip("Segundos entre disparos (o entre ráfagas).")]
    [SerializeField] private float tiempoDisparo = 1f;
    [SerializeField] private PatronDisparo patronDisparo = PatronDisparo.Recto;
    [Tooltip("Abanico: número de balas.")]
    [SerializeField] private int balasAbanico = 3;
    [Tooltip("Abanico: ángulo (grados) entre balas consecutivas.")]
    [SerializeField] private float anguloAbanico = 18f;
    [Tooltip("Ráfaga apuntada: número de balas.")]
    [SerializeField] private int balasRafaga = 3;
    [SerializeField] private float intervaloRafaga = 0.12f;

    [Header("Salud y Barra Superior")]
    [Tooltip("Puntos de vida del enemigo. Las balas normales del jugador hacen 1 de daño.")]
    [SerializeField] private int salud = 2;
    [Tooltip("Puntos que se suman al derrotarlo.")]
    [SerializeField] private int puntos = 10;
    [Tooltip("Objeto raíz de la barra de vida superior (se oculta al inicio y aparece al recibir daño).")]
    [SerializeField] private GameObject barraSaludRaiz;
    [Tooltip("Transform del pivote izquierdo del relleno rojo (se escala en X según salud/saludMax).")]
    [SerializeField] private Transform barraSaludRelleno;

    [Header("Daño por contacto con el jugador")]
    [SerializeField] private int danioContacto = 1;
    [SerializeField] private float cooldownContacto = 1f;

    [Header("Explosión")]
    [SerializeField] private GameObject explosionPrefab;
    [Tooltip("Segundos que dura la animación de la explosión antes de destruirse.")]
    [SerializeField] private float duracionExplosion = 0.4f;

    [Header("Drops (solo al ser derrotado)")]
    [SerializeField] private GameObject heramientaPrefab;
    [Range(0f, 1f)] [SerializeField] private float probHeramienta = 0.10f;
    [SerializeField] private GameObject plazmaPrefab;
    [Range(0f, 1f)] [SerializeField] private float probPlazma = 0.05f;

    [Header("Limpieza")]
    [Tooltip("Distancia fuera del borde izquierdo de la cámara a partir de la cual el enemigo se elimina.")]
    [SerializeField] private float margenDespawn = 3f;

    private int saludMax;
    private float refrescoDisparo;
    private float viewportXObjetivo;
    private float desfaseY;
    private float factorSeguimiento;
    private float baseY;
    private float faseOnda;
    private float tiempoVida;
    private float proximoContacto;
    private bool derrotado;
    private bool contarParaOleada = true;
    private Camera camara;

    // Estado del ciclo intermitente suave (Police Car)
    private bool moviendoEnY = false;
    private float timerCicloY = 0f;
    private float inicioCicloY = 0f;
    private float objetivoCicloY = 0f;
    private float duracionCicloActualY = 0.9f;

    /// <summary>Se lanza cuando el enemigo desaparece (derrotado o escapado).</summary>
    public event Action AlEliminarse;

    /// <summary>Permite al spawner pasar la referencia del jugador (un prefab no puede guardar objetos de escena).</summary>
    public void Inicializar(Transform objetivo)
    {
        jugador = objetivo;
    }

    /// <summary>Los refuerzos del jefe no cuentan para el contador de la oleada.</summary>
    public void MarcarComoRefuerzo()
    {
        contarParaOleada = false;
    }

    private void Awake()
    {
        saludMax = Mathf.Max(1, salud);

        if (barraSaludRaiz == null)
        {
            Transform hb = transform.Find("HealthBar");
            if (hb != null) barraSaludRaiz = hb.gameObject;
        }
        if (barraSaludRelleno == null)
        {
            Transform t = transform.Find("HealthBar/FillPivot");
            if (t != null) barraSaludRelleno = t;
        }

        // Ocultamos la barra por defecto para reducir ruido visual; aparecerá al primer impacto.
        if (barraSaludRaiz != null) barraSaludRaiz.SetActive(false);
        ActualizarBarraSalud();
    }

    private void Start()
    {
        camara = Camera.main;
        if (jugador == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Nave");
            if (p != null) jugador = p.transform;
        }

        viewportXObjetivo = UnityEngine.Random.Range(rangoViewportX.x, rangoViewportX.y);
        desfaseY = UnityEngine.Random.Range(-desfaseYMax, desfaseYMax);
        factorSeguimiento = UnityEngine.Random.Range(0.9f, 1.15f);
        faseOnda = UnityEngine.Random.Range(0f, Mathf.PI * 2f);

        if (camara != null)
        {
            GetLimitesY(out float minY, out float maxY);
            Vector3 pos = transform.position;
            pos.y = Mathf.Clamp(pos.y, minY, maxY);
            transform.position = pos;
        }
        baseY = transform.position.y;

        // Empieza el ciclo intermitente manteniendo la posición Y estática durante tiempoEstaticoRango.
        moviendoEnY = false;
        timerCicloY = UnityEngine.Random.Range(tiempoEstaticoRango.x, tiempoEstaticoRango.y);

        // Pequeño retraso aleatorio para que los enemigos no disparen todos a la vez.
        refrescoDisparo = -UnityEngine.Random.Range(0f, 0.5f);
    }

    private void Update()
    {
        if (camara == null) return;
        tiempoVida += Time.deltaTime;

        MoverHorizontal();
        switch (patronMovimiento)
        {
            case PatronMovimiento.SeguirJugador: SeguirJugadorIntermitenteY(); break;
            case PatronMovimiento.MantenerPosicion: MantenerY(); break;
            case PatronMovimiento.OndaSeno: OndaY(); break;
        }

        float bordeIzq = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).x;
        if (transform.position.x < bordeIzq - margenDespawn)
        {
            Destroy(gameObject);
            return;
        }

        // El temporizador solo avanza mientras el enemigo es visible: no dispara fuera de pantalla.
        if (camara.WorldToViewportPoint(transform.position).x > 1f) return;

        refrescoDisparo += Time.deltaTime;
        if (refrescoDisparo >= tiempoDisparo)
        {
            Disparar();
            refrescoDisparo = 0f;
        }
    }

    // Límites verticales seguros: margenVertical abajo y margenSuperior arriba para que la barra de vida no se corte.
    private void GetLimitesY(out float minY, out float maxY)
    {
        minY = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).y + margenVertical;
        maxY = camara.ViewportToWorldPoint(new Vector3(0f, 1f, -camara.transform.position.z)).y - margenSuperior;
        if (maxY < minY)
        {
            float medio = (minY + maxY) * 0.5f;
            minY = medio;
            maxY = medio;
        }
    }

    // Entra volando desde la derecha y se queda a una distancia fija (en pantalla) del borde derecho.
    private void MoverHorizontal()
    {
        float objetivoX = camara.ViewportToWorldPoint(new Vector3(viewportXObjetivo, 0.5f, -camara.transform.position.z)).x;
        Vector3 pos = transform.position;
        pos.x = Mathf.MoveTowards(pos.x, objetivoX, velocidad * Time.deltaTime);
        transform.position = pos;
    }

    // Ciclo intermitente suave (Police Car):
    // 1) Permanece completamente estático en Y durante tiempoEstaticoRango (1.2-1.8 s).
    // 2) Captura una instantánea de la Y del jugador + desfase aleatorio (±desfaseYMax) y se desliza suavemente
    //    con Mathf.SmoothStep (aceleración y frenado suaves, sin tirones) hasta detenerse de nuevo.
    private void SeguirJugadorIntermitenteY()
    {
        if (jugador == null) return;

        GetLimitesY(out float minY, out float maxY);

        if (!moviendoEnY)
        {
            timerCicloY -= Time.deltaTime;
            if (timerCicloY <= 0f)
            {
                inicioCicloY = transform.position.y;
                float offsetAleatorio = UnityEngine.Random.Range(-desfaseYMax, desfaseYMax);
                objetivoCicloY = Mathf.Clamp(jugador.position.y + offsetAleatorio, minY, maxY);

                // Si ya está prácticamente en la Y objetivo, vuelve a esperar sin hacer micro-tirones.
                if (Mathf.Abs(objetivoCicloY - inicioCicloY) <= 0.1f)
                {
                    timerCicloY = UnityEngine.Random.Range(tiempoEstaticoRango.x, tiempoEstaticoRango.y);
                    return;
                }

                duracionCicloActualY = Mathf.Max(0.2f, duracionMovimientoY);
                timerCicloY = 0f;
                moviendoEnY = true;
            }
        }
        else
        {
            timerCicloY += Time.deltaTime;
            float t = Mathf.Clamp01(timerCicloY / duracionCicloActualY);

            Vector3 pos = transform.position;
            pos.y = Mathf.Clamp(Mathf.SmoothStep(inicioCicloY, objetivoCicloY, t), minY, maxY);
            transform.position = pos;

            if (t >= 1f)
            {
                moviendoEnY = false;
                timerCicloY = UnityEngine.Random.Range(tiempoEstaticoRango.x, tiempoEstaticoRango.y);
            }
        }
    }

    // Mantiene la Y con la que apareció (respetando el margen superior de la barra de vida).
    private void MantenerY()
    {
        GetLimitesY(out float minY, out float maxY);
        Vector3 pos = transform.position;
        pos.y = Mathf.Clamp(pos.y, minY, maxY);
        transform.position = pos;
    }

    // MangaloreRaider: sigue rápido la Y del jugador mientras aplica una onda senoidal claramente legible (~1.15),
    // manteniendo siempre la nave y su barra de vida dentro de los límites de la cámara.
    private void OndaY()
    {
        GetLimitesY(out float minY, out float maxY);

        float ampEfectiva = Mathf.Min(amplitudOnda, (maxY - minY) * 0.5f);
        float baseMin = minY + ampEfectiva;
        float baseMax = maxY - ampEfectiva;

        if (jugador != null)
        {
            float objetivoY = Mathf.Clamp(jugador.position.y + desfaseY * 0.4f, baseMin, baseMax);
            baseY = Mathf.Lerp(baseY, objetivoY, suavizadoSeguimiento * factorSeguimiento * Time.deltaTime);
        }
        else
        {
            baseY = Mathf.Clamp(baseY, baseMin, baseMax);
        }

        Vector3 pos = transform.position;
        float onda = Mathf.Sin(tiempoVida * frecuenciaOnda + faseOnda) * ampEfectiva;
        pos.y = Mathf.Clamp(baseY + onda, minY, maxY);
        transform.position = pos;
    }

    // ---------------- Disparo ----------------

    private void Disparar()
    {
        if (proyectilPrefab == null || puntoDisparo == null) return;

        switch (patronDisparo)
        {
            case PatronDisparo.Recto:
                LanzarBala(Vector2.left);
                break;

            case PatronDisparo.Abanico:
                int n = Mathf.Max(1, balasAbanico);
                for (int i = 0; i < n; i++)
                {
                    float angulo = (i - (n - 1) * 0.5f) * anguloAbanico; // 3 balas: -a, 0, +a
                    LanzarBala(Rotar(Vector2.left, angulo));
                }
                break;

            case PatronDisparo.RafagaApuntada:
                StartCoroutine(RafagaApuntada());
                break;
        }
    }

    private IEnumerator RafagaApuntada()
    {
        for (int i = 0; i < Mathf.Max(1, balasRafaga); i++)
        {
            if (puntoDisparo == null) yield break;
            LanzarBala(DireccionAlJugador());
            yield return new WaitForSeconds(intervaloRafaga);
        }
    }

    // Dirección hacia la posición actual del jugador (sin disparar hacia atrás).
    private Vector2 DireccionAlJugador()
    {
        if (jugador == null) return Vector2.left;
        Vector2 dir = (jugador.position - puntoDisparo.position);
        if (dir.sqrMagnitude < 0.01f) return Vector2.left;
        dir.Normalize();
        if (dir.x > -0.25f) dir = new Vector2(-0.25f, Mathf.Sign(dir.y == 0f ? 1f : dir.y)).normalized;
        return dir;
    }

    private void LanzarBala(Vector2 direccion)
    {
        MisilBehaviour.Disparar(proyectilPrefab, puntoDisparo.position, direccion, velocidadProyectil);
    }

    private static Vector2 Rotar(Vector2 v, float grados)
    {
        return (Vector2)(Quaternion.Euler(0f, 0f, grados) * (Vector3)v);
    }

    // ---------------- Daño, barra de salud y muerte ----------------

    /// <summary>Llamado por los misiles o el láser del jugador. El enemigo solo muere cuando su salud llega a 0.</summary>
    public void RecibirDanio(int cantidad)
    {
        if (derrotado || cantidad <= 0) return;
        salud = Mathf.Max(0, salud - cantidad);

        if (barraSaludRaiz != null && !barraSaludRaiz.activeSelf && salud > 0)
        {
            barraSaludRaiz.SetActive(true);
        }
        ActualizarBarraSalud();

        if (salud <= 0) Morir();
    }

    private void ActualizarBarraSalud()
    {
        if (barraSaludRelleno == null) return;
        float fraccion = saludMax > 0 ? Mathf.Clamp01((float)salud / saludMax) : 0f;
        barraSaludRelleno.localScale = new Vector3(fraccion, 1f, 1f);
    }

    /// <summary>Derrota al enemigo: explosión, puntuación, posible drop y destrucción.</summary>
    public void Morir()
    {
        if (derrotado) return;
        derrotado = true;

        SoundEffectsManager.Instance?.PlayBaseEnemyExplosion();
        Efectos.Crear(explosionPrefab, transform.position, duracionExplosion);
        if (GameManager.Instancia != null) GameManager.Instancia.SumarPuntuacion(puntos);
        SoltarDrop();

        Destroy(gameObject);
    }

    // Una sola tirada: [0, probHeramienta) -> Heramienta; [probHeramienta, probHeramienta+probPlazma) -> Plazma.
    private void SoltarDrop()
    {
        float r = UnityEngine.Random.value;
        if (r < probHeramienta)
        {
            if (heramientaPrefab != null) Instantiate(heramientaPrefab, transform.position, Quaternion.identity);
        }
        else if (r < probHeramienta + probPlazma)
        {
            if (plazmaPrefab != null) Instantiate(plazmaPrefab, transform.position, Quaternion.identity);
        }
    }

    // Daño por contacto con el jugador (con cooldown). El enemigo no se destruye al chocar.
    private void OnTriggerStay2D(Collider2D other)
    {
        if (derrotado || !other.CompareTag("Nave")) return;
        if (Time.time < proximoContacto) return;

        proximoContacto = Time.time + cooldownContacto;
        other.SendMessage("RecibirDanio", danioContacto, SendMessageOptions.DontRequireReceiver);
    }

    private void OnDestroy()
    {
        // Al descargar la escena o cerrar el juego no contabilizamos nada.
        if (!gameObject.scene.isLoaded) return;

        AlEliminarse?.Invoke();
        if (contarParaOleada && GameManager.Instancia != null)
        {
            GameManager.Instancia.RegistrarEnemigoResuelto(derrotado);
        }
    }
}
