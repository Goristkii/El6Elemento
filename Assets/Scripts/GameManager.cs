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
    [Tooltip("Si está activo, la última oleada es la del jefe (solo aparece el jefe).")]
    [SerializeField] private bool jefeEnUltimaOleada = true;

    [Header("UI")]
    [SerializeField] private TextMeshProUGUI textoOleada;   // "WaveNumber"
    [SerializeField] private Slider barraVida;              // "Live"

    [Header("Transición a Fase 2")]
    [SerializeField] private string escenaFasePlataformas = "Plataformer";
    [SerializeField] private float pausaTrasJefeDerrotado = 1.2f;
    [SerializeField] private float duracionFadeSalida = 0.6f;
    [SerializeField] private float duracionFadeEntrada = 0.5f;

    private int vida;
    private bool jugadorMuerto;
    private bool jefeDerrotado;
    private bool transicionIniciada;
    private int puntuacion = 0;

    private int oleadaActual = 0;
    private int totalEnemigosOleada = 0;
    private int generadosOleada = 0;
    private int resueltosOleada = 0;   // derrotados + escapados
    private int derrotadosTotal = 0;

    public int Vida => vida;
    public int VidaMaxima => vidaMaxima;
    public bool JugadorMuerto => jugadorMuerto;
    public bool JefeDerrotado => jefeDerrotado;
    public bool TransicionIniciada => transicionIniciada;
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
    /// <summary>Se lanza al terminar la última oleada tras derrotar al jefe.</summary>
    public event Action OnNivelCompletado;

    private void Awake()
    {
        // Singleton por escena: evita estado obsoleto o suscripciones viejas al volver al menú o pasar a Fase 2.
        if (Instancia != null && Instancia != this)
        {
            Destroy(gameObject);
            return;
        }
        Instancia = this;
        vida = vidaMaxima;
    }

    private void Start()
    {
        if (Instancia != this) return;
        ActualizarUI();
    }

    private void OnDestroy()
    {
        if (Instancia == this) Instancia = null;
    }

    // ---------- Salud del jugador ----------

    public void RecibirDanio(int cantidad)
    {
        if (jugadorMuerto || NivelCompletado || transicionIniciada || cantidad <= 0) return;

        vida = Mathf.Clamp(vida - cantidad, 0, vidaMaxima);
        SoundEffectsManager.Instance?.PlayHit();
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
        totalEnemigosOleada = EsOleadaJefe(oleada) ? 1 : EnemigosEnOleada(oleada); // La oleada del jefe solo tiene al jefe
        generadosOleada = 0;
        resueltosOleada = 0;
        ActualizarOleadaUI();
    }

    public bool EsOleadaJefe(int oleada)
    {
        return jefeEnUltimaOleada && oleada == totalOleadas;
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

    public void NotificarJefeDerrotado()
    {
        if (jugadorMuerto || jefeDerrotado || NivelCompletado) return;
        jefeDerrotado = true;
        RegistrarEnemigoResuelto(true);
    }

    public void CompletarNivel()
    {
        if (NivelCompletado || jugadorMuerto || transicionIniciada) return;
        if (jefeEnUltimaOleada && !jefeDerrotado) return;

        NivelCompletado = true;
        Debug.Log("¡Todas las oleadas y el jefe derrotados! Iniciando transición a Plataformer.");
        OnNivelCompletado?.Invoke();
        CargarFasePlataformas();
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
            textoOleada.text = "Oleada " + Mathf.Max(1, oleadaActual) + "/" + totalOleadas;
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
        if (transicionIniciada) return;
        GameplayPauseAndInstructions.SkipNextPhase1InstructionsForRetry();
        SceneManager.LoadScene(SceneManager.GetActiveScene().name);
    }

    public void CargarFasePlataformas()
    {
        if (transicionIniciada || jugadorMuerto) return;
        transicionIniciada = true;
        TurnCombatManager.ClearPendingInitialLevel();

        SceneTransitionManager.EnsureInstance().TransitionToScene(
            escenaFasePlataformas,
            delayBeforeFade: pausaTrasJefeDerrotado,
            fadeOutDuration: duracionFadeSalida,
            fadeInDuration: duracionFadeEntrada);
    }
}
