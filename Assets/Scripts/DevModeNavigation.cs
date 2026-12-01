using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Panel compacto de navegación rápida para desarrolladores (esquina superior derecha):
/// - MainMenu: acceso directo a Fase 1 y a los niveles 1–4 de Fase 2.
/// - Plataformer: selector directo entre los niveles 1–4 y vuelta al menú principal.
/// Disponible en Editor y Development Builds; oculto en Release salvo activar 'allowInReleaseBuilds'.
/// </summary>
[DisallowMultipleComponent]
public class DevModeNavigation : MonoBehaviour
{
    public static DevModeNavigation ActiveInstance { get; private set; }

    [Header("Visibilidad")]
    [Tooltip("Oculto por defecto en builds Release. Activa esta opción solo si quieres mostrar el panel DEV también en Release.")]
    [SerializeField] private bool allowInReleaseBuilds = false;

    [Header("Escenas")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private string fase1SceneName = "NaveShooting";
    [SerializeField] private string fase2SceneName = "Plataformer";

    [Header("Transiciones")]
    [SerializeField] private float fadeOutDuration = 0.35f;
    [SerializeField] private float fadeInDuration = 0.35f;

    private static readonly Color ToggleBgColor = new Color(0.08f, 0.13f, 0.22f, 0.90f);
    private static readonly Color PanelBgColor = new Color(0.06f, 0.09f, 0.16f, 0.94f);
    private static readonly Color ButtonNormalColor = new Color(0.15f, 0.26f, 0.42f, 1f);
    private static readonly Color ButtonActiveLevelColor = new Color(0.14f, 0.52f, 0.36f, 1f);
    private static readonly Color ButtonMenuColor = new Color(0.32f, 0.20f, 0.24f, 1f);

    private readonly List<Button> panelButtons = new List<Button>();
    private readonly Dictionary<string, Button> buttonsByName = new Dictionary<string, Button>();
    private readonly Button[] phase2LevelButtons = new Button[4];

    private GameObject devRootObject;
    private Button devToggleButton;
    private GameObject devPanelObject;
    private bool isPanelOpen;
    private bool isNavigating;
    private int lastSwitchFrame = -1;
    private int lastHighlightedLevel = -1;
    private string builtForSceneName;

    public bool AllowInReleaseBuilds
    {
        get => allowInReleaseBuilds;
        set => allowInReleaseBuilds = value;
    }

    public bool IsDevModeEnabled => Application.isEditor || Debug.isDebugBuild || allowInReleaseBuilds;
    public bool IsPanelOpen => isPanelOpen && devPanelObject != null && devPanelObject.activeSelf;

    private void Awake()
    {
        if (ActiveInstance != null && ActiveInstance != this)
        {
            Destroy(this);
            return;
        }
        ActiveInstance = this;
    }

    private void Start()
    {
        if (ActiveInstance != this) return;

        if (!IsDevModeEnabled)
        {
            CleanupExistingUI();
            enabled = false;
            return;
        }

        BuildUI();
    }

    private void OnDestroy()
    {
        if (ActiveInstance == this)
        {
            ActiveInstance = null;
        }
        CleanupExistingUI();
    }

    private void Update()
    {
        if (ActiveInstance != this || devToggleButton == null) return;

        bool blocked = IsInteractionBlocked();
        if (blocked && isPanelOpen)
        {
            SetPanelOpen(false);
        }

        devToggleButton.interactable = !blocked;
        for (int i = 0; i < panelButtons.Count; i++)
        {
            if (panelButtons[i] != null)
            {
                panelButtons[i].interactable = !blocked;
            }
        }

        if (builtForSceneName == fase2SceneName && TurnCombatManager.Instance != null)
        {
            int curLvl = TurnCombatManager.Instance.CurrentLevel;
            if (curLvl != lastHighlightedLevel)
            {
                UpdateActiveLevelHighlight(curLvl);
            }
        }
    }

    public void TogglePanel()
    {
        if (IsInteractionBlocked()) return;
        SetPanelOpen(!isPanelOpen);
    }

    public void SetPanelOpen(bool open)
    {
        isPanelOpen = open;
        if (devPanelObject != null)
        {
            devPanelObject.SetActive(open);
            if (open && devRootObject != null)
            {
                devRootObject.transform.SetAsLastSibling();
            }
        }
    }

    public Button GetToggleButton() => devToggleButton;
    public GameObject GetPanelObject() => devPanelObject;

    public Button GetActionButton(string buttonName)
    {
        return buttonsByName.TryGetValue(buttonName, out Button btn) ? btn : null;
    }

    private bool IsInteractionBlocked()
    {
        if (isNavigating || SceneTransitionManager.IsAnyTransitioning || GameplayPauseAndInstructions.IsGameplayFrozen) return true;

        MainMenuController menu = MainMenuController.FindAnyObjectByType<MainMenuController>();
        if (menu != null && menu.ActionTriggered) return true;

        TurnCombatManager tcm = TurnCombatManager.Instance;
        if (tcm != null && tcm.IsActionOrTurnResolving) return true;

        return false;
    }

    private Canvas ResolveTargetCanvas()
    {
        Canvas ownCanvas = GetComponent<Canvas>();
        if (ownCanvas != null) return ownCanvas;
        Canvas parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null) return parentCanvas;
        return FindAnyObjectByType<Canvas>();
    }

    private void CleanupExistingUI()
    {
        if (devRootObject != null)
        {
            Destroy(devRootObject);
            devRootObject = null;
        }
        devToggleButton = null;
        devPanelObject = null;
        panelButtons.Clear();
        buttonsByName.Clear();
        for (int i = 0; i < phase2LevelButtons.Length; i++) phase2LevelButtons[i] = null;
    }

    private void BuildUI()
    {
        Canvas canvas = ResolveTargetCanvas();
        if (canvas == null) return;

        Transform staleRoot = canvas.transform.Find("DevModeRoot");
        if (staleRoot != null)
        {
            Destroy(staleRoot.gameObject);
        }
        CleanupExistingUI();

        builtForSceneName = SceneManager.GetActiveScene().name;
        TMP_FontAsset uiFont = ResolveUIFont();

        devRootObject = new GameObject("DevModeRoot");
        devRootObject.transform.SetParent(canvas.transform, false);
        RectTransform rootRt = devRootObject.AddComponent<RectTransform>();
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        devRootObject.transform.SetAsLastSibling();

        // Botón compacto "DEV" en la esquina superior derecha
        GameObject toggleGO = new GameObject("DevToggleButton");
        toggleGO.transform.SetParent(devRootObject.transform, false);
        RectTransform trt = toggleGO.AddComponent<RectTransform>();
        trt.anchorMin = new Vector2(1f, 1f);
        trt.anchorMax = new Vector2(1f, 1f);
        trt.pivot = new Vector2(1f, 1f);
        trt.anchoredPosition = new Vector2(-16f, -16f);
        trt.sizeDelta = new Vector2(76f, 34f);

        Image toggleBg = toggleGO.AddComponent<Image>();
        toggleBg.color = ToggleBgColor;
        toggleBg.raycastTarget = true;

        Outline toggleOutline = toggleGO.AddComponent<Outline>();
        toggleOutline.effectColor = new Color(0.25f, 0.85f, 1f, 0.75f);
        toggleOutline.effectDistance = new Vector2(1.5f, -1.5f);

        devToggleButton = toggleGO.AddComponent<Button>();
        devToggleButton.targetGraphic = toggleBg;
        devToggleButton.onClick.AddListener(TogglePanel);

        CreateLabel(toggleGO.transform, "Label", "DEV", 17f, uiFont, Color.white);

        // Panel desplegable compacto justo debajo del botón DEV
        bool isMenuScene = builtForSceneName == mainMenuSceneName;
        int rowCount = isMenuScene ? 5 : 5;
        float panelWidth = isMenuScene ? 222f : 196f;
        float headerHeight = 28f;
        float rowHeight = 32f;
        float spacing = 5f;
        float padding = 8f;
        float panelHeight = padding * 2f + headerHeight + rowCount * rowHeight + rowCount * spacing;

        devPanelObject = new GameObject("DevMenuPanel");
        devPanelObject.transform.SetParent(devRootObject.transform, false);
        RectTransform prt = devPanelObject.AddComponent<RectTransform>();
        prt.anchorMin = new Vector2(1f, 1f);
        prt.anchorMax = new Vector2(1f, 1f);
        prt.pivot = new Vector2(1f, 1f);
        prt.anchoredPosition = new Vector2(-16f, -54f);
        prt.sizeDelta = new Vector2(panelWidth, panelHeight);

        Image panelBg = devPanelObject.AddComponent<Image>();
        panelBg.color = PanelBgColor;
        panelBg.raycastTarget = true;

        Outline panelOutline = devPanelObject.AddComponent<Outline>();
        panelOutline.effectColor = new Color(0.25f, 0.85f, 1f, 0.65f);
        panelOutline.effectDistance = new Vector2(1.5f, -1.5f);

        VerticalLayoutGroup layout = devPanelObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(8, 8, 8, 8);
        layout.spacing = spacing;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        GameObject headerGO = new GameObject("Header");
        headerGO.transform.SetParent(devPanelObject.transform, false);
        RectTransform hrt = headerGO.AddComponent<RectTransform>();
        hrt.sizeDelta = new Vector2(0f, headerHeight);
        CreateLabel(
            headerGO.transform,
            "HeaderText",
            isMenuScene ? "MODO DEV" : "DEV - FASE 2",
            15f,
            uiFont,
            new Color(0.45f, 0.9f, 1f, 1f));

        if (isMenuScene)
        {
            AddPanelButton("DevBtn_Phase1", "Fase 1 (Nave)", rowHeight, ButtonNormalColor, uiFont, OnMainMenuPhase1Clicked);
            AddPanelButton("DevBtn_P2_L1", "Fase 2 - Nivel 1", rowHeight, ButtonNormalColor, uiFont, () => OnMainMenuPhase2LevelClicked(1));
            AddPanelButton("DevBtn_P2_L2", "Fase 2 - Nivel 2", rowHeight, ButtonNormalColor, uiFont, () => OnMainMenuPhase2LevelClicked(2));
            AddPanelButton("DevBtn_P2_L3", "Fase 2 - Nivel 3", rowHeight, ButtonNormalColor, uiFont, () => OnMainMenuPhase2LevelClicked(3));
            AddPanelButton("DevBtn_P2_L4", "Fase 2 - Nivel 4 (Jefe)", rowHeight, ButtonNormalColor, uiFont, () => OnMainMenuPhase2LevelClicked(4));
        }
        else
        {
            phase2LevelButtons[0] = AddPanelButton("DevBtn_P2_L1", "Nivel 1", rowHeight, ButtonNormalColor, uiFont, () => OnPlataformerLevelClicked(1));
            phase2LevelButtons[1] = AddPanelButton("DevBtn_P2_L2", "Nivel 2", rowHeight, ButtonNormalColor, uiFont, () => OnPlataformerLevelClicked(2));
            phase2LevelButtons[2] = AddPanelButton("DevBtn_P2_L3", "Nivel 3", rowHeight, ButtonNormalColor, uiFont, () => OnPlataformerLevelClicked(3));
            phase2LevelButtons[3] = AddPanelButton("DevBtn_P2_L4", "Nivel 4 (Jefe)", rowHeight, ButtonNormalColor, uiFont, () => OnPlataformerLevelClicked(4));
            AddPanelButton("DevBtn_MainMenu", "Menú principal", rowHeight, ButtonMenuColor, uiFont, OnReturnToMainMenuClicked);

            if (TurnCombatManager.Instance != null)
            {
                UpdateActiveLevelHighlight(TurnCombatManager.Instance.CurrentLevel);
            }
        }

        SetPanelOpen(false);
    }

    private Button AddPanelButton(
        string buttonName,
        string label,
        float height,
        Color bgColor,
        TMP_FontAsset font,
        UnityEngine.Events.UnityAction onClick)
    {
        GameObject btnGO = new GameObject(buttonName);
        btnGO.transform.SetParent(devPanelObject.transform, false);
        RectTransform rt = btnGO.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(0f, height);

        Image img = btnGO.AddComponent<Image>();
        img.color = bgColor;
        img.raycastTarget = true;

        Button btn = btnGO.AddComponent<Button>();
        btn.targetGraphic = img;
        btn.onClick.AddListener(onClick);

        CreateLabel(btnGO.transform, "Text", label, 15f, font, Color.white);

        panelButtons.Add(btn);
        buttonsByName[buttonName] = btn;
        return btn;
    }

    private static TextMeshProUGUI CreateLabel(
        Transform parent,
        string name,
        string text,
        float fontSize,
        TMP_FontAsset font,
        Color color)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(6f, 2f);
        rt.offsetMax = new Vector2(-6f, -2f);

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (font != null) tmp.font = font;
        tmp.text = text;
        tmp.fontSize = fontSize;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 11f;
        tmp.fontSizeMax = fontSize;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = color;
        tmp.raycastTarget = false;
        return tmp;
    }

    private static TMP_FontAsset ResolveUIFont()
    {
        TextMeshProUGUI turnStatus = GameObject.Find("TurnStatusText")?.GetComponent<TextMeshProUGUI>();
        if (turnStatus != null && turnStatus.font != null) return turnStatus.font;
        if (TMP_Settings.defaultFontAsset != null) return TMP_Settings.defaultFontAsset;
        TextMeshProUGUI anyTmp = FindAnyObjectByType<TextMeshProUGUI>();
        return anyTmp != null ? anyTmp.font : null;
    }

    private void UpdateActiveLevelHighlight(int activeLevel)
    {
        lastHighlightedLevel = activeLevel;
        for (int i = 0; i < phase2LevelButtons.Length; i++)
        {
            Button btn = phase2LevelButtons[i];
            if (btn == null) continue;
            Image img = btn.GetComponent<Image>();
            if (img != null)
            {
                img.color = (i + 1) == activeLevel ? ButtonActiveLevelColor : ButtonNormalColor;
            }
        }
    }

    private void OnMainMenuPhase1Clicked()
    {
        if (IsInteractionBlocked() || lastSwitchFrame == Time.frameCount) return;
        lastSwitchFrame = Time.frameCount;

        TurnCombatManager.ClearPendingInitialLevel();
        StartDevSceneTransition(fase1SceneName);
    }

    private void OnMainMenuPhase2LevelClicked(int level)
    {
        if (IsInteractionBlocked() || lastSwitchFrame == Time.frameCount) return;
        lastSwitchFrame = Time.frameCount;

        TurnCombatManager.RequestInitialLevel(level);
        StartDevSceneTransition(fase2SceneName);
    }

    private void OnReturnToMainMenuClicked()
    {
        if (IsInteractionBlocked() || lastSwitchFrame == Time.frameCount) return;
        lastSwitchFrame = Time.frameCount;

        TurnCombatManager.ClearPendingInitialLevel();
        StartDevSceneTransition(mainMenuSceneName);
    }

    private void StartDevSceneTransition(string targetScene)
    {
        isNavigating = true;
        SetPanelOpen(false);

        MainMenuController menu = FindAnyObjectByType<MainMenuController>();
        if (menu != null) menu.LockForExternalTransition();

        bool started = SceneTransitionManager.EnsureInstance().TransitionToScene(
            targetScene,
            delayBeforeFade: 0f,
            fadeOutDuration: fadeOutDuration,
            fadeInDuration: fadeInDuration,
            beforeLoad: CleanupPhase1ManagerIfPresent);

        if (!started)
        {
            isNavigating = false;
            if (menu != null) menu.UnlockFromExternalTransition();
        }
    }

    private static void CleanupPhase1ManagerIfPresent()
    {
        if (GameManager.Instancia != null)
        {
            Destroy(GameManager.Instancia.gameObject);
        }
    }

    private void OnPlataformerLevelClicked(int level)
    {
        if (IsInteractionBlocked() || lastSwitchFrame == Time.frameCount) return;
        TurnCombatManager tcm = TurnCombatManager.Instance;
        if (tcm == null) return;

        lastSwitchFrame = Time.frameCount;
        CorbenController corben = FindAnyObjectByType<CorbenController>();
        if (corben != null) corben.CancelActiveMode();

        TurnCombatManager.ClearPendingInitialLevel();
        SetPanelOpen(false);
        tcm.LoadLevel(level);
        UpdateActiveLevelHighlight(tcm.CurrentLevel);
    }
}
