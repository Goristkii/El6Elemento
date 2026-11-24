using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class GameManager : MonoBehaviour
{
    public static GameManager Instancia { get; private set; }

    [Header("Salud del jugador")]
    [SerializeField] private int vidaMaxima = 10;
    [Tooltip("Segundos entre la muerte del jugador (explosión) y el reinicio de la escena.")]
    [SerializeField] private float retrasoReinicio = 1.5f;

    [Header("Sistema de oleadas")]
    [SerializeField] private int totalOleadas = 10;
    [Tooltip("Enemigos de la oleada 1.")]
    [SerializeField] private int enemigosPrimeraOleada = 5;
    [Tooltip("Enemigos extra que se añaden en cada oleada siguiente.")]
    [SerializeField] private int incrementoEnemigosPorOleada = 3;
    [Tooltip("Segundos entre apariciones en la oleada 1.")]
    [SerializeField] private float intervaloPrimeraOleada = 2.2f;
    [Tooltip("Segundos entre apariciones en la última oleada.")]
    [SerializeField] private float intervaloUltimaOleada = 0.7f;
    [Tooltip("Pausa (segundos) entre el final de una oleada y el inicio de la siguiente.")]
    [SerializeField] private float pausaEntreOleadas = 3f;

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI textoOleada;   // "WaveNumber"
    [SerializeField] private Slider barraVida;              // "Live"

    private int vida;
    private bool jugadorMuerto;
    private int puntuacion = 0;

    private int oleadaActual = 0;
    private int totalEnemigosOleada = 0;
    private int generadosOleada = 0;
    private int resueltosOleada = 0;   // derrotados + escapados
    private int derrotadosTotal = 0;

    public int Vida => vida;
    public int VidaMaxima => vidaMaxima;
    public bool JugadorMuerto => jugadorMuerto;
    public int Puntuacion => puntuacion;
    public int TotalOleadas => totalOleadas;
    public int OleadaActual => oleadaActual;
    public float PausaEntreOleadas => pausaEntreOleadas;
    public int EnemigosDerrotados => derrotadosTotal;
    public bool NivelCompletado { get; private set; }

    /// <summary>Se lanza cada vez que cambia la vida (daño o curación). Parámetro: vida actual.</summary>
    public event Action<int> OnVidaCambiada;
    /// <summary>Se lanza cuando la vida llega a 0, antes de reiniciar la escena.</summary>
    public event Action OnJugadorMuerto;
    /// <summary>Se lanza al terminar la última oleada. Aquí aparecerá el jefe / planeta.</summary>
    public event Action OnNivelCompletado;

    private void Awake()
    {
        // Patrón singleton: solo puede existir un GameManager a la vez.
        if (Instancia != null && Instancia != this)
        {
            // Al recargar la escena, el GameManager persistente sigue vivo con referencias de UI antiguas:
            // le pasamos las de la escena nueva antes de destruir esta copia.
            Instancia.ReasignarUI(textoOleada, barraVida);
            Destroy(gameObject);
            return;
        }
        Instancia = this;
        vida = vidaMaxima;
        DontDestroyOnLoad(gameObject); // Sobrevive al cambio de escena
    }

    private void Start()
    {
        if (Instancia != this) return;
        ActualizarUI();
    }

    private void ReasignarUI(TextMeshProUGUI oleada, Slider barra)
    {
        textoOleada = oleada;
        barraVida = barra;
        ActualizarUI();
    }

    // ---------- Salud del jugador ----------

    public void RecibirDanio(int cantidad)
    {
        if (jugadorMuerto || cantidad <= 0) return;

        vida = Mathf.Clamp(vida - cantidad, 0, vidaMaxima);
        ActualizarVidaUI();
        OnVidaCambiada?.Invoke(vida);

        if (vida <= 0)
        {
            jugadorMuerto = true;
            OnJugadorMuerto?.Invoke(); // El jugador lanza aquí la gran explosión
            StartCoroutine(ReiniciarTrasRetraso());
        }
    }

    public void Curar(int cantidad)
    {
        if (jugadorMuerto || cantidad <= 0) return;

        vida = Mathf.Clamp(vida + cantidad, 0, vidaMaxima);
        ActualizarVidaUI();
        OnVidaCambiada?.Invoke(vida);
    }

    private IEnumerator ReiniciarTrasRetraso()
    {
        yield return new WaitForSeconds(retrasoReinicio);
        ReiniciarPartida();
    }

    public void SumarPuntuacion(int cantidad)
    {
        puntuacion += cantidad;
    }

    // ---------- Oleadas ----------

    public int EnemigosEnOleada(int oleada)
    {
        return enemigosPrimeraOleada + incrementoEnemigosPorOleada * (oleada - 1);
    }

    public float IntervaloEnOleada(int oleada)
    {
        float t = totalOleadas <= 1 ? 1f : (oleada - 1f) / (totalOleadas - 1f);
        return Mathf.Lerp(intervaloPrimeraOleada, intervaloUltimaOleada, t);
    }

    public void IniciarOleada(int oleada)
    {
        oleadaActual = oleada;
        totalEnemigosOleada = EnemigosEnOleada(oleada);
        generadosOleada = 0;
        resueltosOleada = 0;
        ActualizarOleadaUI();
    }

    public bool OleadaGenerada => generadosOleada >= totalEnemigosOleada;
    public bool OleadaResuelta => OleadaGenerada && resueltosOleada >= generadosOleada;

    public void RegistrarEnemigoGenerado()
    {
        generadosOleada++;
    }

    public void RegistrarEnemigoResuelto(bool derrotado)
    {
        resueltosOleada++;
        if (derrotado) derrotadosTotal++;
    }

    public void CompletarNivel()
    {
        if (NivelCompletado) return;
        NivelCompletado = true;
        Debug.Log("¡Todas las oleadas completadas! Puede aparecer el jefe / planeta.");
        OnNivelCompletado?.Invoke();
    }

    // ---------- UI ----------

    private void ActualizarUI()
    {
        ActualizarOleadaUI();
        ActualizarVidaUI();
    }

    private void ActualizarOleadaUI()
    {
        if (textoOleada != null)
            textoOleada.text = "Wave " + Mathf.Max(1, oleadaActual) + "/" + totalOleadas;
    }

    private void ActualizarVidaUI()
    {
        if (barraVida == null) return;
        barraVida.interactable = false;      // Es solo un indicador
        barraVida.wholeNumbers = true;
        barraVida.minValue = 0;
        barraVida.maxValue = vidaMaxima;
        barraVida.value = vida;
    }

    // ---------- Escenas ----------

    private void ReiniciarPartida()
    {
        vida = vidaMaxima;
        jugadorMuerto = false;
        puntuacion = 0;
        oleadaActual = 0;
        totalEnemigosOleada = 0;
        generadosOleada = 0;
        resueltosOleada = 0;
        derrotadosTotal = 0;
        NivelCompletado = false;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    public void CargarFasePlataformas()
    {
        SceneManager.LoadScene("FasePlataformas");
    }
}
