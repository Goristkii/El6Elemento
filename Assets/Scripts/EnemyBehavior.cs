using System;
using UnityEngine;

public class EnemyBehavior : MonoBehaviour
{
    [Header("Movimiento")]
    [Tooltip("Velocidad horizontal al entrar en pantalla.")]
    [SerializeField] private float velocidad = 4f;
    [Tooltip("Rango de posición horizontal (viewport 0-1) donde se detiene cada enemigo respecto a la cámara.")]
    [SerializeField] private Vector2 rangoViewportX = new Vector2(0.6f, 0.9f);

    [Header("Seguimiento del jugador (eje Y)")]
    [SerializeField] private Transform jugador;
    [Tooltip("Cuanto mayor, más rápido sigue la Y del jugador (Lerp).")]
    [SerializeField] private float suavizadoSeguimiento = 2.5f;
    [Tooltip("Velocidad vertical máxima.")]
    [SerializeField] private float velocidadMaxY = 5f;
    [Tooltip("Desfase aleatorio respecto a la Y del jugador para que no se apilen.")]
    [SerializeField] private float desfaseYMax = 1.2f;
    [SerializeField] private float margenVertical = 0.8f;

    [Header("Disparo")]
    [SerializeField] private GameObject proyectilPrefab;
    [SerializeField] private Transform puntoDisparo;
    [SerializeField] private float velocidadProyectil = 12f;
    [Tooltip("Segundos entre disparos.")]
    [SerializeField] private float tiempoDisparo = 1f;

    [Header("Salud")]
    [Tooltip("Puntos de vida del enemigo. Las balas normales del jugador hacen 1 de daño. Súbela para enemigos más duros.")]
    [SerializeField] private int salud = 2;
    [Tooltip("Puntos que se suman al derrotarlo.")]
    [SerializeField] private int puntos = 10;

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

    private float refrescoDisparo;
    private float viewportXObjetivo;
    private float desfaseY;
    private float factorSeguimiento;
    private bool derrotado;
    private Camera camara;

    /// <summary>Se lanza cuando el enemigo desaparece (derrotado o escapado).</summary>
    public event Action AlEliminarse;

    /// <summary>Permite al spawner pasar la referencia del jugador (un prefab no puede guardar objetos de escena).</summary>
    public void Inicializar(Transform objetivo)
    {
        jugador = objetivo;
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
        factorSeguimiento = UnityEngine.Random.Range(0.8f, 1.2f);

        // Contador a 0 (el original lo ponía en 6 y disparaba en el primer frame).
        // Pequeño retraso aleatorio para que los enemigos no disparen todos a la vez.
        refrescoDisparo = -UnityEngine.Random.Range(0f, 0.5f);
    }

    private void Update()
    {
        if (camara == null) return;

        MoverHorizontal();
        SeguirJugadorY();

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

    // Entra volando desde la derecha y se queda a una distancia fija (en pantalla) del borde derecho.
    // Como el objetivo está en coordenadas de viewport, el enemigo acompaña al scroll de la cámara.
    private void MoverHorizontal()
    {
        float objetivoX = camara.ViewportToWorldPoint(new Vector3(viewportXObjetivo, 0.5f, -camara.transform.position.z)).x;
        Vector3 pos = transform.position;
        pos.x = Mathf.MoveTowards(pos.x, objetivoX, velocidad * Time.deltaTime);
        transform.position = pos;
    }

    // Sigue la Y del jugador con suavizado (Lerp) y velocidad vertical limitada.
    private void SeguirJugadorY()
    {
        if (jugador == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        float objetivoY = Mathf.Clamp(jugador.position.y + desfaseY, min.y + margenVertical, max.y - margenVertical);
        float nuevaY = Mathf.Lerp(transform.position.y, objetivoY, suavizadoSeguimiento * factorSeguimiento * Time.deltaTime);
        float delta = Mathf.Clamp(nuevaY - transform.position.y, -velocidadMaxY * Time.deltaTime, velocidadMaxY * Time.deltaTime);

        Vector3 pos = transform.position;
        pos.y += delta;
        transform.position = pos;
    }

    private void Disparar()
    {
        if (proyectilPrefab == null || puntoDisparo == null) return;

        GameObject proyectil = Instantiate(proyectilPrefab, puntoDisparo.position, puntoDisparo.rotation);
        Rigidbody2D rb = proyectil.GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.linearVelocity = Vector2.left * velocidadProyectil;
        }
    }

    /// <summary>Llamado por los misiles del jugador. El enemigo solo muere cuando su salud llega a 0.</summary>
    public void RecibirDanio(int cantidad)
    {
        if (derrotado) return;
        salud -= cantidad;
        if (salud <= 0) Morir();
    }

    /// <summary>Derrota al enemigo: explosión, puntuación, posible drop y destrucción.</summary>
    public void Morir()
    {
        if (derrotado) return;
        derrotado = true;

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

    private void OnDestroy()
    {
        // Al descargar la escena o cerrar el juego no contabilizamos nada.
        if (!gameObject.scene.isLoaded) return;

        AlEliminarse?.Invoke();
        if (GameManager.Instancia != null)
        {
            GameManager.Instancia.RegistrarEnemigoResuelto(derrotado);
        }
    }
}
