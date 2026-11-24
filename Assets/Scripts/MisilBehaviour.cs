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

    private float shootedTime = 0f;

    private void Update()
    {
        shootedTime += Time.deltaTime;
        if (shootedTime >= misilTime)
        {
            DestroyMisil();
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (propietario == Propietario.Jugador)
        {
            // El misil del jugador solo daña enemigos.
            if (collision.CompareTag("Enemigo"))
            {
                EnemyBehavior enemigo = collision.GetComponent<EnemyBehavior>();
                if (enemigo != null) enemigo.RecibirDanio(danio);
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
