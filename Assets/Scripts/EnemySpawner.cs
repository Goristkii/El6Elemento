using System.Collections;
using UnityEngine;

public class EnemySpawner : MonoBehaviour
{
    [SerializeField] private GameObject enemigoPrefab;
    [SerializeField] private Camera camara;
    [Tooltip("Jugador al que seguirán los enemigos.")]
    [SerializeField] private Transform jugador;

    [Header("Límite de enemigos simultáneos")]
    [SerializeField] private int maxVivosPrimeraOleada = 4;
    [Tooltip("Cada cuántas oleadas se permite un enemigo vivo más.")]
    [SerializeField] private int oleadasPorEnemigoExtra = 2;

    [Header("Posición")]
    [Tooltip("Distancia extra fuera del borde derecho del viewport donde aparecen.")]
    [SerializeField] private float margenFueraDePantalla = 3f;
    [Tooltip("Margen vertical respecto a los bordes superior/inferior.")]
    [SerializeField] private float margenVertical = 1f;

    [Header("Cápsulas de mejora de arma")]
    [SerializeField] private GameObject capsulPistolPrefab;
    [Tooltip("Oleadas al terminar las cuales aparece una CapsulPistol (mejora de arma 1, 2 y 3).")]
    [SerializeField] private int[] oleadasConCapsula = { 2, 5, 8 };

    [Header("Tiempos")]
    [SerializeField] private float retrasoInicial = 1f;

    private int vivos;

    private void Awake()
    {
        if (camara == null) camara = Camera.main;
    }

    private IEnumerator Start()
    {
        GameManager gm = GameManager.Instancia;
        if (gm == null)
        {
            Debug.LogWarning("EnemySpawner: no hay GameManager en la escena; no se generarán enemigos.");
            yield break;
        }

        if (jugador == null)
        {
            GameObject p = GameObject.FindGameObjectWithTag("Nave");
            if (p != null) jugador = p.transform;
        }

        yield return new WaitForSeconds(retrasoInicial);

        for (int oleada = 1; oleada <= gm.TotalOleadas; oleada++)
        {
            gm.IniciarOleada(oleada);
            int total = gm.EnemigosEnOleada(oleada);
            float intervalo = gm.IntervaloEnOleada(oleada);
            int maxVivos = maxVivosPrimeraOleada + (oleada - 1) / Mathf.Max(1, oleadasPorEnemigoExtra);

            // Generación escalonada de la oleada.
            while (!gm.OleadaGenerada)
            {
                if (vivos < maxVivos) Spawnear(total);
                yield return new WaitForSeconds(intervalo);
            }

            // Esperamos a que no quede ningún enemigo de la oleada.
            while (!gm.OleadaResuelta) yield return null;

            // Justo al terminar la oleada, aparece la cápsula de mejora si toca.
            if (System.Array.IndexOf(oleadasConCapsula, oleada) >= 0) SpawnearCapsula();

            if (oleada < gm.TotalOleadas)
                yield return new WaitForSeconds(gm.PausaEntreOleadas);
        }

        gm.CompletarNivel();
    }

    // La cápsula entra por el borde derecho a una altura aleatoria y cruza la pantalla hacia la izquierda.
    private void SpawnearCapsula()
    {
        if (capsulPistolPrefab == null || camara == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        float x = max.x + 1f;
        float y = Random.Range(min.y + 1.5f, max.y - 1.5f);
        Instantiate(capsulPistolPrefab, new Vector3(x, y, 0f), Quaternion.identity);
    }

    private void Spawnear(int totalOleada)
    {
        if (enemigoPrefab == null || camara == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        float x = max.x + margenFueraDePantalla;
        float y = Random.Range(min.y + margenVertical, max.y - margenVertical);

        GameObject enemigo = Instantiate(enemigoPrefab, new Vector3(x, y, 0f), Quaternion.identity);
        GameManager.Instancia.RegistrarEnemigoGenerado();

        vivos++;
        EnemyBehavior eb = enemigo.GetComponent<EnemyBehavior>();
        if (eb != null)
        {
            eb.Inicializar(jugador);
            eb.AlEliminarse += () => vivos--;
        }
    }
}
