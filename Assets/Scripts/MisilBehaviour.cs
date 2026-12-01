using UnityEngine;

public class MisilBehaviour : MonoBehaviour
{
    public enum Propietario { Jugador, Enemigo }

    [Tooltip("Quién dispara este misil. Define a qué puede impactar.")]
    [SerializeField] private Propietario propietario = Propietario.Jugador;
    [SerializeField] private float misilTime = 3f;
    [Tooltip("Daño que inflige: a los enemigos (misil del jugador) o al jugador (misil enemigo).")]
    [SerializeField] private int danio = 1;
    [Tooltip("Si está activo, el misil atraviesa a los enemigos sin destruirse (láser de plasma).")]
    [SerializeField] private bool perforante = false;

    [Header("Dirección (misiles enemigos)")]
    [Tooltip("Hacia dónde mira el sprite sin rotar. Al lanzar, se rota para apuntar en la dirección de vuelo.")]
    [SerializeField] private Vector2 orientacionSprite = Vector2.left;
    [SerializeField] private bool rotarHaciaDireccion = true;

    [Header("Homing suave (opcional)")]
    [Tooltip("Giro máximo hacia el objetivo en grados por segundo. 0 = sin homing.")]
    [SerializeField] private float homingStrength = 0f;
    [Tooltip("Segundos que dura el homing; después el misil vuela recto.")]
    [SerializeField] private float homingDuration = 0f;

    private float shootedTime = 0f;
    private Rigidbody2D rb;
    private Transform objetivo;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    /// <summary>Instancia un proyectil y lo lanza en cualquier dirección Vector2.</summary>
    public static MisilBehaviour Disparar(GameObject prefab, Vector3 posicion, Vector2 direccion, float velocidad, Transform objetivo = null)
    {
        if (prefab == null) return null;
        GameObject go = Instantiate(prefab, posicion, Quaternion.identity);
        MisilBehaviour m = go.GetComponent<MisilBehaviour>();
        if (m != null) m.Lanzar(direccion, velocidad, objetivo);
        else
        {
            Rigidbody2D r = go.GetComponent<Rigidbody2D>();
            if (r != null) r.linearVelocity = direccion.normalized * velocidad;
        }
        return m;
    }

    /// <summary>Lanza el misil en la dirección indicada. 'objetivo' solo se usa si el prefab tiene homing.</summary>
    public void Lanzar(Vector2 direccion, float velocidad, Transform objetivo = null)
    {
        if (rb == null) rb = GetComponent<Rigidbody2D>();
        direccion = direccion.sqrMagnitude > 0.0001f ? direccion.normalized : Vector2.left;
        this.objetivo = objetivo;

        if (rb != null) rb.linearVelocity = direccion * velocidad;
        if (rotarHaciaDireccion) transform.rotation = Quaternion.FromToRotation(orientacionSprite, direccion);
    }

    private void Update()
    {
        shootedTime += Time.deltaTime;
        if (shootedTime >= misilTime)
        {
            DestroyMisil();
            return;
        }

        // Homing suave: gira un poco hacia el objetivo durante homingDuration y luego sigue recto.
        if (homingStrength > 0f && objetivo != null && shootedTime < homingDuration && rb != null)
        {
            Vector2 v = rb.linearVelocity;
            if (v.sqrMagnitude < 0.0001f) return;

            Vector2 deseada = ((Vector2)(objetivo.position - transform.position)).normalized;
            Vector2 nueva = Vector3.RotateTowards(v.normalized, deseada, homingStrength * Mathf.Deg2Rad * Time.deltaTime, 0f);
            rb.linearVelocity = nueva * v.magnitude;
            if (rotarHaciaDireccion) transform.rotation = Quaternion.FromToRotation(orientacionSprite, nueva);
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (propietario == Propietario.Jugador)
        {
            // El misil del jugador solo daña enemigos (y jefes).
            if (collision.CompareTag("Enemigo"))
            {
                IDanable objetivoDanable = collision.GetComponent<IDanable>();
                if (objetivoDanable != null) objetivoDanable.RecibirDanio(danio);
                else Destroy(collision.gameObject);

                if (!perforante) DestroyMisil();
            }
        }
        else
        {
            // El misil enemigo solo daña a la nave del jugador.
            if (collision.CompareTag("Nave"))
            {
                collision.SendMessage("RecibirDanio", danio, SendMessageOptions.DontRequireReceiver);
                DestroyMisil();
            }
        }
        // Cualquier otro objeto (fuego amigo, fondos...) se ignora.
    }

    private void DestroyMisil()
    {
        Destroy(gameObject);
    }
}
