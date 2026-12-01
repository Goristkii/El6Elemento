using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Controla los botones existentes del menú principal (Nueva partida y Salir),
/// garantizando un inicio limpio en NaveShooting y protección frente a dobles clics.
/// </summary>
public class MainMenuController : MonoBehaviour
{
    [SerializeField] private Button nuevaPartidaButton;
    [SerializeField] private Button salirButton;
    [SerializeField] private string faseUnoSceneName = "NaveShooting";
    [SerializeField] private float fadeOutDuration = 0.45f;
    [SerializeField] private float fadeInDuration = 0.45f;

    public bool ActionTriggered { get; private set; }
    public bool HasRequestedQuit { get; private set; }

    private void Awake()
    {
        GameplayPauseAndInstructions.ResetSessionFlagsForMainMenu();
        Time.timeScale = 1f;

        if (nuevaPartidaButton == null)
        {
            nuevaPartidaButton = GameObject.Find("NuevaPartida")?.GetComponent<Button>();
        }
        if (salirButton == null)
        {
            salirButton = GameObject.Find("Salir")?.GetComponent<Button>();
        }

        EnsureHoverFeedback(nuevaPartidaButton);
        EnsureHoverFeedback(salirButton);

        // Limpieza defensiva por si existiera un GameManager antiguo de la Fase 1
        if (GameManager.Instancia != null)
        {
            Destroy(GameManager.Instancia.gameObject);
        }
    }

    private static void EnsureHoverFeedback(Button btn)
    {
        if (btn == null) return;
        if (btn.GetComponent<MenuButtonHoverEffect>() == null)
        {
            btn.gameObject.AddComponent<MenuButtonHoverEffect>();
        }
    }

    private void Start()
    {
        ActionTriggered = false;
        HasRequestedQuit = false;
        SetButtonsInteractable(true);

        if (nuevaPartidaButton != null)
        {
            nuevaPartidaButton.onClick.RemoveListener(OnNuevaPartidaClicked);
            nuevaPartidaButton.onClick.AddListener(OnNuevaPartidaClicked);
        }
        if (salirButton != null)
        {
            salirButton.onClick.RemoveListener(OnSalirClicked);
            salirButton.onClick.AddListener(OnSalirClicked);
        }
    }

    private void OnDestroy()
    {
        if (nuevaPartidaButton != null) nuevaPartidaButton.onClick.RemoveListener(OnNuevaPartidaClicked);
        if (salirButton != null) salirButton.onClick.RemoveListener(OnSalirClicked);
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (nuevaPartidaButton != null) nuevaPartidaButton.interactable = interactable;
        if (salirButton != null) salirButton.interactable = interactable;
    }

    public void LockForExternalTransition()
    {
        ActionTriggered = true;
        SetButtonsInteractable(false);
    }

    public void UnlockFromExternalTransition()
    {
        ActionTriggered = false;
        SetButtonsInteractable(true);
    }

    public void OnNuevaPartidaClicked()
    {
        if (ActionTriggered || SceneTransitionManager.IsAnyTransitioning) return;

        ActionTriggered = true;
        SetButtonsInteractable(false);
        TurnCombatManager.ClearPendingInitialLevel();

        bool started = SceneTransitionManager.EnsureInstance().TransitionToScene(
            faseUnoSceneName,
            delayBeforeFade: 0f,
            fadeOutDuration: fadeOutDuration,
            fadeInDuration: fadeInDuration);

        if (!started)
        {
            ActionTriggered = false;
            SetButtonsInteractable(true);
        }
    }

    public void OnSalirClicked()
    {
        if (ActionTriggered || SceneTransitionManager.IsAnyTransitioning) return;

        ActionTriggered = true;
        HasRequestedQuit = true;
        SetButtonsInteractable(false);
        Application.Quit();
    }
}
