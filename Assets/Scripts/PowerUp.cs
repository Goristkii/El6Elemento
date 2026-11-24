using UnityEngine;

public class PowerUp : MonoBehaviour
{
    public enum Tipo { Heramienta, Plazma, CapsulPistola }

    [SerializeField] private Tipo tipo = Tipo.Heramienta;
    [Tooltip("Heramienta: fracción de la vida máxima que restaura (0.3 = 30%).")]
    [SerializeField, Range(0f, 1f)] private float porcentajeCuracion = 0.3f;
    [Tooltip("Velocidad con la que el objeto se desplaza hacia la izquierda.")]
    [SerializeField] private float velocidad = 2f;
    [Tooltip("Distancia fuera del borde izquierdo de la cámara a partir de la cual se elimina.")]
    [SerializeField] private float margenDespawn = 2f;

    private Camera camara;

    private void Start()
    {
        camara = Camera.main;
    }

    private void Update()
    {
        transform.Translate(Vector2.left * velocidad * Time.deltaTime, Space.World);

        if (camara != null)
        {
            float bordeIzq = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z)).x;
            if (transform.position.x < bordeIzq - margenDespawn) Destroy(gameObject);
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!other.CompareTag("Nave")) return;

        ControlNave nave = other.GetComponent<ControlNave>();
        switch (tipo)
        {
            case Tipo.Heramienta:
                if (GameManager.Instancia != null)
                {
                    int cura = Mathf.RoundToInt(GameManager.Instancia.VidaMaxima * porcentajeCuracion);
                    GameManager.Instancia.Curar(cura); // Se limita a la vida máxima y actualiza la barra
                }
                break;
            case Tipo.Plazma:
                if (nave != null) nave.ActivarPlasma();
                break;
            case Tipo.CapsulPistola:
                if (nave != null) nave.SubirNivelArma();
                break;
        }

        Destroy(gameObject);
    }
}
