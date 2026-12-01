using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gestiona la pantalla compacta de instrucciones antes de empezar cada fase y el menú de pausa con Escape:
/// - Fase 1 (NaveShooting): controles reales (WASD, Espacio, Shift izquierdo) + botón Jugar; no reaparece en reintentos.
/// - Fase 2 (Plataformer): resumen en 2 páginas legibles de PA, acciones, Marca+Disparo, M y clic derecho;
///   aparece una vez al entrar en la fase (incluyendo acceso DEV) y no entre niveles ni reintentos.
/// - Pausa con Escape en ambas fases (en Fase 2 cancela de forma segura cualquier apuntado activo sin gastar PA ni usos).
/// </summary>
[DisallowMultipleComponent]
public class GameplayPauseAndInstructions : MonoBehaviour
{
    public static GameplayPauseAndInstructions ActiveInstance { get; private set; }
    public static bool IsInstructionsOpen => ActiveInstance != null && ActiveInstance.isInstructionsOpen;
    public static bool IsPaused => ActiveInstance != null && ActiveInstance.isPaused;
    public static bool IsGameplayFrozen => IsInstructionsOpen || IsPaused;

    private static bool skipNextPhase1Instructions;

    public static void SkipNextPhase1InstructionsForRetry()
    {
        skipNextPhase1Instructions = true;
    }

    public static void ResetSessionFlagsForMainMenu()
    {
        skipNextPhase1Instructions = false;
        Time.timeScale = 1f;
        if (BackgroundMusicManager.Instance != null) BackgroundMusicManager.Instance.ResumeMusic();
        if (SoundEffectsManager.Instance != null) SoundEffectsManager.Instance.StopAllSFX();
    }

    [Header("Escenas")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private string fase1SceneName = "NaveShooting";
    [SerializeField] private string fase2SceneName = "Plataformer";

    [Header("Transición al menú")]
    [SerializeField] private float fadeOutDuration = 0.4f;
    [SerializeField] private float fadeInDuration = 0.4f;

    private GameObject modalCanvasGO;
    private GameObject instructionsBackdropGO;
    private GameObject instructionsCardGO;
    private TextMeshProUGUI instrTitleText;
    private TextMeshProUGUI instrBodyText;
    private TextMeshProUGUI instrPageText;
    private Button instrPrevButton;
    private Button instrNextButton;
    private Button instrPlayButton;

    private GameObject pauseBackdropGO;
    private Button pauseResumeButton;
    private Button pauseMainMenuButton;

    private readonly Dictionary<string, Button> buttonsByName = new Dictionary<string, Button>();

    private bool isPhase1Scene;
    private bool isPhase2Scene;
    private bool isInstructionsOpen;
    private bool isPaused;
    private bool isReturningToMainMenu;
    private int currentInstructionsPage = 1;

    public int CurrentInstructionsPage => currentInstructionsPage;

    private void Awake()
    {
        if (ActiveInstance != null && ActiveInstance != this)
        {
            Destroy(this);
            return;
        }
        ActiveInstance = this;

        string activeScene = SceneManager.GetActiveScene().name;
        isPhase1Scene = activeScene == fase1SceneName;
        isPhase2Scene = activeScene == fase2SceneName;
    }

    private void Start()
    {
        if (ActiveInstance != this) return;

        EnsureModalUI();

        if (isPhase1Scene)
        {
            if (skipNextPhase1Instructions)
            {
                skipNextPhase1Instructions = false;
                Time.timeScale = 1f;
            }
            else
            {
                ShowInstructions();
            }
        }
        else if (isPhase2Scene)
        {
            skipNextPhase1Instructions = false;
            ShowInstructions();
        }
    }

    private void OnDestroy()
    {
        if (ActiveInstance == this)
        {
            isInstructionsOpen = false;
            isPaused = false;
            Time.timeScale = 1f;
            if (BackgroundMusicManager.Instance != null) BackgroundMusicManager.Instance.ResumeMusic();
            if (SoundEffectsManager.Instance != null) SoundEffectsManager.Instance.StopAllSFX();
            ActiveInstance = null;
        }

        if (modalCanvasGO != null)
        {
            Destroy(modalCanvasGO);
            modalCanvasGO = null;
        }
    }

    private void Update()
    {
        if (ActiveInstance != this || isReturningToMainMenu) return;

        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            if (isPaused)
            {
                ResumeFromPause();
            }
            else if (CanOpenPause())
            {
                OpenPauseMenu();
            }
        }
    }

    private bool CanOpenPause()
    {
        if (isInstructionsOpen || isReturningToMainMenu || SceneTransitionManager.IsAnyTransitioning)
        {
            return false;
        }

        if (isPhase1Scene)
        {
            GameManager gm = GameManager.Instancia;
            if (gm != null && (gm.JugadorMuerto || gm.NivelCompletado || gm.TransicionIniciada))
            {
                return false;
            }
        }
        else if (isPhase2Scene)
        {
            TurnCombatManager tcm = TurnCombatManager.Instance;
            if (tcm != null && (tcm.IsCampaignOverlayVisible || tcm.IsReturningToMainMenu || tcm.Phase == TurnCombatManager.TurnPhase.CombatEnded))
            {
                return false;
            }
        }

        return true;
    }

    public Button GetButton(string buttonName)
    {
        return buttonsByName.TryGetValue(buttonName, out Button btn) ? btn : null;
    }

    // ---------------- Instrucciones ----------------

    public void ShowInstructions()
    {
        EnsureModalUI();
        isInstructionsOpen = true;
        isPaused = false;
        if (pauseBackdropGO != null) pauseBackdropGO.SetActive(false);
        if (instructionsBackdropGO != null) instructionsBackdropGO.SetActive(true);
        SetInstructionsPage(1);
        Time.timeScale = 0f;
        if (isPhase2Scene && TurnCombatManager.Instance != null) TurnCombatManager.Instance.RefreshInteractableUI();
    }

    public void CloseInstructions()
    {
        if (!isInstructionsOpen) return;
        isInstructionsOpen = false;
        if (instructionsBackdropGO != null) instructionsBackdropGO.SetActive(false);
        if (!isPaused && !isReturningToMainMenu)
        {
            Time.timeScale = 1f;
        }
        if (isPhase2Scene && TurnCombatManager.Instance != null) TurnCombatManager.Instance.RefreshInteractableUI();
    }

    public void NextInstructionsPage()
    {
        if (!isInstructionsOpen || !isPhase2Scene) return;
        SetInstructionsPage(2);
    }

    public void PrevInstructionsPage()
    {
        if (!isInstructionsOpen || !isPhase2Scene) return;
        SetInstructionsPage(1);
    }

    private void SetInstructionsPage(int page)
    {
        currentInstructionsPage = isPhase2Scene ? Mathf.Clamp(page, 1, 2) : 1;

        if (isPhase1Scene)
        {
            if (instrTitleText != null) instrTitleText.text = "FASE 1: COMBATE ESPACIAL";
            if (instrBodyText != null)
            {
                instrBodyText.text =
                    "• <b>WASD</b> — Mover la nave\n" +
                    "• <b>Espacio</b> — Disparar\n" +
                    "• <b>Shift izquierdo</b> — Impulso rápido (Dash)\n\n" +
                    "Supera todas las oleadas y derrota al jefe final para avanzar a la Fase 2.\n" +
                    "Pulsa <b>Escape</b> en cualquier momento para abrir la pausa.";
            }
            if (instrPageText != null) instrPageText.gameObject.SetActive(false);
            if (instrPrevButton != null) instrPrevButton.gameObject.SetActive(false);
            if (instrNextButton != null) instrNextButton.gameObject.SetActive(false);
            if (instrPlayButton != null) instrPlayButton.gameObject.SetActive(true);
            return;
        }

        if (instrPageText != null)
        {
            instrPageText.gameObject.SetActive(true);
            instrPageText.text = $"Página {currentInstructionsPage}/2";
        }

        if (currentInstructionsPage == 1)
        {
            if (instrTitleText != null) instrTitleText.text = "FASE 2: COMBATE POR TURNOS";
            if (instrBodyText != null)
            {
                instrBodyText.text =
                    "• Haz clic en una acción, apunta o elige el destino con el ratón y vuelve a hacer clic para confirmar.\n" +
                    "• Corben empieza cada turno con <b>2 PA</b> (puntos de acción).\n" +
                    "• <b>Salto corto:</b> 0,5 PA · <b>Salto largo:</b> 1 PA (puedes repetir salto mientras tengas PA).\n" +
                    "• <b>Golpe</b>, <b>Disparo</b>, <b>Marca</b> y <b>Cohete</b> consumen sus PA indicados.\n" +
                    "• Pulsa <b>Terminar turno</b> manualmente cuando acabes; después actuarán los enemigos.";
            }
            if (instrPrevButton != null) instrPrevButton.gameObject.SetActive(false);
            if (instrNextButton != null) instrNextButton.gameObject.SetActive(true);
            if (instrPlayButton != null) instrPlayButton.gameObject.SetActive(true);
        }
        else
        {
            if (instrTitleText != null) instrTitleText.text = "FASE 2: HABILIDADES Y CONTROLES";
            if (instrBodyText != null)
            {
                instrBodyText.text =
                    "• <b>Disparo recto:</b> viaja en línea recta y se detiene en el primer obstáculo o blanco.\n" +
                    "• <b>Marca</b> (Nv. 2): fija un punto en la arena; el siguiente Disparo intenta rodear coberturas hacia él (<b>Marca + Disparo = 2 PA</b>).\n" +
                    "• Las habilidades se desbloquean a lo largo de los 4 niveles (las bloqueadas muestran su nivel).\n" +
                    "• <b>Disparo</b>, <b>Marca</b> y <b>Cohete</b>: máximo 1 uso por turno de Corben.\n" +
                    "• Tecla <b>M</b>: mapa completo · <b>Clic derecho</b>: cancelar acción sin gastar PA · <b>Escape</b>: pausa.";
            }
            if (instrPrevButton != null) instrPrevButton.gameObject.SetActive(true);
            if (instrNextButton != null) instrNextButton.gameObject.SetActive(false);
            if (instrPlayButton != null) instrPlayButton.gameObject.SetActive(true);
        }
    }

    // ---------------- Pausa ----------------

    public void OpenPauseMenu()
    {
        if (!CanOpenPause() || isPaused) return;

        // Evita conflictos de Escape / clics cancelando cualquier apuntado activo en Fase 2 sin gastar PA ni usos.
        if (isPhase2Scene)
        {
            CorbenController corben = FindAnyObjectByType<CorbenController>();
            if (corben != null && corben.ActiveMode != CorbenController.PlayerActionMode.None)
            {
                corben.CancelActiveMode();
            }
        }

        EnsureModalUI();
        isPaused = true;
        if (instructionsBackdropGO != null) instructionsBackdropGO.SetActive(false);
        if (pauseBackdropGO != null) pauseBackdropGO.SetActive(true);
        SetPauseButtonsInteractable(true);
        Time.timeScale = 0f;

        if (BackgroundMusicManager.Instance != null) BackgroundMusicManager.Instance.PauseMusic();
        if (SoundEffectsManager.Instance != null) SoundEffectsManager.Instance.PauseAllSFX();
        if (isPhase2Scene && TurnCombatManager.Instance != null) TurnCombatManager.Instance.RefreshInteractableUI();
    }

    public void ResumeFromPause()
    {
        if (!isPaused || isReturningToMainMenu) return;

        isPaused = false;
        if (pauseBackdropGO != null) pauseBackdropGO.SetActive(false);
        Time.timeScale = 1f;

        if (BackgroundMusicManager.Instance != null) BackgroundMusicManager.Instance.ResumeMusic();
        if (SoundEffectsManager.Instance != null) SoundEffectsManager.Instance.ResumeAllSFX();
        if (isPhase2Scene && TurnCombatManager.Instance != null) TurnCombatManager.Instance.RefreshInteractableUI();
    }

    public void ReturnToMainMenuFromPause()
    {
        if (isReturningToMainMenu || SceneTransitionManager.IsAnyTransitioning) return;

        isReturningToMainMenu = true;
        SetPauseButtonsInteractable(false);
        isPaused = false;
        isInstructionsOpen = false;
        if (pauseBackdropGO != null) pauseBackdropGO.SetActive(false);
        if (instructionsBackdropGO != null) instructionsBackdropGO.SetActive(false);
        Time.timeScale = 1f;

        if (SoundEffectsManager.Instance != null) SoundEffectsManager.Instance.StopAllSFX();
        TurnCombatManager.ClearPendingInitialLevel();

        bool started = SceneTransitionManager.EnsureInstance().TransitionToScene(
            mainMenuSceneName,
            delayBeforeFade: 0f,
            fadeOutDuration: fadeOutDuration,
            fadeInDuration: fadeInDuration,
            beforeLoad: CleanupBeforeMainMenuLoad);

        if (!started)
        {
            isReturningToMainMenu = false;
            SetPauseButtonsInteractable(true);
        }
    }

    private static void CleanupBeforeMainMenuLoad()
    {
        if (GameManager.Instancia != null)
        {
            Destroy(GameManager.Instancia.gameObject);
        }
        ExplosiveBarrel2D.CancelAllActiveExplosions();
    }

    private void SetPauseButtonsInteractable(bool interactable)
    {
        if (pauseResumeButton != null) pauseResumeButton.interactable = interactable;
        if (pauseMainMenuButton != null) pauseMainMenuButton.interactable = interactable;
    }

    // ---------------- Construcción UI ----------------

    private void EnsureModalUI()
    {
        if (modalCanvasGO != null) return;

        TMP_FontAsset uiFont = ResolveUIFont();

        modalCanvasGO = new GameObject("GameplayModalCanvas");
        Canvas canvas = modalCanvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;

        CanvasScaler scaler = modalCanvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        modalCanvasGO.AddComponent<GraphicRaycaster>();
        BuildInstructionsPanel(uiFont);
        BuildPausePanel(uiFont);
    }

    private void BuildInstructionsPanel(TMP_FontAsset uiFont)
    {
        instructionsBackdropGO = CreateBackdrop(modalCanvasGO.transform, "InstructionsBackdrop");

        Vector2 cardSize = isPhase1Scene ? new Vector2(780f, 410f) : new Vector2(920f, 520f);
        instructionsCardGO = CreateCard(instructionsBackdropGO.transform, "InstructionsCard", cardSize);

        instrTitleText = CreateTMP(
            instructionsCardGO.transform,
            "Title",
            "",
            32f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            new Color(0.4f, 0.92f, 1f, 1f),
            new Vector2(0f, 0.80f),
            new Vector2(1f, 0.95f),
            new Vector2(28f, 0f),
            new Vector2(-28f, 0f));

        instrBodyText = CreateTMP(
            instructionsCardGO.transform,
            "Body",
            "",
            23f,
            FontStyles.Normal,
            TextAlignmentOptions.TopLeft,
            new Color(0.93f, 0.96f, 1f, 1f),
            new Vector2(0f, 0.22f),
            new Vector2(1f, 0.78f),
            new Vector2(38f, 8f),
            new Vector2(-38f, -8f));
        instrBodyText.textWrappingMode = TextWrappingModes.Normal;
        instrBodyText.enableAutoSizing = true;
        instrBodyText.fontSizeMin = 17f;
        instrBodyText.fontSizeMax = 24f;

        instrPageText = CreateTMP(
            instructionsCardGO.transform,
            "PageIndicator",
            "Página 1/2",
            19f,
            FontStyles.Bold,
            TextAlignmentOptions.Left,
            new Color(0.70f, 0.84f, 0.95f, 1f),
            new Vector2(0f, 0.05f),
            new Vector2(0.30f, 0.18f),
            new Vector2(36f, 0f),
            new Vector2(0f, 0f));

        if (isPhase1Scene)
        {
            instrPlayButton = CreateModalButton(
                instructionsCardGO.transform,
                "BtnInstructionsPlay",
                "JUGAR",
                new Color(0.14f, 0.56f, 0.85f, 1f),
                uiFont,
                new Vector2(0.32f, 0.06f),
                new Vector2(0.68f, 0.19f),
                CloseInstructions);
        }
        else
        {
            instrPrevButton = CreateModalButton(
                instructionsCardGO.transform,
                "BtnInstructionsPrev",
                "ANTERIOR",
                new Color(0.22f, 0.34f, 0.50f, 1f),
                uiFont,
                new Vector2(0.30f, 0.05f),
                new Vector2(0.50f, 0.17f),
                PrevInstructionsPage);

            instrNextButton = CreateModalButton(
                instructionsCardGO.transform,
                "BtnInstructionsNext",
                "SIGUIENTE",
                new Color(0.22f, 0.44f, 0.68f, 1f),
                uiFont,
                new Vector2(0.30f, 0.05f),
                new Vector2(0.54f, 0.17f),
                NextInstructionsPage);

            instrPlayButton = CreateModalButton(
                instructionsCardGO.transform,
                "BtnInstructionsPlay",
                "JUGAR",
                new Color(0.14f, 0.60f, 0.44f, 1f),
                uiFont,
                new Vector2(0.60f, 0.05f),
                new Vector2(0.95f, 0.17f),
                CloseInstructions);
        }

        ApplyFontRecursive(instructionsCardGO.transform, uiFont);
        instructionsBackdropGO.SetActive(false);
    }

    private void BuildPausePanel(TMP_FontAsset uiFont)
    {
        pauseBackdropGO = CreateBackdrop(modalCanvasGO.transform, "PauseBackdrop");
        GameObject card = CreateCard(pauseBackdropGO.transform, "PauseCard", new Vector2(520f, 320f));

        CreateTMP(
            card.transform,
            "Title",
            "PAUSA",
            38f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            new Color(0.4f, 0.92f, 1f, 1f),
            new Vector2(0f, 0.68f),
            new Vector2(1f, 0.92f),
            new Vector2(20f, 0f),
            new Vector2(-20f, 0f));

        pauseResumeButton = CreateModalButton(
            card.transform,
            "BtnPauseResume",
            "CONTINUAR",
            new Color(0.14f, 0.56f, 0.85f, 1f),
            uiFont,
            new Vector2(0.18f, 0.40f),
            new Vector2(0.82f, 0.59f),
            ResumeFromPause);

        pauseMainMenuButton = CreateModalButton(
            card.transform,
            "BtnPauseMainMenu",
            "MENÚ PRINCIPAL",
            new Color(0.52f, 0.22f, 0.28f, 1f),
            uiFont,
            new Vector2(0.18f, 0.15f),
            new Vector2(0.82f, 0.34f),
            ReturnToMainMenuFromPause);

        ApplyFontRecursive(card.transform, uiFont);
        pauseBackdropGO.SetActive(false);
    }

    private static GameObject CreateBackdrop(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image img = go.AddComponent<Image>();
        img.color = new Color(0.02f, 0.03f, 0.07f, 0.78f);
        img.raycastTarget = true;
        return go;
    }

    private static GameObject CreateCard(Transform parent, string name, Vector2 size)
    {
        GameObject card = new GameObject(name);
        card.transform.SetParent(parent, false);
        RectTransform rt = card.AddComponent<RectTransform>();
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size;

        Image bg = card.AddComponent<Image>();
        bg.color = new Color(0.06f, 0.09f, 0.17f, 0.96f);
        bg.raycastTarget = true;

        Outline outline = card.AddComponent<Outline>();
        outline.effectColor = new Color(0.28f, 0.85f, 1f, 0.75f);
        outline.effectDistance = new Vector2(2f, -2f);
        return card;
    }

    private static TextMeshProUGUI CreateTMP(
        Transform parent,
        string name,
        string text,
        float fontSize,
        FontStyles style,
        TextAlignmentOptions alignment,
        Color color,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 offsetMin,
        Vector2 offsetMax)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = offsetMin;
        rt.offsetMax = offsetMax;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.alignment = alignment;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private Button CreateModalButton(
        Transform parent,
        string name,
        string label,
        Color bgColor,
        TMP_FontAsset font,
        Vector2 anchorMin,
        Vector2 anchorMax,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnGO = new GameObject(name);
        btnGO.transform.SetParent(parent, false);
        RectTransform rt = btnGO.AddComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        Image img = btnGO.AddComponent<Image>();
        img.color = bgColor;
        img.raycastTarget = true;

        Button btn = btnGO.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        TextMeshProUGUI tmp = CreateTMP(
            btnGO.transform,
            "Label",
            label,
            24f,
            FontStyles.Bold,
            TextAlignmentOptions.Center,
            Color.white,
            Vector2.zero,
            Vector2.one,
            new Vector2(8f, 2f),
            new Vector2(-8f, -2f));
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 15f;
        tmp.fontSizeMax = 24f;
        if (font != null) tmp.font = font;

        buttonsByName[name] = btn;
        return btn;
    }

    private static TMP_FontAsset ResolveUIFont()
    {
        TextMeshProUGUI turnStatus = GameObject.Find("TurnStatusText")?.GetComponent<TextMeshProUGUI>();
        if (turnStatus != null && turnStatus.font != null) return turnStatus.font;

        TextMeshProUGUI waveNumber = GameObject.Find("WaveNumber")?.GetComponent<TextMeshProUGUI>();
        if (waveNumber != null && waveNumber.font != null) return waveNumber.font;

        if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
        TextMeshProUGUI anyTmp = FindAnyObjectByType<TextMeshProUGUI>();
        return anyTmp != null ? anyTmp.font : null;
    }

    private static void ApplyFontRecursive(Transform root, TMP_FontAsset font)
    {
        if (font == null || root == null) return;
        foreach (TextMeshProUGUI tmp in root.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            tmp.font = font;
        }
    }
}
