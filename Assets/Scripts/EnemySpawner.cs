using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

[Serializable]
public class EntradaEnemigo
{
    public string nombre = "Enemigo";
    public GameObject prefab;
    [Tooltip("Primera oleada (incluida) en la que puede aparecer.")]
    public int desdeOleada = 1;
    [Tooltip("Última oleada (incluida) en la que puede aparecer.")]
    public int hastaOleada = 9;
    [Tooltip("Peso de aparición en 'desdeOleada'.")]
    public float pesoInicial = 1f;
    [Tooltip("Peso de aparición en 'hastaOleada' (se interpola entre ambos).")]
    public float pesoFinal = 1f;
}

public class EnemySpawner : MonoBehaviour
{
    [Tooltip("Enemigo por defecto si el catálogo está vacío.")]
    [SerializeField] private GameObject enemigoPrefab;
    [SerializeField] private Camera camara;
    [Tooltip("Jugador al que seguirán los enemigos.")]
    [SerializeField] private Transform jugador;

    [Header("Catálogo de enemigos por oleada (mezcla ponderada)")]
    [SerializeField] private EntradaEnemigo[] catalogo;

    [Header("Jefe (última oleada)")]
    [SerializeField] private GameObject jefePrefab;
    [Tooltip("Barra de vida del jefe en el Canvas (oculta por defecto).")]
    [SerializeField] private Slider barraJefe;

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
        if (barraJefe != null) barraJefe.gameObject.SetActive(false); // Oculta hasta la oleada del jefe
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
            if (gm == null || gm.JugadorMuerto) yield break;
            gm.IniciarOleada(oleada);

            if (gm.EsOleadaJefe(oleada) && jefePrefab != null)
            {
                // Oleada del jefe: solo el jefe, sin generación normal.
                SpawnearJefe();
            }
            else
            {
                float intervalo = gm.IntervaloEnOleada(oleada);
                int maxVivos = maxVivosPrimeraOleada + (oleada - 1) / Mathf.Max(1, oleadasPorEnemigoExtra);

                // Generación escalonada de la oleada.
                while (!gm.OleadaGenerada)
                {
                    if (gm == null || gm.JugadorMuerto) yield break;
                    if (vivos < maxVivos) Spawnear(oleada);
                    yield return new WaitForSeconds(intervalo);
                }
            }

            // Esperamos a que no quede ningún enemigo de la oleada (ni el jugador haya muerto).
            while (!gm.OleadaResuelta)
            {
                if (gm == null || gm.JugadorMuerto) yield break;
                yield return null;
            }
            if (gm == null || gm.JugadorMuerto) yield break;

            // Justo al terminar la oleada, aparece la cápsula de mejora si toca.
            if (Array.IndexOf(oleadasConCapsula, oleada) >= 0) SpawnearCapsula();

            if (oleada < gm.TotalOleadas)
                yield return new WaitForSeconds(gm.PausaEntreOleadas);
        }

        if (gm != null && !gm.JugadorMuerto)
        {
            gm.CompletarNivel();
        }
    }

    // La cápsula entra por el borde derecho a una altura aleatoria y cruza la pantalla hacia la izquierda.
    private void SpawnearCapsula()
    {
        if (capsulPistolPrefab == null || camara == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        float x = max.x + 1f;
        float y = UnityEngine.Random.Range(min.y + 1.5f, max.y - 1.5f);
        Instantiate(capsulPistolPrefab, new Vector3(x, y, 0f), Quaternion.identity);
    }

    // Elige un prefab del catálogo según los pesos válidos en la oleada actual.
    private GameObject ElegirPrefab(int oleada)
    {
        if (catalogo == null || catalogo.Length == 0) return enemigoPrefab;

        float total = 0f;
        foreach (EntradaEnemigo e in catalogo) total += Peso(e, oleada);
        if (total <= 0f) return enemigoPrefab;

        float r = UnityEngine.Random.value * total;
        foreach (EntradaEnemigo e in catalogo)
        {
            float w = Peso(e, oleada);
            if (w <= 0f) continue;
            if (r < w) return e.prefab;
            r -= w;
        }
        return enemigoPrefab;
    }

    private static float Peso(EntradaEnemigo e, int oleada)
    {
        if (e == null || e.prefab == null || oleada < e.desdeOleada || oleada > e.hastaOleada) return 0f;
        float t = Mathf.InverseLerp(e.desdeOleada, e.hastaOleada, oleada);
        return Mathf.Max(0f, Mathf.Lerp(e.pesoInicial, e.pesoFinal, t));
    }

    private void Spawnear(int oleada)
    {
        GameObject prefab = ElegirPrefab(oleada);
        if (prefab == null || camara == null) return;

        Vector3 min = camara.ViewportToWorldPoint(new Vector3(0f, 0f, -camara.transform.position.z));
        Vector3 max = camara.ViewportToWorldPoint(new Vector3(1f, 1f, -camara.transform.position.z));

        float x = max.x + margenFueraDePantalla;
        float y = UnityEngine.Random.Range(min.y + margenVertical, max.y - margenVertical);

        GameObject enemigo = Instantiate(prefab, new Vector3(x, y, 0f), Quaternion.identity);
        GameManager.Instancia.RegistrarEnemigoGenerado();

        vivos++;
        EnemyBehavior eb = enemigo.GetComponent<EnemyBehavior>();
        if (eb != null)
        {
            eb.Inicializar(jugador);
            eb.AlEliminarse += () => vivos--;
        }
    }

    private void SpawnearJefe()
    {
        if (camara == null) return;

        float x = camara.ViewportToWorldPoint(new Vector3(1f, 0.5f, -camara.transform.position.z)).x + 6f;
        GameObject go = Instantiate(jefePrefab, new Vector3(x, camara.transform.position.y, 0f), Quaternion.identity);
        GameManager.Instancia.RegistrarEnemigoGenerado(); // El jefe es el único "enemigo" de la oleada 10

        BossBehavior boss = go.GetComponent<BossBehavior>();
        if (boss != null) boss.Inicializar(jugador, barraJefe);
    }
}
