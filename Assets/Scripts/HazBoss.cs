using UnityEngine;

/// <summary>
/// Haz horizontal del jefe. Es un objeto independiente (con su propio Rigidbody2D kinemático y un
/// collider trigger) para no mezclar sus colisiones con las del cuerpo del jefe.
/// Tiene dos modos: previsualización (aviso, sin daño) y activo (daña al jugador cada 'intervaloDanio').
/// </summary>
[RequireComponent(typeof(SpriteRenderer))]
[RequireComponent(typeof(BoxCollider2D))]
public class HazBoss : MonoBehaviour
{
    [SerializeField] private int danio = 2;
    [Tooltip("Segundos entre golpes mientras el jugador permanece dentro del haz.")]
    [SerializeField] private float intervaloDanio = 0.7f;
    [SerializeField] private Color colorAviso = new Color(1f, 0.3f, 0.2f, 0.25f);
    [SerializeField] private Color colorActivo = new Color(1f, 0.25f, 0.1f, 0.9f);

    private SpriteRenderer sr;
    private BoxCollider2D col;
    private float proximoDanio;

    private void Awake()
    {
        sr = GetComponent<SpriteRenderer>();
        col = GetComponent<BoxCollider2D>();
        Apagar();
    }

    public void Previsualizar()
    {
        sr.enabled = true;
        sr.color = colorAviso;
        col.enabled = false;
    }

    public void Activar()
    {
        sr.enabled = true;
        sr.color = colorActivo;
        col.enabled = true;
        proximoDanio = 0f;
    }

    public void Apagar()
    {
        if (sr != null) sr.enabled = false;
        if (col != null) col.enabled = false;
    }

    /// <summary>Coloca el haz entre dos X del mundo, a una altura Y y con un grosor dado.</summary>
    public void Colocar(float xIzquierda, float xDerecha, float y, float alto)
    {
        transform.position = new Vector3((xIzquierda + xDerecha) * 0.5f, y, 0f);
        transform.localScale = new Vector3(Mathf.Max(0.01f, xDerecha - xIzquierda), alto, 1f);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (!other.CompareTag("Nave")) return;
        if (Time.time < proximoDanio) return;

        proximoDanio = Time.time + intervaloDanio;
        other.SendMessage("RecibirDanio", danio, SendMessageOptions.DontRequireReceiver);
    }
}
