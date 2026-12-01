using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Orquestador de combate por turnos de la Fase 2 (campaña de 4 niveles).
/// Controla los 2 PA del jugador, progresión por niveles (Jump/CloseHit/Shot -> Marc Lv2 -> Rocket Lv3 -> Boss Lv4),
/// la fase enemiga secuencial, overlays de victoria/derrota y transiciones limpias entre arenas.
/// </summary>
public class TurnCombatManager : MonoBehaviour
{
    public enum TurnPhase { PlayerTurn, PlayerActionBusy, EnemyTurn, CombatEnded }
    public enum ActivePortraitActor { None, Corben, Police, Mangalorian, Zorg }

    public static TurnCombatManager Instance { get; private set; }
    public static int ActiveLevelGeneration { get; private set; } = 1;

    [Header("Participantes")]
    [SerializeField] private CorbenController player;
    [SerializeField] private List<TurnEnemyBase> enemies = new List<TurnEnemyBase>();
    [SerializeField] private PlataformerCameraFollow cameraFollow;

    [Header("Campaña de 4 Niveles")]
    [SerializeField] private int currentLevel = 1;
    [SerializeField] private List<GameObject> levelArenas = new List<GameObject>();
    [SerializeField] private List<Transform> levelStartPoints = new List<Transform>();
    [SerializeField] private SpriteRenderer backgroundBoundsSource;

    [Header("Turnos y PA")]
    [SerializeField] private float maxPlayerAP = 2.0f;
    [SerializeField] private float delayBeforeEnemyPhase = 0.35f;
    [SerializeField] private float delayBetweenEnemies = 0.45f;

    [Header("Transición final de campaña")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private float finalVictoryReturnDelay = 2.6f;
    [SerializeField] private float finalVictoryFadeOut = 0.65f;
    [SerializeField] private float finalVictoryFadeIn = 0.5f;

    [Header("UI Acciones")]
    [SerializeField] private Button jumpButton;
    [SerializeField] private Button closeHitButton;
    [SerializeField] private Button shotButton;
    [SerializeField] private Button marcButton;
    [SerializeField] private Button rocketButton;
    [SerializeField] private Button finishRoundButton;
    [SerializeField] private TextMeshProUGUI apText;
    [SerializeField] private GameObject ap05Obj;
    [SerializeField] private GameObject ap10Obj;
    [SerializeField] private GameObject ap15Obj;
    [SerializeField] private GameObject ap20Obj;
    [SerializeField] private TextMeshProUGUI statusText;

    [Header("Retrato de turno activo")]
    [SerializeField] private GameObject turnStatusIconsRoot;
    [SerializeField] private Image corbenPortraitImage;
    [SerializeField] private Image policePortraitImage;
    [SerializeField] private Image mangalorianPortraitImage;
    [SerializeField] private Image zorgPortraitImage;
    [SerializeField] private Sprite corbenTurnIcon;
    [SerializeField] private Sprite policeTurnIcon;
    [SerializeField] private Sprite mangalorianTurnIcon;
    [SerializeField] private Sprite zorgTurnIcon;

    private float currentAP;
    private Coroutine enemyPhaseCoroutine;
    private Coroutine playerActionCoroutine;
    private TurnEnemyBase activeTurnEnemy;
    private bool lastGameplayFrozenState;

    // Badges dinámicos para bloqueo por nivel, cooldown, repetición o PA insuficiente
    private TextMeshProUGUI closeHitBadgeText;
    private TextMeshProUGUI shotBadgeText;
    private TextMeshProUGUI marcBadgeText;
    private TextMeshProUGUI rocketBadgeText;

    // Panel de transición de campaña (Siguiente Nivel / Reintentar / Campaña completada)
    private GameObject campaignOverlayPanel;
    private TextMeshProUGUI campaignTitleText;
    private TextMeshProUGUI campaignSubtitleText;
    private Button campaignActionButton;
    private TextMeshProUGUI campaignActionLabel;
    private bool campaignVictory;
    private bool returningToMainMenu;

    public TurnPhase Phase { get; private set; } = TurnPhase.PlayerTurn;
    public CorbenController Player => player;
    public float CurrentAP => currentAP;
    public int CurrentLevel => currentLevel;
    public Bounds CurrentArenaBounds { get; private set; }
    public ActivePortraitActor ActiveTurnPortrait { get; private set; } = ActivePortraitActor.None;
    public bool IsTurnPortraitVisible => turnStatusIconsRoot != null && turnStatusIconsRoot.activeInHierarchy && ActiveTurnPortrait != ActivePortraitActor.None;
    public Sprite ActiveTurnPortraitSprite
    {
        get
        {
            switch (ActiveTurnPortrait)
            {
                case ActivePortraitActor.Corben: return corbenPortraitImage != null ? corbenPortraitImage.sprite : corbenTurnIcon;
                case ActivePortraitActor.Police: return policePortraitImage != null ? policePortraitImage.sprite : policeTurnIcon;
                case ActivePortraitActor.Mangalorian: return mangalorianPortraitImage != null ? mangalorianPortraitImage.sprite : mangalorianTurnIcon;
                case ActivePortraitActor.Zorg: return zorgPortraitImage != null ? zorgPortraitImage.sprite : zorgTurnIcon;
                default: return null;
            }
        }
    }
    public string CurrentStatusText => statusText != null ? statusText.text : string.Empty;
    public bool IsMarcUnlocked => currentLevel >= 2;
    public bool IsRocketUnlocked => currentLevel >= 3;
    public bool CanAcceptPlayerInput =>
        Phase == TurnPhase.PlayerTurn &&
        player != null &&
        !player.IsDead &&
        !GameplayPauseAndInstructions.IsGameplayFrozen;
    public bool IsReturningToMainMenu => returningToMainMenu;
    public bool IsActionOrTurnResolving =>
        Phase == TurnPhase.PlayerActionBusy ||
        Phase == TurnPhase.EnemyTurn ||
        ExplosiveBarrel2D.ActiveExplosionCount > 0 ||
        returningToMainMenu;

    private static int? pendingInitialLevel;
    public static void RequestInitialLevel(int levelNumber) => pendingInitialLevel = Mathf.Clamp(levelNumber, 1, 4);
    public static void ClearPendingInitialLevel() => pendingInitialLevel = null;

    private void Awake()
    {
        Instance = this;
        AutoWireMissingReferences();
    }

    private void AutoWireMissingReferences()
    {
        if (player == null) player = FindAnyObjectByType<CorbenController>();
        if (cameraFollow == null) cameraFollow = FindAnyObjectByType<PlataformerCameraFollow>();
        if (backgroundBoundsSource == null || backgroundBoundsSource.bounds.size.x < 10f)
        {
            backgroundBoundsSource = FindSceneBackgroundSpriteRenderer();
        }
        if (jumpButton == null) jumpButton = GameObject.Find("Jump")?.GetComponent<Button>();
        if (closeHitButton == null) closeHitButton = GameObject.Find("CloseHit")?.GetComponent<Button>();
        if (shotButton == null) shotButton = GameObject.Find("Shot")?.GetComponent<Button>();
        if (marcButton == null) marcButton = GameObject.Find("Marc")?.GetComponent<Button>();
        if (rocketButton == null) rocketButton = GameObject.Find("Rocket")?.GetComponent<Button>();
        if (finishRoundButton == null) finishRoundButton = GameObject.Find("FinishRound")?.GetComponent<Button>();
        if (statusText == null) statusText = GameObject.Find("TurnStatusText")?.GetComponent<TextMeshProUGUI>();
        if (statusText != null) statusText.raycastTarget = false;
        AutoWireTurnPortraitReferences();

        if (levelArenas.Count == 0)
        {
            GameObject arenasRoot = GameObject.Find("Arenas");
            if (arenasRoot != null)
            {
                for (int i = 1; i <= 4; i++)
                {
                    Transform t = arenasRoot.transform.Find($"Level{i}");
                    if (t != null) levelArenas.Add(t.gameObject);
                }
            }
        }
        if (levelStartPoints.Count == 0 && levelArenas.Count > 0)
        {
            for (int i = 0; i < levelArenas.Count; i++)
            {
                GameObject arena = levelArenas[i];
                Transform sp = arena != null ? arena.transform.Find($"StartPoint_{i + 1}") : null;
                levelStartPoints.Add(sp);
            }
        }
    }

    private void Start()
    {
        BindButton(jumpButton, OnJumpButtonClicked);
        BindButton(closeHitButton, OnCloseHitButtonClicked);
        BindButton(shotButton, OnShotButtonClicked);
        BindButton(marcButton, OnMarcButtonClicked);
        BindButton(rocketButton, OnRocketButtonClicked);
        BindButton(finishRoundButton, OnFinishRoundButtonClicked);

        EnsureActionBadges();
        EnsureCampaignOverlayUI();

        int startLevel = currentLevel;
        if (pendingInitialLevel.HasValue)
        {
            startLevel = pendingInitialLevel.Value;
            pendingInitialLevel = null;
        }

        if (levelArenas.Count > 0)
        {
            LoadLevel(Mathf.Clamp(startLevel, 1, levelArenas.Count));
        }
        else
        {
            CurrentArenaBounds = ComputeArenaBounds(null);
            RefreshActiveArenaEnemies();
            BeginPlayerTurn();
        }
    }

    private void Update()
    {
        bool frozen = GameplayPauseAndInstructions.IsGameplayFrozen;
        if (frozen != lastGameplayFrozenState)
        {
            lastGameplayFrozenState = frozen;
            UpdateUI();
        }
    }

    public void RefreshInteractableUI()
    {
        lastGameplayFrozenState = GameplayPauseAndInstructions.IsGameplayFrozen;
        UpdateUI();
    }

    private static SpriteRenderer FindSceneBackgroundSpriteRenderer()
    {
        Scene active = SceneManager.GetActiveScene();
        if (active.IsValid())
        {
            foreach (GameObject root in active.GetRootGameObjects())
            {
                if (root != null && root.name == "Background")
                {
                    SpriteRenderer sr = root.GetComponent<SpriteRenderer>();
                    if (sr != null) return sr;
                }
            }
        }

        SpriteRenderer best = null;
        float bestArea = 100f;
        foreach (SpriteRenderer sr in FindObjectsByType<SpriteRenderer>(FindObjectsInactive.Include))
        {
            if (sr == null) continue;
            float area = sr.bounds.size.x * sr.bounds.size.y;
            if (area > bestArea)
            {
                bestArea = area;
                best = sr;
            }
        }
        return best;
    }

    private static void BindButton(Button btn, UnityEngine.Events.UnityAction action)
    {
        if (btn == null) return;
        btn.onClick.RemoveListener(action);
        btn.onClick.AddListener(action);
    }

    /// <summary>Carga o reinicia un nivel específico (1..4), aislando arena, enemigos, PA y cámara.</summary>
    public void LoadLevel(int levelNumber)
    {
        ActiveLevelGeneration++;
        StopAllCoroutines();
        enemyPhaseCoroutine = null;
        playerActionCoroutine = null;

        foreach (Phase2Projectile proj in FindObjectsByType<Phase2Projectile>(FindObjectsInactive.Include))
        {
            if (proj != null) Destroy(proj.gameObject);
        }
        ExplosiveBarrel2D.CancelAllActiveExplosions();

        int maxLvl = Mathf.Max(1, levelArenas.Count);
        currentLevel = Mathf.Clamp(levelNumber, 1, maxLvl);
        Phase = TurnPhase.PlayerTurn;
        activeTurnEnemy = null;
        campaignVictory = false;
        returningToMainMenu = false;

        if (campaignOverlayPanel != null) campaignOverlayPanel.SetActive(false);

        GameObject activeArena = null;
        for (int i = 0; i < levelArenas.Count; i++)
        {
            GameObject arena = levelArenas[i];
            if (arena == null) continue;
            bool isTarget = (i + 1) == currentLevel;
            arena.SetActive(isTarget);
            if (isTarget) activeArena = arena;
        }

        // Posiciona a Corben en el StartPoint del nivel y limpia estado transitorio
        if (player != null)
        {
            Vector3 spawnPos = new Vector3(-7.72f, -2.45f, 0f);
            int spIdx = currentLevel - 1;
            if (spIdx >= 0 && spIdx < levelStartPoints.Count && levelStartPoints[spIdx] != null)
            {
                Vector3 sp = levelStartPoints[spIdx].position;
                spawnPos = new Vector3(sp.x, sp.y + 1.15f, 0f);
            }
            player.ResetForLevel(spawnPos);
        }

        // Reinicia objetos interactivos reutilizables (Box, Fuel, Stairs) de la arena activa
        ClimbableLadder2D.HideAllHoverFeedback();
        if (activeArena != null)
        {
            foreach (IPhase2LevelResettable resettable in activeArena.GetComponentsInChildren<IPhase2LevelResettable>(true))
            {
                resettable?.ResetForLevel();
            }
        }

        // Reinicia y registra SOLO los enemigos pertenecientes a la arena activa
        enemies.Clear();
        if (activeArena != null)
        {
            TurnEnemyBase[] arenaEnemies = activeArena.GetComponentsInChildren<TurnEnemyBase>(includeInactive: true);
            foreach (TurnEnemyBase enemy in arenaEnemies)
            {
                if (enemy == null) continue;
                enemy.ResetEnemyForLevel();
                if (enemy.IsAlive) enemies.Add(enemy);
            }
        }
        else
        {
            RefreshActiveArenaEnemies();
        }

        ClearAllEnemyHighlights();

        CurrentArenaBounds = ComputeArenaBounds(activeArena);

        // Actualiza los límites de cámara / mapa completo para la arena activa
        if (cameraFollow != null)
        {
            cameraFollow.ResetCameraForLevel(player != null ? player.transform : null, CurrentArenaBounds);
        }

        BeginPlayerTurn(isNewTurnStart: false);
    }

    public void AdvanceToNextLevel()
    {
        if (currentLevel < levelArenas.Count)
        {
            LoadLevel(currentLevel + 1);
        }
        else
        {
            LoadLevel(1);
        }
    }

    public void RetryCurrentLevel()
    {
        LoadLevel(currentLevel);
    }

    private void RefreshActiveArenaEnemies()
    {
        enemies.Clear();
        foreach (TurnEnemyBase e in FindObjectsByType<TurnEnemyBase>(FindObjectsInactive.Exclude))
        {
            if (e != null && e.IsAlive && e.gameObject.activeInHierarchy) enemies.Add(e);
        }
    }

    private Bounds ComputeArenaBounds(GameObject arena)
    {
        if (backgroundBoundsSource == null || backgroundBoundsSource.bounds.size.x < 10f)
        {
            backgroundBoundsSource = FindSceneBackgroundSpriteRenderer();
        }
        return backgroundBoundsSource != null
            ? backgroundBoundsSource.bounds
            : new Bounds(new Vector3(6.1f, 0f, 0f), new Vector3(29.97f, 10f, 1f));
    }

    private void StopRunningCoroutines()
    {
        if (enemyPhaseCoroutine != null)
        {
            StopCoroutine(enemyPhaseCoroutine);
            enemyPhaseCoroutine = null;
        }
        if (playerActionCoroutine != null)
        {
            StopCoroutine(playerActionCoroutine);
            playerActionCoroutine = null;
        }
    }

    private void ClearAllEnemyHighlights()
    {
        foreach (TurnEnemyBase enemy in enemies)
        {
            if (enemy != null) enemy.SetActiveTurnHighlight(false);
        }
        foreach (TurnEnemyBase enemy in FindObjectsByType<TurnEnemyBase>(FindObjectsInactive.Include))
        {
            if (enemy != null) enemy.SetActiveTurnHighlight(false);
        }
    }

    private void BeginPlayerTurn(bool isNewTurnStart = true)
    {
        if (Phase == TurnPhase.CombatEnded) return;
        ClearAllEnemyHighlights();
        activeTurnEnemy = null;
        if (player == null || player.IsDead)
        {
            NotifyPlayerDied();
            return;
        }

        if (isNewTurnStart) player.OnPlayerTurnStarted();
        currentAP = maxPlayerAP;
        Phase = TurnPhase.PlayerTurn;

        if (cameraFollow != null)
        {
            cameraFollow.EndEnemyPhaseOverview();
            cameraFollow.SetTarget(player.transform);
        }

        UpdateUI();
        SetActiveTurnPortrait(ActivePortraitActor.Corben);
        SetStatus(FormatPlayerTurnStatus());
    }

    private string FormatPlayerTurnStatus()
    {
        string levelPrefix = $"Nv {currentLevel}/{Mathf.Max(1, levelArenas.Count)}";
        if (currentAP <= 0.001f) return $"{levelPrefix} · 0 PA restantes (Pulsa Terminar turno)";
        if (player != null && player.HasJumpPenalty) return $"{levelPrefix} · ¡Salto a la mitad!";
        if (player != null && player.HasValidMark) return $"{levelPrefix} · Punto marcado";
        return levelPrefix;
    }

    // ---------------- Botones UI ----------------

    public void OnJumpButtonClicked()
    {
        if (!CanAcceptPlayerInput) return;

        if (player.ActiveMode == CorbenController.PlayerActionMode.Jump)
        {
            player.CancelActiveMode();
            SetStatus("Salto cancelado");
            return;
        }

        if (currentAP < player.ShortJumpAPCost)
        {
            SetStatus("PA insuficientes para Saltar");
            return;
        }

        player.EnterJumpMode();
        SetStatus("Haz clic en una plataforma válida (Clic derecho para cancelar)");
    }

    public void OnCloseHitButtonClicked()
    {
        if (!CanAcceptPlayerInput) return;

        if (player.ActiveMode == CorbenController.PlayerActionMode.CloseHit)
        {
            player.CancelActiveMode();
            SetStatus("Golpe cancelado");
            return;
        }

        if (!player.CanRepeatAction(CorbenController.PlayerActionKind.CloseHit))
        {
            SetStatus("No puedes repetir Golpe seguido (Salto reinicia)");
            return;
        }

        if (currentAP < player.MeleeAPCost)
        {
            SetStatus("PA insuficientes para Golpe");
            return;
        }

        enemies.RemoveAll(e => e == null || !e.IsAlive || !e.gameObject.activeInHierarchy);
        if (!player.EnterCloseHitMode(enemies))
        {
            SetStatus("¡Sin enemigos a alcance cuerpo a cuerpo!");
            return;
        }
    }

    public void OnShotButtonClicked()
    {
        if (!CanAcceptPlayerInput) return;

        if (player.ActiveMode == CorbenController.PlayerActionMode.Shot)
        {
            player.CancelActiveMode();
            SetStatus("Disparo cancelado");
            return;
        }

        if (player.ShotUsedThisTurn)
        {
            SetStatus("Ya has usado Disparo este turno (1 por turno)");
            return;
        }

        if (currentAP < player.ShotAPCost)
        {
            SetStatus("PA insuficientes para Disparo");
            return;
        }

        player.EnterShotMode();
    }

    public void OnMarcButtonClicked()
    {
        if (!CanAcceptPlayerInput) return;

        if (!IsMarcUnlocked)
        {
            SetStatus("Marca se desbloquea en el Nivel 2");
            return;
        }

        if (player.ActiveMode == CorbenController.PlayerActionMode.Marc)
        {
            player.CancelActiveMode();
            SetStatus("Marca cancelada");
            return;
        }

        if (player.MarcUsedThisTurn)
        {
            SetStatus("Ya has usado Marca este turno (1 por turno)");
            return;
        }

        if (currentAP < player.MarcMinimumAPToUse - 0.001f)
        {
            SetStatus("Necesitas 2 PA para Marca (1 PA Marca + 1 PA Disparo)");
            return;
        }

        player.EnterMarcMode();
    }

    public void OnRocketButtonClicked()
    {
        if (!CanAcceptPlayerInput) return;

        if (!IsRocketUnlocked)
        {
            SetStatus("Cohete se desbloquea en el Nivel 3");
            return;
        }

        if (player.ActiveMode == CorbenController.PlayerActionMode.Rocket)
        {
            player.CancelActiveMode();
            SetStatus("Cohete cancelado");
            return;
        }

        if (player.RocketUsedThisTurn)
        {
            SetStatus("Ya has usado Cohete este turno (1 por turno)");
            return;
        }

        if (currentAP < player.RocketAPCost)
        {
            SetStatus("PA insuficientes para Cohete");
            return;
        }

        player.EnterRocketMode();
    }

    public void OnFinishRoundButtonClicked()
    {
        if (!CanAcceptPlayerInput || ExplosiveBarrel2D.ActiveExplosionCount > 0) return;
        player.CancelActiveMode();
        StartEnemyPhase();
    }

    // ---------------- Ejecución de acciones y turnos ----------------

    public void ExecutePlayerAction(float apCost, IEnumerator actionRoutine, CorbenController.PlayerActionKind actionKind = CorbenController.PlayerActionKind.None)
    {
        if (!CanAcceptPlayerInput || currentAP < apCost - 0.001f) return;

        if (player != null)
        {
            if (actionKind == CorbenController.PlayerActionKind.Shot && player.ShotUsedThisTurn)
            {
                SetStatus("Ya has usado Disparo este turno (1 por turno)");
                return;
            }
            if (actionKind == CorbenController.PlayerActionKind.Marc &&
                (!IsMarcUnlocked || player.MarcUsedThisTurn || currentAP < player.MarcMinimumAPToUse - 0.001f))
            {
                SetStatus(!IsMarcUnlocked
                    ? "Marca se desbloquea en el Nivel 2"
                    : (player.MarcUsedThisTurn ? "Ya has usado Marca este turno (1 por turno)" : "Necesitas 2 PA para Marca (1 PA Marca + 1 PA Disparo)"));
                return;
            }
            if (actionKind == CorbenController.PlayerActionKind.Rocket && (!IsRocketUnlocked || player.RocketUsedThisTurn))
            {
                SetStatus(!IsRocketUnlocked ? "Cohete se desbloquea en el Nivel 3" : "Ya has usado Cohete este turno (1 por turno)");
                return;
            }
            if (actionKind == CorbenController.PlayerActionKind.CloseHit && !player.CanRepeatAction(CorbenController.PlayerActionKind.CloseHit))
            {
                SetStatus("No puedes repetir Golpe seguido (Salto reinicia)");
                return;
            }
        }

        playerActionCoroutine = StartCoroutine(PlayerActionCoroutine(apCost, actionRoutine, actionKind));
    }

    private IEnumerator PlayerActionCoroutine(float apCost, IEnumerator actionRoutine, CorbenController.PlayerActionKind actionKind)
    {
        int gen = ActiveLevelGeneration;
        Phase = TurnPhase.PlayerActionBusy;
        ClimbableLadder2D.HideAllHoverFeedback();
        currentAP = Mathf.Max(0f, Mathf.Round((currentAP - apCost) * 2f) * 0.5f);
        UpdateUI();

        if (actionRoutine != null) yield return StartCoroutine(actionRoutine);
        if (gen != ActiveLevelGeneration) yield break;
        while (ExplosiveBarrel2D.ActiveExplosionCount > 0)
        {
            if (gen != ActiveLevelGeneration) yield break;
            yield return null;
        }
        playerActionCoroutine = null;

        if (gen != ActiveLevelGeneration || Phase == TurnPhase.CombatEnded) yield break;
        if (player != null && actionKind != CorbenController.PlayerActionKind.None)
        {
            player.RecordCompletedAction(actionKind);
        }

        if (player == null || player.IsDead)
        {
            NotifyPlayerDied();
            yield break;
        }

        enemies.RemoveAll(e => e == null || !e.IsAlive || !e.gameObject.activeInHierarchy);
        if (enemies.Count == 0)
        {
            TriggerVictory();
            yield break;
        }

        // El turno del jugador SOLO termina cuando el usuario pulsa FinishRound (incluso con 0 PA)
        Phase = TurnPhase.PlayerTurn;
        UpdateUI();
        SetStatus(FormatPlayerTurnStatus());
    }

    private void StartEnemyPhase()
    {
        if (Phase == TurnPhase.CombatEnded) return;
        if (enemyPhaseCoroutine != null) StopCoroutine(enemyPhaseCoroutine);
        enemyPhaseCoroutine = StartCoroutine(EnemyPhaseRoutine());
    }

    private IEnumerator EnemyPhaseRoutine()
    {
        int gen = ActiveLevelGeneration;
        Phase = TurnPhase.EnemyTurn;
        ClearAllEnemyHighlights();
        activeTurnEnemy = null;
        SetActiveTurnPortrait(ActivePortraitActor.None);
        if (player != null) player.OnPlayerTurnEnded();
        if (cameraFollow != null) cameraFollow.BeginEnemyPhaseOverview();
        UpdateUI();
        SetStatus(string.Empty);

        float overviewWait = cameraFollow != null ? cameraFollow.OverviewTransitionDuration + 0.04f : 0f;
        yield return new WaitForSeconds(Mathf.Max(delayBeforeEnemyPhase, overviewWait));
        if (gen != ActiveLevelGeneration || Phase == TurnPhase.CombatEnded)
        {
            ClearAllEnemyHighlights();
            activeTurnEnemy = null;
            SetActiveTurnPortrait(ActivePortraitActor.None);
            yield break;
        }

        List<TurnEnemyBase> snapshot = new List<TurnEnemyBase>(enemies);
        foreach (TurnEnemyBase enemy in snapshot)
        {
            if (gen != ActiveLevelGeneration || Phase == TurnPhase.CombatEnded || player == null || player.IsDead)
            {
                ClearAllEnemyHighlights();
                activeTurnEnemy = null;
                SetActiveTurnPortrait(ActivePortraitActor.None);
                yield break;
            }
            if (enemy == null || !enemy.IsAlive || !enemy.gameObject.activeInHierarchy) continue;

            ClearAllEnemyHighlights();
            enemy.SetActiveTurnHighlight(true);
            activeTurnEnemy = enemy;
            SetActiveTurnPortraitForEnemy(enemy);

            yield return StartCoroutine(enemy.ExecuteEnemyTurn(player, this));
            if (gen != ActiveLevelGeneration)
            {
                ClearAllEnemyHighlights();
                activeTurnEnemy = null;
                yield break;
            }
            while (ExplosiveBarrel2D.ActiveExplosionCount > 0)
            {
                if (gen != ActiveLevelGeneration)
                {
                    ClearAllEnemyHighlights();
                    activeTurnEnemy = null;
                    yield break;
                }
                yield return null;
            }

            if (enemy != null) enemy.SetActiveTurnHighlight(false);
            activeTurnEnemy = null;
            SetActiveTurnPortrait(ActivePortraitActor.None);
            if (gen != ActiveLevelGeneration || Phase == TurnPhase.CombatEnded || player == null || player.IsDead)
            {
                ClearAllEnemyHighlights();
                SetActiveTurnPortrait(ActivePortraitActor.None);
                yield break;
            }
            yield return new WaitForSeconds(delayBetweenEnemies);
            if (gen != ActiveLevelGeneration)
            {
                ClearAllEnemyHighlights();
                yield break;
            }
        }

        ClearAllEnemyHighlights();
        activeTurnEnemy = null;
        if (gen != ActiveLevelGeneration) yield break;
        enemies.RemoveAll(e => e == null || !e.IsAlive || !e.gameObject.activeInHierarchy);
        if (enemies.Count == 0 && player != null && !player.IsDead)
        {
            TriggerVictory();
            yield break;
        }

        enemyPhaseCoroutine = null;
        BeginPlayerTurn(isNewTurnStart: true);
    }

    /// <summary>Saca inmediatamente al enemigo del orden de turnos al morir.</summary>
    public void UnregisterEnemy(TurnEnemyBase enemy)
    {
        enemies.Remove(enemy);
        enemies.RemoveAll(e => e == null || !e.IsAlive);

        if (enemy != null && enemy == activeTurnEnemy)
        {
            activeTurnEnemy = null;
            SetActiveTurnPortrait(ActivePortraitActor.None);
        }

        if (enemies.Count == 0 && player != null && !player.IsDead && Phase != TurnPhase.CombatEnded)
        {
            TriggerVictory();
        }
    }

    /// <summary>Detiene el combate en cuanto muere Corben.</summary>
    public void NotifyPlayerDied()
    {
        if (Phase == TurnPhase.CombatEnded) return;
        Phase = TurnPhase.CombatEnded;
        campaignVictory = false;
        activeTurnEnemy = null;

        if (enemyPhaseCoroutine != null)
        {
            StopCoroutine(enemyPhaseCoroutine);
            enemyPhaseCoroutine = null;
        }

        ClearAllEnemyHighlights();
        SetActiveTurnPortrait(ActivePortraitActor.None);
        if (cameraFollow != null) cameraFollow.EndEnemyPhaseOverview();
        if (player != null) player.CancelActiveMode();
        UpdateUI();
        SetStatus("DERROTA");
        ShowCampaignOverlay(victory: false);
    }

    private void TriggerVictory()
    {
        if (Phase == TurnPhase.CombatEnded) return;
        Phase = TurnPhase.CombatEnded;
        campaignVictory = true;
        activeTurnEnemy = null;

        if (enemyPhaseCoroutine != null)
        {
            StopCoroutine(enemyPhaseCoroutine);
            enemyPhaseCoroutine = null;
        }
        ClearAllEnemyHighlights();
        SetActiveTurnPortrait(ActivePortraitActor.None);
        if (cameraFollow != null) cameraFollow.EndEnemyPhaseOverview();
        if (player != null) player.CancelActiveMode();
        UpdateUI();

        bool isFinal = currentLevel >= levelArenas.Count && levelArenas.Count > 0;
        SetStatus(isFinal ? "¡CAMPAÑA COMPLETADA!" : "¡VICTORIA!");
        ShowCampaignOverlay(victory: true);

        if (isFinal && !returningToMainMenu)
        {
            returningToMainMenu = true;
            StartCoroutine(ReturnToMainMenuAfterFinalVictoryRoutine(ActiveLevelGeneration));
        }
    }

    private IEnumerator ReturnToMainMenuAfterFinalVictoryRoutine(int levelGeneration)
    {
        yield return new WaitForSecondsRealtime(Mathf.Max(0.2f, finalVictoryReturnDelay));
        if (levelGeneration != ActiveLevelGeneration || !returningToMainMenu) yield break;

        SceneTransitionManager.EnsureInstance().TransitionToScene(
            mainMenuSceneName,
            delayBeforeFade: 0f,
            fadeOutDuration: finalVictoryFadeOut,
            fadeInDuration: finalVictoryFadeIn);
    }

    // ---------------- UI y Badges ----------------

    public void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
    }

    private void AutoWireTurnPortraitReferences()
    {
        if (turnStatusIconsRoot == null)
        {
            if (statusText != null && statusText.transform.parent != null)
            {
                Transform sibling = statusText.transform.parent.Find("TurnStatusIcons");
                if (sibling != null) turnStatusIconsRoot = sibling.gameObject;
            }
            if (turnStatusIconsRoot == null)
            {
                turnStatusIconsRoot = GameObject.Find("TurnStatusIcons");
            }
        }

        if (turnStatusIconsRoot == null) return;

        Image rootImg = turnStatusIconsRoot.GetComponent<Image>();
        if (rootImg != null) rootImg.raycastTarget = false;

        if (corbenPortraitImage == null) corbenPortraitImage = turnStatusIconsRoot.transform.Find("Corben")?.GetComponent<Image>();
        if (policePortraitImage == null) policePortraitImage = turnStatusIconsRoot.transform.Find("Police")?.GetComponent<Image>();
        if (mangalorianPortraitImage == null) mangalorianPortraitImage = turnStatusIconsRoot.transform.Find("Mongolore")?.GetComponent<Image>();
        if (zorgPortraitImage == null) zorgPortraitImage = turnStatusIconsRoot.transform.Find("Zorg")?.GetComponent<Image>();

        ConfigurePortraitImage(corbenPortraitImage, ref corbenTurnIcon);
        ConfigurePortraitImage(policePortraitImage, ref policeTurnIcon);
        ConfigurePortraitImage(mangalorianPortraitImage, ref mangalorianTurnIcon);
        ConfigurePortraitImage(zorgPortraitImage, ref zorgTurnIcon);
    }

    private static void ConfigurePortraitImage(Image img, ref Sprite fallbackSprite)
    {
        if (img == null) return;
        img.raycastTarget = false;
        img.preserveAspect = true;
        if (img.sprite == null && fallbackSprite != null) img.sprite = fallbackSprite;
        else if (fallbackSprite == null && img.sprite != null) fallbackSprite = img.sprite;
    }

    private void SetActiveTurnPortraitForEnemy(TurnEnemyBase enemy)
    {
        if (enemy == null || !enemy.IsAlive || !enemy.gameObject.activeInHierarchy)
        {
            SetActiveTurnPortrait(ActivePortraitActor.None);
            return;
        }

        if (enemy is ZorgBossEnemy) SetActiveTurnPortrait(ActivePortraitActor.Zorg);
        else if (enemy is MangalorianEnemy) SetActiveTurnPortrait(ActivePortraitActor.Mangalorian);
        else if (enemy is PoliceOfficerEnemy) SetActiveTurnPortrait(ActivePortraitActor.Police);
        else SetActiveTurnPortrait(ActivePortraitActor.None);
    }

    private void SetActiveTurnPortrait(ActivePortraitActor actor)
    {
        ActiveTurnPortrait = actor;
        if (turnStatusIconsRoot != null)
        {
            turnStatusIconsRoot.SetActive(actor != ActivePortraitActor.None);
        }

        SetTurnPortraitSlot(corbenPortraitImage, corbenTurnIcon, actor == ActivePortraitActor.Corben);
        SetTurnPortraitSlot(policePortraitImage, policeTurnIcon, actor == ActivePortraitActor.Police);
        SetTurnPortraitSlot(mangalorianPortraitImage, mangalorianTurnIcon, actor == ActivePortraitActor.Mangalorian);
        SetTurnPortraitSlot(zorgPortraitImage, zorgTurnIcon, actor == ActivePortraitActor.Zorg);
    }

    private static void SetTurnPortraitSlot(Image img, Sprite sprite, bool active)
    {
        if (img == null) return;
        if (sprite != null && img.sprite == null) img.sprite = sprite;
        img.raycastTarget = false;
        img.preserveAspect = true;
        img.gameObject.SetActive(active);
    }

    private void EnsureActionBadges()
    {
        if (closeHitButton != null && closeHitBadgeText == null)
        {
            closeHitBadgeText = CreateBadgeOverlay(closeHitButton.transform, "CloseHitBadge");
        }
        if (shotButton != null && shotBadgeText == null)
        {
            shotBadgeText = CreateBadgeOverlay(shotButton.transform, "ShotBadge");
        }
        if (marcButton != null && marcBadgeText == null)
        {
            marcBadgeText = CreateBadgeOverlay(marcButton.transform, "MarcBadge");
        }
        if (rocketButton != null && rocketBadgeText == null)
        {
            rocketBadgeText = CreateBadgeOverlay(rocketButton.transform, "RocketBadge");
        }
    }

    private TextMeshProUGUI CreateBadgeOverlay(Transform parent, string name)
    {
        Transform existing = parent.Find(name);
        if (existing != null) return existing.GetComponent<TextMeshProUGUI>();

        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        RectTransform rt = go.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        TextMeshProUGUI tmp = go.AddComponent<TextMeshProUGUI>();
        if (apText != null && apText.font != null) tmp.font = apText.font;
        else if (statusText != null && statusText.font != null) tmp.font = statusText.font;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.fontSize = 16f;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 10f;
        tmp.fontSizeMax = 16f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.raycastTarget = false;
        tmp.outlineWidth = 0.25f;
        tmp.outlineColor = Color.black;
        go.SetActive(false);
        return tmp;
    }

    private void EnsureCampaignOverlayUI()
    {
        if (campaignOverlayPanel != null) return;
        Canvas canvas = jumpButton != null ? jumpButton.GetComponentInParent<Canvas>() : FindAnyObjectByType<Canvas>();
        if (canvas == null) return;

        Transform existing = canvas.transform.Find("CampaignOverlayPanel");
        if (existing != null)
        {
            campaignOverlayPanel = existing.gameObject;
            campaignTitleText = existing.Find("Title")?.GetComponent<TextMeshProUGUI>();
            campaignSubtitleText = existing.Find("Subtitle")?.GetComponent<TextMeshProUGUI>();
            campaignActionButton = existing.Find("ActionButton")?.GetComponent<Button>();
            campaignActionLabel = campaignActionButton != null ? campaignActionButton.GetComponentInChildren<TextMeshProUGUI>(true) : null;
            return;
        }

        campaignOverlayPanel = new GameObject("CampaignOverlayPanel");
        campaignOverlayPanel.transform.SetParent(canvas.transform, false);
        RectTransform prt = campaignOverlayPanel.AddComponent<RectTransform>();
        prt.anchorMin = new Vector2(0.5f, 0.55f);
        prt.anchorMax = new Vector2(0.5f, 0.55f);
        prt.sizeDelta = new Vector2(560f, 225f);

        Image pImg = campaignOverlayPanel.AddComponent<Image>();
        pImg.color = new Color(0.06f, 0.08f, 0.14f, 0.94f);

        TMP_FontAsset uiFont = (statusText != null && statusText.font != null)
            ? statusText.font
            : (apText != null ? apText.font : TMP_Settings.defaultFontAsset);

        GameObject titleGO = new GameObject("Title");
        titleGO.transform.SetParent(campaignOverlayPanel.transform, false);
        RectTransform trt = titleGO.AddComponent<RectTransform>();
        trt.anchorMin = new Vector2(0f, 0.62f);
        trt.anchorMax = new Vector2(1f, 0.95f);
        trt.offsetMin = new Vector2(18f, 0f);
        trt.offsetMax = new Vector2(-18f, 0f);

        campaignTitleText = titleGO.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) campaignTitleText.font = uiFont;
        campaignTitleText.fontSize = 36f;
        campaignTitleText.fontStyle = FontStyles.Bold;
        campaignTitleText.alignment = TextAlignmentOptions.Center;
        campaignTitleText.raycastTarget = false;

        GameObject subGO = new GameObject("Subtitle");
        subGO.transform.SetParent(campaignOverlayPanel.transform, false);
        RectTransform srt = subGO.AddComponent<RectTransform>();
        srt.anchorMin = new Vector2(0f, 0.36f);
        srt.anchorMax = new Vector2(1f, 0.62f);
        srt.offsetMin = new Vector2(20f, 0f);
        srt.offsetMax = new Vector2(-20f, 0f);

        campaignSubtitleText = subGO.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) campaignSubtitleText.font = uiFont;
        campaignSubtitleText.fontSize = 23f;
        campaignSubtitleText.alignment = TextAlignmentOptions.Center;
        campaignSubtitleText.color = new Color(0.88f, 0.94f, 1f, 1f);
        campaignSubtitleText.raycastTarget = false;

        GameObject btnGO = new GameObject("ActionButton");
        btnGO.transform.SetParent(campaignOverlayPanel.transform, false);
        RectTransform brt = btnGO.AddComponent<RectTransform>();
        brt.anchorMin = new Vector2(0.16f, 0.10f);
        brt.anchorMax = new Vector2(0.84f, 0.34f);
        brt.offsetMin = Vector2.zero;
        brt.offsetMax = Vector2.zero;

        Image bImg = btnGO.AddComponent<Image>();
        bImg.color = new Color(0.18f, 0.55f, 0.85f, 1f);
        campaignActionButton = btnGO.AddComponent<Button>();
        campaignActionButton.targetGraphic = bImg;
        campaignActionButton.onClick.AddListener(OnCampaignOverlayButtonClicked);

        GameObject lblGO = new GameObject("Label");
        lblGO.transform.SetParent(btnGO.transform, false);
        RectTransform lrt = lblGO.AddComponent<RectTransform>();
        lrt.anchorMin = Vector2.zero;
        lrt.anchorMax = Vector2.one;
        lrt.offsetMin = Vector2.zero;
        lrt.offsetMax = Vector2.zero;

        campaignActionLabel = lblGO.AddComponent<TextMeshProUGUI>();
        if (uiFont != null) campaignActionLabel.font = uiFont;
        campaignActionLabel.fontSize = 24f;
        campaignActionLabel.fontStyle = FontStyles.Bold;
        campaignActionLabel.alignment = TextAlignmentOptions.Center;
        campaignActionLabel.color = Color.white;
        campaignActionLabel.raycastTarget = false;

        campaignOverlayPanel.SetActive(false);
    }

    private void OnCampaignOverlayButtonClicked()
    {
        if (campaignVictory) AdvanceToNextLevel();
        else RetryCurrentLevel();
    }

    private void ShowCampaignOverlay(bool victory)
    {
        EnsureCampaignOverlayUI();
        if (campaignOverlayPanel == null) return;

        campaignOverlayPanel.SetActive(true);
        bool hasNext = victory && currentLevel < levelArenas.Count;
        bool isFinalVictory = victory && !hasNext;

        if (campaignTitleText != null)
        {
            if (hasNext) campaignTitleText.text = $"¡NIVEL {currentLevel} SUPERADO!";
            else if (victory) campaignTitleText.text = "¡CAMPAÑA COMPLETADA!";
            else campaignTitleText.text = "DERROTA";

            campaignTitleText.color = victory ? new Color(0.35f, 1f, 0.55f, 1f) : new Color(1f, 0.35f, 0.35f, 1f);
        }

        if (campaignSubtitleText != null)
        {
            if (hasNext) campaignSubtitleText.text = "¡Sector despejado! Prepárate para el siguiente nivel.";
            else if (isFinalVictory) campaignSubtitleText.text = "¡Has derrotado a Zorg!\nVolviendo al menú principal...";
            else campaignSubtitleText.text = "Corben ha caído en combate.";
        }

        if (campaignActionButton != null)
        {
            campaignActionButton.gameObject.SetActive(!isFinalVictory);
            campaignActionButton.interactable = !isFinalVictory;
        }

        if (campaignActionLabel != null && !isFinalVictory)
        {
            if (hasNext) campaignActionLabel.text = $"SIGUIENTE NIVEL (Nv {currentLevel + 1})";
            else campaignActionLabel.text = "REINTENTAR NIVEL";
        }
    }

    public string GetCloseHitBadgeText() => closeHitBadgeText != null && closeHitBadgeText.gameObject.activeSelf ? closeHitBadgeText.text : string.Empty;
    public string GetShotBadgeText() => shotBadgeText != null && shotBadgeText.gameObject.activeSelf ? shotBadgeText.text : string.Empty;
    public string GetMarcBadgeText() => marcBadgeText != null && marcBadgeText.gameObject.activeSelf ? marcBadgeText.text : string.Empty;
    public string GetRocketBadgeText() => rocketBadgeText != null && rocketBadgeText.gameObject.activeSelf ? rocketBadgeText.text : string.Empty;
    public bool IsCampaignOverlayVisible => campaignOverlayPanel != null && campaignOverlayPanel.activeSelf;
    public Button GetCampaignActionButton() => campaignActionButton;

    private void UpdateUI()
    {
        lastGameplayFrozenState = GameplayPauseAndInstructions.IsGameplayFrozen;
        bool interactable = CanAcceptPlayerInput;
        if (jumpButton != null) jumpButton.interactable = interactable && currentAP >= (player != null ? player.ShortJumpAPCost : 0.5f);
        if (closeHitButton != null)
        {
            bool repeatBlocked = player != null && !player.CanRepeatAction(CorbenController.PlayerActionKind.CloseHit);
            bool hasAP = currentAP >= (player != null ? player.MeleeAPCost : 1.0f) - 0.001f;
            closeHitButton.interactable = interactable && !repeatBlocked && hasAP;
            UpdateAbilityVisualState(closeHitButton, closeHitBadgeText, true, string.Empty, 0, repeatBlocked, string.Empty);
        }
        if (shotButton != null)
        {
            bool usedTurn = player != null && player.ShotUsedThisTurn;
            bool hasAP = currentAP >= (player != null ? player.ShotAPCost : 1.0f) - 0.001f;
            shotButton.interactable = interactable && !usedTurn && hasAP;
            string extraStatus = usedTurn ? "USADO\n1/TURNO" : string.Empty;
            UpdateAbilityVisualState(shotButton, shotBadgeText, true, string.Empty, 0, false, extraStatus);
        }
        if (finishRoundButton != null) finishRoundButton.interactable = interactable;

        if (marcButton != null)
        {
            bool usedTurn = player != null && player.MarcUsedThisTurn;
            bool enoughAP = player == null || currentAP >= player.MarcMinimumAPToUse - 0.001f;
            bool ok = interactable && IsMarcUnlocked && !usedTurn && enoughAP;
            marcButton.interactable = ok;
            string extraStatus = usedTurn ? "USADO\n1/TURNO" : (!enoughAP ? "FALTAN\n2 PA" : string.Empty);
            UpdateAbilityVisualState(marcButton, marcBadgeText, IsMarcUnlocked, "BLOQ.\nNv 2", 0, false, extraStatus);
        }

        if (rocketButton != null)
        {
            bool usedTurn = player != null && player.RocketUsedThisTurn;
            bool hasAP = currentAP >= (player != null ? player.RocketAPCost : 1.0f) - 0.001f;
            bool ok = interactable && IsRocketUnlocked && !usedTurn && hasAP;
            rocketButton.interactable = ok;
            string extraStatus = usedTurn ? "USADO\n1/TURNO" : string.Empty;
            UpdateAbilityVisualState(rocketButton, rocketBadgeText, IsRocketUnlocked, "BLOQ.\nNv 3", 0, false, extraStatus);
        }

        if (apText != null)
        {
            apText.text = $"PA {currentAP:0.#}/{maxPlayerAP:0.#}";
        }

        int step = Mathf.RoundToInt(currentAP * 2f); // 0, 1 (0.5), 2 (1.0), 3 (1.5), 4 (2.0)
        if (ap05Obj != null) ap05Obj.SetActive(step == 1);
        if (ap10Obj != null) ap10Obj.SetActive(step == 2);
        if (ap15Obj != null) ap15Obj.SetActive(step == 3);
        if (ap20Obj != null) ap20Obj.SetActive(step >= 4);
    }

    private static void UpdateAbilityVisualState(
        Button btn,
        TextMeshProUGUI badge,
        bool unlocked,
        string lockText,
        int cooldown,
        bool repeatBlocked,
        string customReasonText)
    {
        Image img = btn.GetComponent<Image>();
        bool hasCustom = !string.IsNullOrEmpty(customReasonText);
        if (img != null)
        {
            img.color = !unlocked
                ? new Color(0.4f, 0.4f, 0.45f, 0.72f)
                : ((cooldown > 0 || repeatBlocked || hasCustom) ? new Color(0.65f, 0.65f, 0.7f, 0.85f) : Color.white);
        }

        if (badge == null) return;
        if (!unlocked)
        {
            badge.gameObject.SetActive(true);
            badge.text = lockText;
            badge.color = new Color(1f, 0.45f, 0.35f, 1f);
        }
        else if (cooldown > 0)
        {
            badge.gameObject.SetActive(true);
            badge.text = $"ENF. {cooldown}";
            badge.color = new Color(1f, 0.85f, 0.3f, 1f);
        }
        else if (hasCustom)
        {
            badge.gameObject.SetActive(true);
            badge.text = customReasonText;
            badge.color = new Color(1f, 0.8f, 0.35f, 1f);
        }
        else if (repeatBlocked)
        {
            badge.gameObject.SetActive(true);
            badge.text = "NO\nREPETIR";
            badge.color = new Color(1f, 0.55f, 0.3f, 1f);
        }
        else
        {
            badge.gameObject.SetActive(false);
        }
    }

    public IReadOnlyList<TurnEnemyBase> ActiveEnemies => enemies;
}
