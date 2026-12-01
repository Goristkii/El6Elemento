using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Controla a Corben en la Fase 2 por turnos:
/// - Salud y barra superior.
/// - Salto interactivo con previsualización en arco (0.5 AP hasta 2.5u, 1 AP hasta 5u) y máquina de estados Animator.
/// - Golpe cuerpo a cuerpo (CloseHit, 1 AP, 25 daño + retroceso horizontal respetando obstáculos/caídas).
/// </summary>
[RequireComponent(typeof(ForcedDisplacement2D))]
public class CorbenController : MonoBehaviour, IDanable
{
    public struct JumpTrajectory
    {
        public Vector3 startRoot;
        public Vector3 endRoot;
        public float rootApexY;
        public Vector3 startFeet;
        public Vector3 endFeet;
        public float feetApexY;
        public Vector3 startBody;
        public Vector3 endBody;
        public float bodyApexY;
        public Vector3 rootToFeetOffset;
        public float rawDistance;
        public float effectiveDistance;
        public float apCost;
        public float duration;
        public bool foundGround;
    }

    private static readonly int AnimStateHash = Animator.StringToHash("AnimState");
    public const int AnimIdle = 0;
    public const int AnimJumpPrep = 1;
    public const int AnimJumpAir = 2;
    public const int AnimJumpLand = 3;
    public const int AnimHit = 4;

    private static Sprite solidPillSpriteCache;

    public enum PlayerActionMode
    {
        None,
        Jump,
        CloseHit,
        Shot,
        Marc,
        Rocket
    }

    public enum PlayerActionKind
    {
        None,
        Jump,
        CloseHit,
        Shot,
        Marc,
        Rocket,
        Climb
    }

    [Header("Salud")]
    [SerializeField] private int maxHealth = 100;
    [SerializeField] private Phase2OverheadBar overheadBar;

    [Header("Visual, Animación y Puntos de Ataque")]
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Transform baseAttackPoint;
    [SerializeField] private Transform marcLaunchPoint;
    [SerializeField] private Transform rocketLaunchPoint;
    [SerializeField] private Sprite vfxSparkSprite;
    [SerializeField] private Sprite vfxGlowSprite;

    [Header("Cuerpo a cuerpo (CloseHit)")]
    [SerializeField] private float meleeAPCost = 1.0f;
    [SerializeField] private int meleeDamage = 25;
    [SerializeField] private float meleeRange = 2.75f;
    [SerializeField] private float meleeHeightTolerance = 1.25f;
    [SerializeField] private float meleePoseDuration = 0.22f;
    [SerializeField] private float knockbackDistance = 1.6f;
    [SerializeField] private float knockbackSpeed = 10f;

    [Header("Disparo (Shot / Guided Shot)")]
    [SerializeField] private float shotAPCost = 1.0f;
    [SerializeField] private int normalShotDamage = 20;
    [SerializeField] private float normalShotRange = 18f;
    [SerializeField] private float normalShotSpeed = 24f;
    [SerializeField] private int guidedShotDamage = 18;
    [SerializeField] private float guidedShotRange = 22f;
    [SerializeField] private float guidedShotSpeed = 20f;
    [SerializeField] private float guidedTurnRate = 480f;

    [Header("Marca (Marc - Nivel 2+)")]
    [SerializeField] private float marcAPCost = 1.0f;
    [SerializeField] private float marcRange = 18f;
    [SerializeField] private int marcDurationTurns = 1;
    [SerializeField] private int marcCooldownTurns = 0;

    [Header("Cohete (Rocket - Nivel 3+)")]
    [SerializeField] private float rocketAPCost = 1.0f;
    [SerializeField] private int rocketCooldownTurns = 0;
    [SerializeField] private int rocketDamage = 30;
    [SerializeField] private float rocketExplosionRadius = 2.4f;
    [SerializeField] private float rocketKnockbackDistance = 2.4f;
    [SerializeField] private float rocketKnockbackSpeed = 11f;
    [SerializeField] private float rocketRange = 16f;
    [SerializeField] private float rocketSpeed = 15f;

    [Header("Salto por turnos (Jump)")]
    [SerializeField] private float shortJumpMaxDistance = 2.5f;
    [SerializeField] private float shortJumpAPCost = 0.5f;
    [SerializeField] private float longJumpMaxDistance = 5.0f;
    [SerializeField] private float longJumpAPCost = 1.0f;
    [SerializeField] private float upwardHeightWeight = 0.95f;
    [SerializeField] private float downwardHeightWeight = 0.35f;
    [SerializeField] private float jumpDurationMin = 0.26f;
    [SerializeField] private float jumpDurationMax = 0.58f;
    [SerializeField] private float jumpArcBonusHeight = 0.9f;
    [SerializeField] private float landingPoseDuration = 0.18f;

    [Header("Máscaras de colisión")]
    [SerializeField] private LayerMask groundMask;
    [SerializeField] private LayerMask enemyMask;
    [SerializeField] private LayerMask obstacleMask;

    private ForcedDisplacement2D forcedDisplacement;
    private Camera mainCam;
    private int currentHealth;
    private float jumpRangeMultiplier = 1f;
    private int jumpModifierTurnsRemaining = 0;

    private float baseAtkLocalX = 0.79f;
    private float marcLaunchLocalX = 0.61f;
    private float rocketLaunchLocalX = 0.75f;

    // Estado de habilidades (límites por turno para Disparo, Marca y Cohete)
    private int marcCooldownRemaining = 0;
    private int marcTurnsRemaining = 0;
    private bool shotUsedThisTurn = false;
    private bool marcUsedThisTurn = false;
    private bool rocketUsedThisTurn = false;
    private int rocketCooldownRemaining = 0;
    private bool hasFixedMarkPoint = false;
    private Vector3 markedWorldPoint;
    private LineRenderer activeMarkRing;
    private readonly List<TurnEnemyBase> cachedMeleeTargets = new List<TurnEnemyBase>();
    private readonly List<BreakableBox2D> cachedMeleeBoxes = new List<BreakableBox2D>();
    private TurnEnemyBase hoveredMeleeTarget;
    private readonly List<Vector3> cachedShotPreviewPath = new List<Vector3>();
    private bool cachedShotPreviewHasPath = false;
    private float nextPreviewPathTime = 0f;
    private Vector3 lastPreviewPathGoal;

    // Previsualización compartida de acciones
    private LineRenderer previewArc;
    private LineRenderer previewCircle;
    private LineRenderer targetHighlightRing;
    private GameObject landingMarker;
    private SpriteRenderer landingMarkerSR;
    private GameObject previewLabelRoot;
    private SpriteRenderer previewLabelBackdropSR;
    private TextMeshPro previewLabelText;

    public int CurrentHealth => currentHealth;
    public int MaxHealth => maxHealth;
    public bool IsDead { get; private set; }
    public PlayerActionMode ActiveMode { get; private set; } = PlayerActionMode.None;
    public PlayerActionKind LastCompletedAction { get; private set; } = PlayerActionKind.None;
    public bool IsSelectingJump => ActiveMode == PlayerActionMode.Jump;
    public float FacingDir { get; private set; } = 1f;
    public float MeleeAPCost => meleeAPCost;
    public float ShortJumpAPCost => shortJumpAPCost;
    public float ShotAPCost => shotAPCost;
    public float MarcAPCost => marcAPCost;
    public float MarcMinimumAPToUse => marcAPCost + shotAPCost;
    public float RocketAPCost => rocketAPCost;
    public int MarcCooldownRemaining => marcCooldownRemaining;
    public int MarcTurnsRemaining => marcTurnsRemaining;
    public bool ShotUsedThisTurn => shotUsedThisTurn;
    public bool MarcUsedThisTurn => marcUsedThisTurn;
    public bool RocketUsedThisTurn => rocketUsedThisTurn;
    public int RocketCooldownRemaining => rocketCooldownRemaining;
    public bool HasFixedMarkPoint => hasFixedMarkPoint;
    public Vector3 MarkedWorldPoint => markedWorldPoint;
    public bool HasValidMark => HasFixedMarkPoint;
    public Vector3 GetActiveMarkPosition() => markedWorldPoint;
    public bool HasJumpPenalty => jumpRangeMultiplier < 0.99f;
    public bool IsCurrentPreviewValid { get; private set; }
    public bool IsPreviewVisible => ((previewArc != null && previewArc.enabled) || (previewCircle != null && previewCircle.enabled)) && previewLabelRoot != null && previewLabelRoot.activeSelf;
    public string CurrentPreviewLabelText => previewLabelText != null ? previewLabelText.text : string.Empty;
    public float ShortJumpMaxDistance => shortJumpMaxDistance;
    public float LongJumpMaxDistance => longJumpMaxDistance;
    public float EffectiveShortJumpMaxDistance => shortJumpMaxDistance * jumpRangeMultiplier;
    public float EffectiveLongJumpMaxDistance => longJumpMaxDistance * jumpRangeMultiplier;
    public float MeleeRange => meleeRange;
    public float RocketExplosionRadius => rocketExplosionRadius;
    public LayerMask GroundMask => groundMask;
    public LayerMask EnemyMask => enemyMask;

    public float FeetY => forcedDisplacement != null ? forcedDisplacement.GetFeetY() : transform.position.y - 1.15f;

    public Vector3 BodyCenter
    {
        get
        {
            if (forcedDisplacement != null)
            {
                forcedDisplacement.GetBodyBox(out Vector2 center, out _);
                return center;
            }
            return transform.position;
        }
    }

    private void Awake()
    {
        forcedDisplacement = GetComponent<ForcedDisplacement2D>();
        if (overheadBar == null) overheadBar = GetComponent<Phase2OverheadBar>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (baseAttackPoint == null) baseAttackPoint = transform.Find("BaseAttackPoint");
        if (marcLaunchPoint == null) marcLaunchPoint = transform.Find("MarcLaunchPoint");
        if (rocketLaunchPoint == null) rocketLaunchPoint = transform.Find("RocketLaunchPoint");
        if (baseAttackPoint != null) baseAtkLocalX = Mathf.Abs(baseAttackPoint.localPosition.x);
        if (marcLaunchPoint != null) marcLaunchLocalX = Mathf.Abs(marcLaunchPoint.localPosition.x);
        if (rocketLaunchPoint != null) rocketLaunchLocalX = Mathf.Abs(rocketLaunchPoint.localPosition.x);
        mainCam = Camera.main;

        currentHealth = Mathf.Max(1, maxHealth);
        IsDead = false;
        SetAnimState(AnimIdle);
        if (overheadBar != null) overheadBar.SetHealth(currentHealth, maxHealth, showWhenFull: true);
    }

    private void Start()
    {
        if (forcedDisplacement != null) forcedDisplacement.SnapToGround(groundMask, 0.5f);
        EnsurePreviewVisuals();
        HideAllPreviews();
    }

    private void Update()
    {
        UpdateActiveMarkRing();

        if (IsDead || GameplayPauseAndInstructions.IsGameplayFrozen)
        {
            ClimbableLadder2D.HideAllHoverFeedback();
            return;
        }

        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (ActiveMode == PlayerActionMode.None)
        {
            if (mgr != null && mgr.CanAcceptPlayerInput && Mouse.current != null)
            {
                if (mainCam == null) mainCam = Camera.main;
                if (mainCam != null)
                {
                    bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                    if (!overUI)
                    {
                        Vector2 sp = Mouse.current.position.ReadValue();
                        Vector3 cw = mainCam.ScreenToWorldPoint(new Vector3(sp.x, sp.y, -mainCam.transform.position.z));
                        ClimbableLadder2D.HandleWorldPointer(cw, Mouse.current.leftButton.wasPressedThisFrame, this, mgr);
                    }
                    else
                    {
                        ClimbableLadder2D.HideAllHoverFeedback();
                    }
                }
            }
            else
            {
                ClimbableLadder2D.HideAllHoverFeedback();
            }
            return;
        }

        ClimbableLadder2D.HideAllHoverFeedback();
        if (mgr == null || !mgr.CanAcceptPlayerInput)
        {
            CancelActiveMode();
            return;
        }

        // Cancelar cualquier selección con clic derecho sin gastar PA ni usos
        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            string cancelMsg = FormatCancelMessage(ActiveMode);
            CancelActiveMode();
            mgr.SetStatus(cancelMsg);
            return;
        }

        if (Mouse.current == null) return;
        if (mainCam == null) mainCam = Camera.main;
        if (mainCam == null) return;

        Vector2 screenPos = Mouse.current.position.ReadValue();
        Vector3 cursorWorld = mainCam.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -mainCam.transform.position.z));

        RefreshActivePreviewAtWorldPos(cursorWorld);

        if (Mouse.current.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
            TryConfirmActiveModeAtWorldPos(cursorWorld);
        }
    }

    // ---------------- Animación, orientación y reinicio de nivel ----------------

    public void SetAnimState(int state)
    {
        if (animator != null) animator.SetInteger(AnimStateHash, state);
    }

    public int GetAnimState()
    {
        return animator != null ? animator.GetInteger(AnimStateHash) : AnimIdle;
    }

    public void SetFacing(float dirX)
    {
        if (Mathf.Abs(dirX) < 0.01f) return;
        FacingDir = dirX >= 0f ? 1f : -1f;
        if (spriteRenderer != null) spriteRenderer.flipX = FacingDir < 0f;
        MirrorLaunchPoint(baseAttackPoint, baseAtkLocalX);
        MirrorLaunchPoint(marcLaunchPoint, marcLaunchLocalX);
        MirrorLaunchPoint(rocketLaunchPoint, rocketLaunchLocalX);
    }

    private void MirrorLaunchPoint(Transform pt, float absLocalX)
    {
        if (pt == null) return;
        Vector3 lp = pt.localPosition;
        lp.x = FacingDir >= 0f ? absLocalX : -absLocalX;
        pt.localPosition = lp;
    }

    public Vector3 GetAttackOrigin(PlayerActionMode mode)
    {
        if (mode == PlayerActionMode.Marc && marcLaunchPoint != null) return marcLaunchPoint.position;
        if (mode == PlayerActionMode.Rocket && rocketLaunchPoint != null) return rocketLaunchPoint.position;
        if (baseAttackPoint != null) return baseAttackPoint.position;
        return BodyCenter;
    }

    // ---------------- Modificadores, marca, historial y enfriamientos ----------------

    public bool CanRepeatAction(PlayerActionKind kind)
    {
        // Solo cuerpo a cuerpo mantiene la restricción de no repetir dos veces seguidas.
        if (kind == PlayerActionKind.CloseHit) return LastCompletedAction != PlayerActionKind.CloseHit;
        return true;
    }

    public void RecordCompletedAction(PlayerActionKind kind)
    {
        if (kind != PlayerActionKind.None) LastCompletedAction = kind;
    }

    public void ClearActionHistory()
    {
        LastCompletedAction = PlayerActionKind.None;
    }

    public void ApplyJumpRangeModifier(float multiplier, int turns)
    {
        jumpRangeMultiplier = Mathf.Clamp(multiplier, 0.2f, 1f);
        jumpModifierTurnsRemaining = Mathf.Max(jumpModifierTurnsRemaining, turns);
    }

    public void ClearMark()
    {
        hasFixedMarkPoint = false;
        marcTurnsRemaining = 0;
        if (activeMarkRing != null) activeMarkRing.enabled = false;
    }

    public void OnPlayerTurnStarted()
    {
        shotUsedThisTurn = false;
        marcUsedThisTurn = false;
        rocketUsedThisTurn = false;
        marcCooldownRemaining = 0;
        rocketCooldownRemaining = 0;
        ClearMark();
    }

    public void OnPlayerTurnEnded()
    {
        if (jumpModifierTurnsRemaining > 0)
        {
            jumpModifierTurnsRemaining--;
            if (jumpModifierTurnsRemaining <= 0) jumpRangeMultiplier = 1f;
        }
        // Marc dura como máximo dentro del turno actual: cualquier marca sin usar se limpia al terminar turno
        ClearMark();
    }

    public void ResetForLevel(Vector3 spawnPos)
    {
        StopAllCoroutines();
        CancelActiveMode();
        ClearActionHistory();
        ClearMark();
        shotUsedThisTurn = false;
        marcUsedThisTurn = false;
        rocketUsedThisTurn = false;
        marcCooldownRemaining = 0;
        rocketCooldownRemaining = 0;
        jumpRangeMultiplier = 1f;
        jumpModifierTurnsRemaining = 0;

        IsDead = false;
        currentHealth = Mathf.Max(1, maxHealth);
        foreach (Collider2D col in GetComponents<Collider2D>()) col.enabled = true;
        if (spriteRenderer != null)
        {
            Color c = spriteRenderer.color;
            c.a = 1f;
            spriteRenderer.color = c;
        }

        transform.position = spawnPos;
        Physics2D.SyncTransforms();
        if (forcedDisplacement != null) forcedDisplacement.SnapToGround(groundMask, 1.2f);
        Physics2D.SyncTransforms();

        SetFacing(1f);
        SetAnimState(AnimIdle);
        if (overheadBar != null) overheadBar.SetHealth(currentHealth, maxHealth, showWhenFull: true);
        HideAllPreviews();
    }

    public IEnumerator ApplyForcedKnockback(float dirX, float distance, float speed)
    {
        if (IsDead || forcedDisplacement == null) yield break;

        yield return forcedDisplacement.ApplyKnockback(
            dirX,
            distance,
            speed,
            obstacleMask,
            groundMask,
            onLandedFromFall: _ =>
            {
                if (!IsDead)
                {
                    Phase2Projectile.SpawnSparkBurst(new Vector3(transform.position.x, FeetY, 0f), vfxSparkSprite, new Color(1f, 0.7f, 0.3f, 0.95f), 8, 3.5f, 0.12f);
                    RecibirDanio(10);
                }
            },
            onFellIntoPit: Die);
    }

    // ---------------- Selección y cancelación de modo activo ----------------

    public void CancelJumpMode() => CancelActiveMode();

    public void CancelActiveMode()
    {
        bool hadMode = ActiveMode != PlayerActionMode.None;
        ActiveMode = PlayerActionMode.None;
        IsCurrentPreviewValid = false;
        hoveredMeleeTarget = null;
        cachedMeleeTargets.Clear();
        cachedMeleeBoxes.Clear();
        cachedShotPreviewPath.Clear();
        cachedShotPreviewHasPath = false;
        HideAllPreviews();
        ClimbableLadder2D.HideAllHoverFeedback();
        if (!IsDead && (hadMode || GetAnimState() == AnimJumpPrep)) SetAnimState(AnimIdle);
    }

    private void RefreshActivePreviewAtWorldPos(Vector2 worldPos)
    {
        switch (ActiveMode)
        {
            case PlayerActionMode.Jump:
                IsCurrentPreviewValid = RefreshJumpPreviewAtWorldPos(worldPos, out _, out _);
                break;
            case PlayerActionMode.CloseHit:
                IsCurrentPreviewValid = RefreshCloseHitPreviewAtWorldPos(worldPos);
                break;
            case PlayerActionMode.Shot:
                IsCurrentPreviewValid = RefreshShotPreviewAtWorldPos(worldPos);
                break;
            case PlayerActionMode.Marc:
                IsCurrentPreviewValid = RefreshMarcPreviewAtWorldPos(worldPos);
                break;
            case PlayerActionMode.Rocket:
                IsCurrentPreviewValid = RefreshRocketPreviewAtWorldPos(worldPos);
                break;
            default:
                IsCurrentPreviewValid = false;
                break;
        }
    }

    private bool TryConfirmActiveModeAtWorldPos(Vector2 worldPos)
    {
        switch (ActiveMode)
        {
            case PlayerActionMode.Jump:
                return TryConfirmJumpAtWorldPos(worldPos);
            case PlayerActionMode.CloseHit:
                return TryConfirmCloseHitAtWorldPos(worldPos);
            case PlayerActionMode.Shot:
                return TryConfirmShotAtWorldPos(worldPos);
            case PlayerActionMode.Marc:
                return TryConfirmMarcAtWorldPos(worldPos);
            case PlayerActionMode.Rocket:
                return TryConfirmRocketAtWorldPos(worldPos);
            default:
                return false;
        }
    }

    // ---------------- Selección y ejecución del salto ----------------

    public void EnterJumpMode()
    {
        if (IsDead) return;
        CancelActiveMode();
        ActiveMode = PlayerActionMode.Jump;
        SetAnimState(AnimJumpPrep);
        EnsurePreviewVisuals();
    }

    public float ComputeJumpDuration(float rawDist)
    {
        float t = Mathf.Clamp01(Mathf.InverseLerp(0.4f, Mathf.Max(0.5f, longJumpMaxDistance), rawDist));
        return Mathf.Lerp(jumpDurationMin, jumpDurationMax, t);
    }

    private static string FormatCancelMessage(PlayerActionMode mode)
    {
        switch (mode)
        {
            case PlayerActionMode.Jump: return "Salto cancelado";
            case PlayerActionMode.CloseHit: return "Golpe cancelado";
            case PlayerActionMode.Shot: return "Disparo cancelado";
            case PlayerActionMode.Marc: return "Marca cancelada";
            case PlayerActionMode.Rocket: return "Cohete cancelado";
            default: return "Acción cancelada";
        }
    }

    private static string FormatBlockerDisplayName(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return "Obstáculo";
        if (rawName.Contains("Police")) return "Policía";
        if (rawName.Contains("mangalor") || rawName.Contains("Mangalor")) return "Mangaloriano";
        if (rawName.Contains("Zorg")) return "Zorg";
        if (rawName.StartsWith("Box")) return "Caja";
        if (rawName.StartsWith("Fuel")) return "Barril";
        if (rawName.Contains("Platform") || rawName.Contains("Tilemap") || rawName.Contains("Wall") || rawName.Contains("Grid")) return "Plataforma";
        return rawName;
    }

    public bool RefreshJumpPreviewAtWorldPos(Vector2 worldPos)
    {
        return RefreshJumpPreviewAtWorldPos(worldPos, out _, out _);
    }

    public bool RefreshJumpPreviewAtWorldPos(Vector2 cursorWorld, out JumpTrajectory trajectory, out string reason)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || !IsSelectingJump || mgr == null)
        {
            trajectory = default;
            reason = string.Empty;
            return false;
        }

        bool isValid = EvaluateJumpTarget(cursorWorld, mgr.CurrentAP, out trajectory, out reason);
        UpdateJumpPreview(cursorWorld, trajectory, isValid, reason);

        if (!isValid && !string.IsNullOrEmpty(reason))
        {
            mgr.SetStatus(reason);
        }
        else if (isValid)
        {
            mgr.SetStatus($"Salto ({trajectory.apCost:0.#} PA) - Clic para confirmar");
        }
        return isValid;
    }

    public bool TryConfirmJumpAtWorldPos(Vector2 worldPos)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || !IsSelectingJump || mgr == null || !mgr.CanAcceptPlayerInput) return false;

        bool isValid = RefreshJumpPreviewAtWorldPos(worldPos, out JumpTrajectory traj, out _);
        if (!isValid) return false;

        ConfirmJump(traj);
        return true;
    }

    private void ConfirmJump(JumpTrajectory traj)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (mgr == null || !mgr.CanAcceptPlayerInput) return;

        ActiveMode = PlayerActionMode.None;
        HideAllPreviews();
        mgr.ExecutePlayerAction(traj.apCost, PerformJumpRoutine(traj), PlayerActionKind.Jump);
    }

    private bool TryResolvePlatformTopSurface(Vector2 cursorWorld, out float resolvedFeetY)
    {
        resolvedFeetY = cursorWorld.y;
        RaycastHit2D[] downHits = Physics2D.RaycastAll(new Vector2(cursorWorld.x, cursorWorld.y + 0.65f), Vector2.down, 0.80f, groundMask);
        System.Array.Sort(downHits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit2D hit in downHits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BreakableBox2D>() != null || hit.collider.GetComponentInParent<ExplosiveBarrel2D>() != null) continue;
            if (hit.normal.y < 0.65f) continue;

            // Si justo encima de ese punto hay sólido continuo (p. ej. pared/techo), no resolver encima
            Collider2D aboveSolid = Physics2D.OverlapPoint(new Vector2(cursorWorld.x, hit.point.y + 0.14f), groundMask);
            if (aboveSolid != null && !aboveSolid.transform.IsChildOf(transform)) continue;

            resolvedFeetY = hit.point.y + 0.02f;
            return true;
        }
        return false;
    }

    /// <summary>
    /// Evalúa cualquier punto en el espacio libre del mapa para saltar (resolviendo superficie superior cuando se clica cerca de una plataforma).
    /// Rechaza destinos o trayectorias bloqueadas con motivo específico y conserva los rangos 2.5u / 5.0u.
    /// </summary>
    public bool EvaluateJumpTarget(
        Vector2 cursorWorld,
        float availableAP,
        out JumpTrajectory trajectory,
        out string reason)
    {
        forcedDisplacement.GetBodyBox(out Vector2 startCenter, out Vector2 bodySize);
        float startFeetY = forcedDisplacement.GetFeetY();

        Vector3 rootStart = transform.position;
        Vector3 rootToFeet = new Vector3(startCenter.x - rootStart.x, startFeetY - rootStart.y, 0f);
        Vector3 rootToBody = new Vector3(startCenter.x - rootStart.x, startCenter.y - rootStart.y, 0f);
        Vector3 startFeet = rootStart + rootToFeet;

        Vector3 endFeet = new Vector3(cursorWorld.x, cursorWorld.y, 0f);
        if (TryResolvePlatformTopSurface(cursorWorld, out float topFeetY))
        {
            endFeet.y = topFeetY;
        }

        Vector3 endRoot = endFeet - rootToFeet;
        float feetApexY = Mathf.Max(startFeet.y, endFeet.y) + jumpArcBonusHeight;
        float rootApexY = feetApexY - rootToFeet.y;
        Vector3 startBody = rootStart + rootToBody;
        Vector3 endBody = endRoot + rootToBody;
        float bodyApexY = feetApexY + (rootToBody.y - rootToFeet.y);
        float rawDist = Vector2.Distance(startFeet, endFeet);

        bool hasGroundAtDest = CheckGroundUnderFeetPoint(endFeet, bodySize);

        trajectory = new JumpTrajectory
        {
            startRoot = rootStart,
            endRoot = endRoot,
            rootApexY = rootApexY,
            startFeet = startFeet,
            endFeet = endFeet,
            feetApexY = feetApexY,
            startBody = startBody,
            endBody = endBody,
            bodyApexY = bodyApexY,
            rootToFeetOffset = rootToFeet,
            rawDistance = rawDist,
            effectiveDistance = 0f,
            apCost = longJumpAPCost,
            duration = ComputeJumpDuration(rawDist),
            foundGround = hasGroundAtDest
        };
        reason = string.Empty;

        if (rawDist < 0.25f)
        {
            reason = "Demasiado cerca";
            return false;
        }

        // 1. Distancia efectiva ponderando altura vertical (2.5u -> 0.5 AP, 5.0u -> 1 AP)
        float dx = Mathf.Abs(endFeet.x - startFeet.x);
        float dy = endFeet.y - startFeet.y;
        float wy = dy > 0f ? dy * upwardHeightWeight : Mathf.Abs(dy) * downwardHeightWeight;
        float effectiveDist = Mathf.Sqrt(dx * dx + wy * wy);
        trajectory.effectiveDistance = effectiveDist;

        float effShort = shortJumpMaxDistance * jumpRangeMultiplier;
        float effLong = longJumpMaxDistance * jumpRangeMultiplier;

        if (effectiveDist <= effShort + 0.0005f) trajectory.apCost = shortJumpAPCost;
        else if (effectiveDist <= effLong + 0.0005f) trajectory.apCost = longJumpAPCost;
        else
        {
            reason = HasJumpPenalty ? "Fuera de alcance (mitad)" : "Fuera de alcance";
            return false;
        }

        if (trajectory.apCost > availableAP + 0.001f)
        {
            reason = $"Necesitas {trajectory.apCost:0.#} PA";
            return false;
        }

        // 2. Comprobar ocupación de destino estrictamente POR ENCIMA de los pies para no rechazar el suelo de apoyo
        float boxBottom = endFeet.y + 0.14f;
        float boxHeight = Mathf.Max(0.4f, bodySize.y - 0.22f);
        Vector2 destCheckCenter = new Vector2(endBody.x, boxBottom + boxHeight * 0.5f);
        Vector2 destCheckSize = new Vector2(bodySize.x * 0.78f, boxHeight);
        Collider2D[] blockers = Physics2D.OverlapBoxAll(destCheckCenter, destCheckSize, 0f, groundMask | enemyMask);
        foreach (Collider2D col in blockers)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;
            reason = $"Destino bloqueado ({FormatBlockerDisplayName(col.name)})";
            return false;
        }

        // 3. Comprobar con barrido continuo a lo largo de la parábola que no atraviese techos, muros ni cajas
        const int samples = 14;
        Vector3 prevBody = trajectory.startBody;
        Vector2 arcCastSize = new Vector2(bodySize.x * 0.65f, bodySize.y * 0.62f);
        Vector2 arcOverlapSize = new Vector2(bodySize.x * 0.55f, bodySize.y * 0.50f);
        for (int i = 1; i <= samples; i++)
        {
            float t = (float)i / samples;
            Vector3 nextBody = Phase2Projectile.EvalParabola(trajectory.startBody, trajectory.endBody, trajectory.bodyApexY, t);
            Vector2 segDelta = nextBody - prevBody;
            float segLen = segDelta.magnitude;

            if (segLen > 0.001f)
            {
                RaycastHit2D[] segHits = Physics2D.BoxCastAll(prevBody, arcCastSize, 0f, segDelta / segLen, segLen, groundMask);
                foreach (RaycastHit2D hit in segHits)
                {
                    if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
                    bool isTakeoffGraze = t <= 0.12f && segDelta.y >= -0.01f && hit.normal.y >= 0.65f;
                    bool isLandingSurfaceAtEnd = t >= 0.85f && segDelta.y <= 0.01f && hit.normal.y >= 0.65f;
                    if (!isTakeoffGraze && !isLandingSurfaceAtEnd)
                    {
                        reason = $"Arco bloqueado ({FormatBlockerDisplayName(hit.collider.name)})";
                        return false;
                    }
                }
            }

            if (i < samples)
            {
                Collider2D overlap = Physics2D.OverlapBox(nextBody, arcOverlapSize, 0f, groundMask);
                if (overlap != null && !overlap.transform.IsChildOf(transform))
                {
                    reason = $"Arco bloqueado ({FormatBlockerDisplayName(overlap.name)})";
                    return false;
                }
            }

            prevBody = nextBody;
        }

        return true;
    }

    private bool CheckGroundUnderFeetPoint(Vector3 feetPos, Vector2 bodySize)
    {
        Vector2 castSize = new Vector2(bodySize.x * 0.52f, 0.12f);
        Vector2 origin = new Vector2(feetPos.x, feetPos.y + 0.22f);
        RaycastHit2D[] hits = Physics2D.BoxCastAll(origin, castSize, 0f, Vector2.down, 0.42f, groundMask);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.normal.y >= 0.65f) return true;
        }
        return false;
    }

    public IEnumerator PerformJumpRoutine(JumpTrajectory trajectory)
    {
        ActiveMode = PlayerActionMode.None;
        HideAllPreviews();
        SetFacing(trajectory.endRoot.x - trajectory.startRoot.x);
        SetAnimState(AnimJumpAir);

        forcedDisplacement.GetBodyBox(out _, out Vector2 bodySize);
        Vector2 flightCastSize = new Vector2(bodySize.x * 0.65f, bodySize.y * 0.62f);
        Vector3 rootToBody = trajectory.startBody - trajectory.startRoot;

        float dur = Mathf.Max(0.15f, trajectory.duration);
        float t = 0f;
        bool landedDuringArc = false;
        Vector3 prevRoot = transform.position;

        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            Vector3 desiredRoot = Phase2Projectile.EvalParabola(trajectory.startRoot, trajectory.endRoot, trajectory.rootApexY, k);
            Vector2 delta = desiredRoot - prevRoot;
            float dist = delta.magnitude;

            if (dist > 0.0005f)
            {
                Vector3 curBody = prevRoot + rootToBody;
                RaycastHit2D[] hits = Physics2D.BoxCastAll(curBody, flightCastSize, 0f, delta / dist, dist + 0.02f, groundMask);
                System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

                bool interrupted = false;
                foreach (RaycastHit2D hit in hits)
                {
                    if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
                    if (k < 0.06f && hit.normal.y >= 0.65f && delta.y >= 0f) continue;

                    float allowed = Mathf.Max(0f, hit.distance - 0.03f);
                    transform.position = prevRoot + (Vector3)((delta / dist) * allowed);
                    Physics2D.SyncTransforms();

                    if (delta.y <= 0.005f && hit.normal.y >= 0.65f)
                    {
                        landedDuringArc = true;
                    }
                    interrupted = true;
                    break;
                }

                if (interrupted) break;
            }

            transform.position = desiredRoot;
            prevRoot = desiredRoot;
            yield return null;
        }

        if (!landedDuringArc && t >= dur)
        {
            transform.position = trajectory.endRoot;
        }
        Physics2D.SyncTransforms();

        if (landedDuringArc || forcedDisplacement.HasGroundDirectlyUnder(groundMask, 0.16f))
        {
            forcedDisplacement.SnapToGround(groundMask, 0.45f);
            SetAnimState(AnimJumpLand);
            Phase2Projectile.SpawnSparkBurst(new Vector3(transform.position.x, FeetY, 0f), vfxSparkSprite, new Color(0.8f, 0.8f, 0.7f, 0.8f), 5, 2.2f, 0.09f);
            yield return new WaitForSeconds(landingPoseDuration);
            if (!IsDead) SetAnimState(AnimIdle);
        }
        else
        {
            // Quedó en el aire: iniciar caída real por gravedad hasta aterrizar o morir en el vacío
            bool landedFromFall = false;
            yield return forcedDisplacement.FallToGround(
                obstacleMask,
                groundMask,
                onLandedFromFall: _ =>
                {
                    landedFromFall = true;
                    if (!IsDead)
                    {
                        Phase2Projectile.SpawnSparkBurst(new Vector3(transform.position.x, FeetY, 0f), vfxSparkSprite, new Color(1f, 0.7f, 0.3f, 0.95f), 8, 3.5f, 0.12f);
                        RecibirDanio(10);
                    }
                },
                onFellIntoPit: Die,
                preferredResolveDir: FacingDir);

            if (!IsDead)
            {
                if (landedFromFall || forcedDisplacement.HasGroundDirectlyUnder(groundMask, 0.2f))
                {
                    SetAnimState(AnimJumpLand);
                    yield return new WaitForSeconds(landingPoseDuration);
                }
                if (!IsDead) SetAnimState(AnimIdle);
            }
        }
    }

    // ---------------- Ataque cuerpo a cuerpo (CloseHit) ----------------

    public List<TurnEnemyBase> FindMeleeTargetsInRange(IReadOnlyList<TurnEnemyBase> enemies)
    {
        List<TurnEnemyBase> results = new List<TurnEnemyBase>();
        if (enemies == null || IsDead) return results;

        forcedDisplacement.GetBodyBox(out Vector2 corbenCenter, out Vector2 corbenSize);
        float corbenFeetY = FeetY;

        foreach (TurnEnemyBase enemy in enemies)
        {
            if (enemy == null || !enemy.IsAlive || !enemy.gameObject.activeInHierarchy) continue;

            float feetDiff = Mathf.Abs(enemy.FeetY - corbenFeetY);
            float bodyDiff = Mathf.Abs(enemy.BodyCenter.y - corbenCenter.y);
            if (feetDiff > meleeHeightTolerance && bodyDiff > meleeHeightTolerance + 0.35f) continue;

            float horizCenterDist = Mathf.Abs(enemy.BodyCenter.x - corbenCenter.x);
            float horizEdgeDist = Mathf.Max(0f, horizCenterDist - corbenSize.x * 0.5f - 0.5f);
            if (horizCenterDist > meleeRange && horizEdgeDist > meleeRange * 0.6f) continue;

            RaycastHit2D wallHit = Physics2D.Linecast(corbenCenter, enemy.BodyCenter, groundMask);
            if (wallHit.collider != null) continue;

            results.Add(enemy);
        }

        results.Sort((a, b) =>
            Vector2.SqrMagnitude((Vector2)a.BodyCenter - corbenCenter)
            .CompareTo(Vector2.SqrMagnitude((Vector2)b.BodyCenter - corbenCenter)));
        return results;
    }

    public TurnEnemyBase FindBestMeleeTarget(IReadOnlyList<TurnEnemyBase> enemies)
    {
        List<TurnEnemyBase> list = FindMeleeTargetsInRange(enemies);
        return list.Count > 0 ? list[0] : null;
    }

    public bool EnterCloseHitMode(IReadOnlyList<TurnEnemyBase> enemies)
    {
        if (IsDead) return false;
        if (!CanRepeatAction(PlayerActionKind.CloseHit))
        {
            TurnCombatManager mgr = TurnCombatManager.Instance;
            if (mgr != null) mgr.SetStatus("No puedes repetir Golpe seguido (Salto reinicia)");
            return false;
        }
        CancelActiveMode();

        cachedMeleeTargets.Clear();
        cachedMeleeTargets.AddRange(FindMeleeTargetsInRange(enemies));
        FindMeleeBoxesInRange(cachedMeleeBoxes);

        if (cachedMeleeTargets.Count == 0 && cachedMeleeBoxes.Count == 0)
        {
            Phase2Projectile.SpawnProceduralRing(BodyCenter, meleeRange, meleeRange, new Color(1f, 0.3f, 0.3f, 0.9f), 0.65f, 32);
            return false;
        }

        ActiveMode = PlayerActionMode.CloseHit;
        EnsurePreviewVisuals();
        Vector3 initialHint = cachedMeleeTargets.Count > 0 ? cachedMeleeTargets[0].BodyCenter : cachedMeleeBoxes[0].Center;
        IsCurrentPreviewValid = RefreshCloseHitPreviewAtWorldPos(initialHint);
        return true;
    }

    private void FindMeleeBoxesInRange(List<BreakableBox2D> results)
    {
        results.Clear();
        forcedDisplacement.GetBodyBox(out Vector2 corbenCenter, out _);
        foreach (BreakableBox2D box in FindObjectsByType<BreakableBox2D>(FindObjectsInactive.Exclude))
        {
            if (box == null || box.IsBroken || !box.gameObject.activeInHierarchy) continue;
            if (Mathf.Abs(box.Center.y - corbenCenter.y) > meleeHeightTolerance + 0.5f) continue;
            if (Mathf.Abs(box.Center.x - corbenCenter.x) > meleeRange + 0.35f) continue;
            results.Add(box);
        }
    }

    public bool RefreshCloseHitPreviewAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.CloseHit || mgr == null) return false;

        cachedMeleeTargets.RemoveAll(e => e == null || !e.IsAlive || !e.gameObject.activeInHierarchy);
        cachedMeleeBoxes.RemoveAll(b => b == null || b.IsBroken || !b.gameObject.activeInHierarchy);
        if (cachedMeleeTargets.Count == 0 && cachedMeleeBoxes.Count == 0)
        {
            CancelActiveMode();
            mgr.SetStatus("¡Sin enemigos a alcance cuerpo a cuerpo!");
            return false;
        }

        EnsurePreviewVisuals();
        SetFacing(cursorWorld.x - transform.position.x);

        previewCircle.enabled = true;
        Color green = new Color(0.3f, 1f, 0.45f, 0.85f);
        previewCircle.startColor = green;
        previewCircle.endColor = green;
        Phase2Projectile.SetCirclePositions(previewCircle, BodyCenter, meleeRange);

        TurnEnemyBase best = FindTargetNearCursor(cachedMeleeTargets, cursorWorld, 2.2f);
        BreakableBox2D bestBox = best == null ? FindBoxNearCursor(cachedMeleeBoxes, cursorWorld, 1.8f) : null;
        hoveredMeleeTarget = best;

        if (best != null && targetHighlightRing != null)
        {
            Color hiColor = new Color(1f, 0.85f, 0.2f, 0.95f);
            targetHighlightRing.enabled = true;
            targetHighlightRing.startColor = hiColor;
            targetHighlightRing.endColor = hiColor;
            Phase2Projectile.SetCirclePositions(targetHighlightRing, best.BodyCenter, 0.95f);
            ShowFloatingLabel(best.BodyCenter + new Vector3(0f, 1.45f, 0f), $"GOLPE ({meleeAPCost:0.#} PA)", hiColor, new Vector2(2.6f, 0.52f));
            mgr.SetStatus($"Golpe: Clic en {best.DisplayName} (25 daño + empuje)");
            return true;
        }

        if (bestBox != null && targetHighlightRing != null)
        {
            Color hiColor = new Color(1f, 0.85f, 0.2f, 0.95f);
            targetHighlightRing.enabled = true;
            targetHighlightRing.startColor = hiColor;
            targetHighlightRing.endColor = hiColor;
            Phase2Projectile.SetCirclePositions(targetHighlightRing, bestBox.Center, 0.85f);
            ShowFloatingLabel(bestBox.Center + new Vector3(0f, 1.25f, 0f), $"ROMPER CAJA ({meleeAPCost:0.#} PA)", hiColor, new Vector2(3.1f, 0.52f));
            mgr.SetStatus("Golpe: Clic en la caja para romperla (25 daño)");
            return true;
        }

        Vector3 fallbackCenter = cachedMeleeTargets.Count > 0 ? cachedMeleeTargets[0].BodyCenter : cachedMeleeBoxes[0].Center;
        if (targetHighlightRing != null)
        {
            targetHighlightRing.enabled = true;
            targetHighlightRing.startColor = green;
            targetHighlightRing.endColor = green;
            Phase2Projectile.SetCirclePositions(targetHighlightRing, fallbackCenter, 0.95f);
        }
        ShowFloatingLabel(fallbackCenter + new Vector3(0f, 1.45f, 0f), $"GOLPE ({meleeAPCost:0.#} PA)", green, new Vector2(2.6f, 0.52f));
        mgr.SetStatus("Golpe: Clic en un objetivo resaltado (Clic der. para cancelar)");
        return false;
    }

    public bool TryConfirmCloseHitAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.CloseHit || mgr == null || !mgr.CanAcceptPlayerInput) return false;
        if (!CanRepeatAction(PlayerActionKind.CloseHit))
        {
            CancelActiveMode();
            mgr.SetStatus("No puedes repetir Golpe seguido (Salto reinicia)");
            return false;
        }

        cachedMeleeTargets.RemoveAll(e => e == null || !e.IsAlive || !e.gameObject.activeInHierarchy);
        cachedMeleeBoxes.RemoveAll(b => b == null || b.IsBroken || !b.gameObject.activeInHierarchy);

        TurnEnemyBase target = FindTargetNearCursor(cachedMeleeTargets, cursorWorld, 2.2f);
        if (target != null)
        {
            ActiveMode = PlayerActionMode.None;
            HideAllPreviews();
            mgr.ExecutePlayerAction(meleeAPCost, PerformMeleeRoutine(target), PlayerActionKind.CloseHit);
            return true;
        }

        BreakableBox2D box = FindBoxNearCursor(cachedMeleeBoxes, cursorWorld, 1.8f);
        if (box != null)
        {
            ActiveMode = PlayerActionMode.None;
            HideAllPreviews();
            mgr.ExecutePlayerAction(meleeAPCost, PerformMeleeBoxRoutine(box), PlayerActionKind.CloseHit);
            return true;
        }

        mgr.SetStatus("Haz clic en un objetivo resaltado al alcance");
        return false;
    }

    private static BreakableBox2D FindBoxNearCursor(IReadOnlyList<BreakableBox2D> boxes, Vector2 cursorWorld, float maxDist)
    {
        BreakableBox2D best = null;
        float bestD = maxDist;
        foreach (BreakableBox2D b in boxes)
        {
            if (b == null || b.IsBroken) continue;
            Collider2D c = b.GetComponent<Collider2D>();
            if (c != null && c.OverlapPoint(cursorWorld)) return b;
            float d = Vector2.Distance(b.Center, cursorWorld);
            if (d <= bestD)
            {
                bestD = d;
                best = b;
            }
        }
        return best;
    }

    public IEnumerator PerformMeleeBoxRoutine(BreakableBox2D box)
    {
        CancelActiveMode();
        if (box == null || box.IsBroken) yield break;

        Vector3 startPos = transform.position;
        float dx = box.Center.x - startPos.x;
        float knockDir = Mathf.Abs(dx) < 0.01f ? FacingDir : Mathf.Sign(dx);
        SetFacing(knockDir);
        SetAnimState(AnimHit);

        Vector3 lungePos = startPos + new Vector3(knockDir * 0.24f, 0f, 0f);
        float t = 0f;
        while (t < 0.08f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(startPos, lungePos, Mathf.Clamp01(t / 0.08f));
            yield return null;
        }

        if (box != null && !box.IsBroken)
        {
            Phase2Projectile.SpawnSparkBurst(Vector3.Lerp(BodyCenter, box.Center, 0.55f), vfxSparkSprite, new Color(1f, 0.85f, 0.35f, 1f), 9, 4.8f, 0.13f);
            SoundEffectsManager.Instance?.PlayHit();
            box.RecibirDanio(meleeDamage);
        }

        yield return new WaitForSeconds(Mathf.Max(0.05f, meleePoseDuration - 0.08f));

        t = 0f;
        while (t < 0.08f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(lungePos, startPos, Mathf.Clamp01(t / 0.08f));
            yield return null;
        }
        transform.position = startPos;
        Physics2D.SyncTransforms();
        SetAnimState(AnimIdle);
    }

    public IEnumerator PerformMeleeRoutine(TurnEnemyBase target)
    {
        CancelActiveMode();
        if (target == null || !target.IsAlive) yield break;

        Vector3 startPos = transform.position;
        float dx = target.transform.position.x - startPos.x;
        // Si coinciden exactamente en X, empuja hacia donde mira Corben
        float knockDir = Mathf.Abs(dx) < 0.01f ? FacingDir : Mathf.Sign(dx);
        SetFacing(knockDir);

        SetAnimState(AnimHit);

        Vector3 lungePos = startPos + new Vector3(knockDir * 0.24f, 0f, 0f);
        float t = 0f;
        while (t < 0.08f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(startPos, lungePos, Mathf.Clamp01(t / 0.08f));
            yield return null;
        }

        if (target != null && target.IsAlive)
        {
            Vector3 impactPos = Vector3.Lerp(BodyCenter, target.BodyCenter, 0.55f);
            Phase2Projectile.SpawnSparkBurst(impactPos, vfxSparkSprite, new Color(1f, 0.85f, 0.35f, 1f), 9, 4.8f, 0.13f);
            target.RecibirDanio(meleeDamage);
        }

        yield return new WaitForSeconds(Mathf.Max(0.05f, meleePoseDuration - 0.08f));

        t = 0f;
        while (t < 0.08f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(lungePos, startPos, Mathf.Clamp01(t / 0.08f));
            yield return null;
        }
        transform.position = startPos;
        Physics2D.SyncTransforms();

        SetAnimState(AnimIdle);

        // Si el enemigo sobrevivió, aplicar retroceso forzado horizontal AWAY from Corben
        if (target != null && target.IsAlive)
        {
            yield return target.ApplyForcedKnockback(knockDir, knockbackDistance, knockbackSpeed);
        }
    }

    // ---------------- Disparo 360 / Guiado (Shot) ----------------

    public void EnterShotMode()
    {
        if (IsDead) return;
        if (shotUsedThisTurn)
        {
            TurnCombatManager mgr = TurnCombatManager.Instance;
            if (mgr != null) mgr.SetStatus("Ya has usado Disparo este turno (1 por turno)");
            return;
        }
        CancelActiveMode();
        ActiveMode = PlayerActionMode.Shot;
        nextPreviewPathTime = 0f;
        EnsurePreviewVisuals();
        IsCurrentPreviewValid = RefreshShotPreviewAtWorldPos(HasValidMark ? GetActiveMarkPosition() : (GetAttackOrigin(PlayerActionMode.Shot) + new Vector3(FacingDir * 4f, 0f, 0f)));
    }

    public bool RefreshShotPreviewAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Shot || mgr == null) return false;

        EnsurePreviewVisuals();

        bool guided = HasValidMark;
        Vector3 targetPt = guided ? GetActiveMarkPosition() : (Vector3)cursorWorld;

        SetFacing((guided ? targetPt.x : cursorWorld.x) - transform.position.x);
        Vector3 origin = GetAttackOrigin(PlayerActionMode.Shot);

        if (guided)
        {
            if (Time.time >= nextPreviewPathTime || Vector3.Distance(lastPreviewPathGoal, targetPt) > 0.35f)
            {
                nextPreviewPathTime = Time.time + 0.14f;
                lastPreviewPathGoal = targetPt;
                Transform previewGoalTr = ResolveMarkedGoalTransform(targetPt);
                cachedShotPreviewHasPath = Phase2Pathfinder2D.TryFindPreferredPath(
                    origin,
                    targetPt,
                    0.12f,
                    groundMask,
                    enemyMask,
                    mgr.CurrentArenaBounds,
                    transform,
                    previewGoalTr,
                    out var pts,
                    out _);
                cachedShotPreviewPath.Clear();
                if (cachedShotPreviewHasPath && pts != null) cachedShotPreviewPath.AddRange(pts);
            }

            Color rayColor = cachedShotPreviewHasPath ? new Color(0.35f, 0.95f, 1f, 0.95f) : new Color(1f, 0.55f, 0.2f, 0.95f);
            previewArc.enabled = true;
            previewArc.startColor = rayColor;
            previewArc.endColor = rayColor;

            Vector3 labelAnchor;
            if (cachedShotPreviewHasPath && cachedShotPreviewPath.Count >= 2)
            {
                previewArc.positionCount = cachedShotPreviewPath.Count;
                for (int i = 0; i < cachedShotPreviewPath.Count; i++) previewArc.SetPosition(i, cachedShotPreviewPath[i]);
                labelAnchor = cachedShotPreviewPath[cachedShotPreviewPath.Count / 2] + new Vector3(0f, 0.65f, 0f);
                if (landingMarker != null)
                {
                    landingMarker.SetActive(true);
                    landingMarker.transform.position = targetPt;
                    if (landingMarkerSR != null) landingMarkerSR.color = rayColor;
                }
            }
            else
            {
                Vector2 fbDir = ((Vector2)(targetPt - origin)).sqrMagnitude > 0.001f ? ((Vector2)(targetPt - origin)).normalized : new Vector2(FacingDir, 0f);
                Vector3 fbEnd = CastLinearPreviewEnd(origin, fbDir, normalShotRange, 0.12f);
                previewArc.positionCount = 2;
                previewArc.SetPosition(0, origin);
                previewArc.SetPosition(1, fbEnd);
                labelAnchor = fbEnd + new Vector3(0f, 0.65f, 0f);
                if (landingMarker != null)
                {
                    landingMarker.SetActive(true);
                    landingMarker.transform.position = fbEnd;
                    if (landingMarkerSR != null) landingMarkerSR.color = rayColor;
                }
            }

            if (targetHighlightRing != null)
            {
                targetHighlightRing.enabled = true;
                targetHighlightRing.startColor = rayColor;
                targetHighlightRing.endColor = rayColor;
                Phase2Projectile.SetCirclePositions(targetHighlightRing, targetPt, 0.7f);
            }

            string label = cachedShotPreviewHasPath ? $"GUIADO -> PUNTO ({shotAPCost:0.#} PA)" : $"BLOQUEADO -> RECTO ({shotAPCost:0.#} PA)";
            ShowFloatingLabel(labelAnchor, label, rayColor, new Vector2(cachedShotPreviewHasPath ? 3.5f : 4.1f, 0.56f));
            mgr.SetStatus(cachedShotPreviewHasPath
                ? $"Disparo guiado -> Punto marcado ({guidedShotDamage} daño, esquiva cobertura)"
                : "Sin ruta libre a la marca - Disparo recto de reserva");
            return true;
        }

        Vector2 delta = cursorWorld - (Vector2)origin;
        Vector2 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : new Vector2(FacingDir, 0f);
        Color white = new Color(1f, 1f, 1f, 0.95f);
        Vector3 endPt = CastLinearPreviewEnd(origin, dir, normalShotRange, 0.12f);

        previewArc.enabled = true;
        previewArc.positionCount = 2;
        previewArc.startColor = white;
        previewArc.endColor = white;
        previewArc.SetPosition(0, origin);
        previewArc.SetPosition(1, endPt);

        if (landingMarker != null)
        {
            landingMarker.SetActive(true);
            landingMarker.transform.position = endPt;
            if (landingMarkerSR != null) landingMarkerSR.color = white;
        }
        if (targetHighlightRing != null) targetHighlightRing.enabled = false;

        Vector3 labelPos = origin + (Vector3)(dir * Mathf.Min(3.2f, Vector3.Distance(origin, endPt) * 0.55f)) + new Vector3(0f, 0.65f, 0f);
        ShowFloatingLabel(labelPos, $"DISPARO ({shotAPCost:0.#} PA)", white, new Vector2(2.65f, 0.52f));
        mgr.SetStatus($"Disparo ({normalShotDamage} daño) - Apunta 360° y haz clic");
        return true;
    }

    public bool TryConfirmShotAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Shot || mgr == null || !mgr.CanAcceptPlayerInput) return false;
        if (shotUsedThisTurn)
        {
            CancelActiveMode();
            mgr.SetStatus("Ya has usado Disparo este turno (1 por turno)");
            return false;
        }

        bool hasMark = HasValidMark;
        Vector3 aimTarget = hasMark ? GetActiveMarkPosition() : (Vector3)cursorWorld;
        SetFacing(aimTarget.x - transform.position.x);
        Vector3 origin = GetAttackOrigin(PlayerActionMode.Shot);
        Vector2 delta = (Vector2)aimTarget - (Vector2)origin;
        Vector2 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : new Vector2(FacingDir, 0f);

        ActiveMode = PlayerActionMode.None;
        HideAllPreviews();
        mgr.ExecutePlayerAction(shotAPCost, PerformShotRoutine(dir), PlayerActionKind.Shot);
        return true;
    }

    public IEnumerator PerformShotRoutine(Vector2 dir)
    {
        CancelActiveMode();
        SetFacing(dir.x);
        shotUsedThisTurn = true;

        Vector3 origin = GetAttackOrigin(PlayerActionMode.Shot);
        TurnCombatManager mgr = TurnCombatManager.Instance;
        Bounds arenaBounds = mgr != null ? mgr.CurrentArenaBounds : new Bounds(new Vector3(6.1f, 0f, 0f), new Vector3(29.97f, 10f, 1f));

        if (HasValidMark)
        {
            Vector3 fixedPt = markedWorldPoint;
            Transform goalTr = ResolveMarkedGoalTransform(fixedPt);
            // Un disparo guiado consume la marca inmediatamente (incluso si impacta antes de llegar)
            ClearMark();
            yield return Phase2Projectile.FireNavigatedGuidedTracer(
                origin,
                dir,
                goalTr,
                () => fixedPt,
                arenaBounds,
                guidedShotSpeed,
                guidedShotDamage,
                groundMask,
                enemyMask,
                transform,
                new Color(0.5f, 0.96f, 1f, 1f),
                0.12f,
                enemyMask);
        }
        else
        {
            yield return Phase2Projectile.FireLinearTracer(
                origin,
                dir,
                normalShotSpeed,
                normalShotRange,
                normalShotDamage,
                groundMask,
                enemyMask,
                transform,
                Color.white,
                0.12f,
                arenaBounds);
        }
    }

    // ---------------- Marca en punto fijo mundial (Marc - Nivel 2+) ----------------

    private Transform ResolveMarkedGoalTransform(Vector3 markPos)
    {
        Collider2D[] propCols = Physics2D.OverlapPointAll(markPos, groundMask);
        foreach (Collider2D propCol in propCols)
        {
            if (propCol == null) continue;
            BreakableBox2D box = propCol.GetComponentInParent<BreakableBox2D>();
            if (box != null && !box.IsBroken) return box.transform;
            ExplosiveBarrel2D barrel = propCol.GetComponentInParent<ExplosiveBarrel2D>();
            if (barrel != null && !barrel.HasDetonated) return barrel.transform;
        }

        // Si el punto fijo se colocó directamente encima de un enemigo, ese enemigo concreto no bloquea A* hacia ese punto,
        // pero todos los demás enemigos vivos siguen tratándose como obstáculos a rodear.
        Collider2D[] enemyCols = Physics2D.OverlapPointAll(markPos, enemyMask);
        foreach (Collider2D enemyCol in enemyCols)
        {
            if (enemyCol == null) continue;
            TurnEnemyBase enemy = enemyCol.GetComponentInParent<TurnEnemyBase>();
            if (enemy != null && enemy.IsAlive) return enemy.transform;
        }
        return null;
    }

    public bool EnterMarcMode() => EnterMarcMode(null);

    public bool EnterMarcMode(IReadOnlyList<TurnEnemyBase> enemies)
    {
        if (IsDead) return false;
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (marcUsedThisTurn)
        {
            if (mgr != null) mgr.SetStatus("Ya has usado Marca este turno (1 por turno)");
            return false;
        }
        if (mgr != null && mgr.CurrentAP < MarcMinimumAPToUse - 0.001f)
        {
            mgr.SetStatus("Necesitas 2 PA para Marca (1 PA Marca + 1 PA Disparo)");
            return false;
        }

        CancelActiveMode();
        ActiveMode = PlayerActionMode.Marc;
        EnsurePreviewVisuals();
        IsCurrentPreviewValid = RefreshMarcPreviewAtWorldPos(BodyCenter + new Vector3(FacingDir * 3f, 0.5f, 0f));
        return true;
    }

    private bool IsInsideArenaForMarc(Vector2 worldPos, TurnCombatManager mgr)
    {
        if (mgr == null) return true;
        Bounds b = mgr.CurrentArenaBounds;
        if (b.size.x < 1f || b.size.y < 1f) return true;
        Bounds inner = Phase2Pathfinder2D.GetInnerPlayableBounds(b, 0.14f);
        return inner.Contains(new Vector3(worldPos.x, worldPos.y, inner.center.z));
    }

    public bool RefreshMarcPreviewAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Marc || mgr == null) return false;

        EnsurePreviewVisuals();
        SetFacing(cursorWorld.x - transform.position.x);

        if (!IsInsideArenaForMarc(cursorWorld, mgr))
        {
            if (targetHighlightRing != null) targetHighlightRing.enabled = false;
            if (landingMarker != null) landingMarker.SetActive(false);
            ShowFloatingLabel((Vector3)cursorWorld + new Vector3(0f, 0.7f, 0f), "NO VÁLIDO\nFuera de arena", new Color(1f, 0.3f, 0.3f, 0.95f), new Vector2(3.1f, 0.9f), isInvalidStyle: true);
            mgr.SetStatus("La marca debe colocarse dentro de la arena activa");
            return false;
        }

        Color pointColor = new Color(0.55f, 1f, 0.85f, 0.95f);
        if (targetHighlightRing != null)
        {
            targetHighlightRing.enabled = true;
            targetHighlightRing.startColor = pointColor;
            targetHighlightRing.endColor = pointColor;
            Phase2Projectile.SetCirclePositions(targetHighlightRing, cursorWorld, 0.55f);
        }
        if (landingMarker != null)
        {
            landingMarker.SetActive(true);
            landingMarker.transform.position = cursorWorld;
            if (landingMarkerSR != null) landingMarkerSR.color = pointColor;
        }
        ShowFloatingLabel((Vector3)cursorWorld + new Vector3(0f, 0.95f, 0f), $"MARCAR PUNTO ({marcAPCost:0.#} PA)", pointColor, new Vector2(3.2f, 0.52f));
        mgr.SetStatus("Marca: Clic en cualquier punto de la arena (o mapa M)");
        return true;
    }

    public bool TryConfirmMarcAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Marc || mgr == null || !mgr.CanAcceptPlayerInput) return false;
        if (marcUsedThisTurn)
        {
            CancelActiveMode();
            mgr.SetStatus("Ya has usado Marca este turno (1 por turno)");
            return false;
        }
        if (mgr.CurrentAP < MarcMinimumAPToUse - 0.001f)
        {
            CancelActiveMode();
            mgr.SetStatus("Necesitas 2 PA para Marca (1 PA Marca + 1 PA Disparo)");
            return false;
        }

        if (!IsInsideArenaForMarc(cursorWorld, mgr))
        {
            mgr.SetStatus("La marca debe colocarse dentro de la arena activa");
            return false;
        }

        ActiveMode = PlayerActionMode.None;
        HideAllPreviews();
        mgr.ExecutePlayerAction(marcAPCost, PerformMarcPointRoutine(cursorWorld), PlayerActionKind.Marc);
        return true;
    }

    public IEnumerator PerformMarcPointRoutine(Vector3 worldPoint)
    {
        CancelActiveMode();
        SetFacing(worldPoint.x - transform.position.x);
        Vector3 origin = GetAttackOrigin(PlayerActionMode.Marc);
        Color pointColor = new Color(0.55f, 1f, 0.85f, 0.95f);

        worldPoint.z = 0f;
        Phase2Projectile.SpawnProceduralRing(worldPoint, 0.2f, 0.95f, pointColor, 0.25f, 24);
        Phase2Projectile.SpawnSparkBurst(origin, vfxSparkSprite, pointColor, 5, 3.2f, 0.1f);
        Phase2Projectile.SpawnSparkBurst(worldPoint, vfxSparkSprite, pointColor, 8, 4.0f, 0.12f);

        hasFixedMarkPoint = true;
        markedWorldPoint = worldPoint;
        marcTurnsRemaining = 1;
        marcCooldownRemaining = 0;
        marcUsedThisTurn = true;

        yield return new WaitForSeconds(0.18f);
    }

    // ---------------- Cohete (Rocket - Nivel 3+) ----------------

    public bool EnterRocketMode()
    {
        if (IsDead) return false;
        if (rocketUsedThisTurn)
        {
            TurnCombatManager mgr = TurnCombatManager.Instance;
            if (mgr != null) mgr.SetStatus("Ya has usado Cohete este turno (1 por turno)");
            return false;
        }
        CancelActiveMode();
        ActiveMode = PlayerActionMode.Rocket;
        EnsurePreviewVisuals();
        IsCurrentPreviewValid = RefreshRocketPreviewAtWorldPos(GetAttackOrigin(PlayerActionMode.Rocket) + new Vector3(FacingDir * 4f, 0f, 0f));
        return true;
    }

    public bool RefreshRocketPreviewAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Rocket || mgr == null) return false;

        EnsurePreviewVisuals();
        SetFacing(cursorWorld.x - transform.position.x);

        Vector3 origin = GetAttackOrigin(PlayerActionMode.Rocket);
        Vector2 delta = cursorWorld - (Vector2)origin;
        Vector2 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : new Vector2(FacingDir, 0f);
        Vector3 endPt = CastLinearPreviewEnd(origin, dir, rocketRange, 0.16f);

        Color red = new Color(1f, 0.25f, 0.18f, 0.95f);
        previewArc.enabled = true;
        previewArc.positionCount = 2;
        previewArc.startColor = red;
        previewArc.endColor = red;
        previewArc.SetPosition(0, origin);
        previewArc.SetPosition(1, endPt);

        previewCircle.enabled = true;
        previewCircle.startColor = red;
        previewCircle.endColor = red;
        Phase2Projectile.SetCirclePositions(previewCircle, endPt, rocketExplosionRadius);

        if (landingMarker != null)
        {
            landingMarker.SetActive(true);
            landingMarker.transform.position = endPt;
            if (landingMarkerSR != null) landingMarkerSR.color = red;
        }

        ShowFloatingLabel(
            endPt + new Vector3(0f, rocketExplosionRadius + 0.45f, 0f),
            $"COHETE ({rocketAPCost:0.#} PA)",
            red,
            new Vector2(2.6f, 0.52f));

        mgr.SetStatus($"Cohete ({rocketDamage} daño en área, R={rocketExplosionRadius:0.#}) - Clic para disparar");
        return true;
    }

    public bool TryConfirmRocketAtWorldPos(Vector2 cursorWorld)
    {
        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (IsDead || ActiveMode != PlayerActionMode.Rocket || mgr == null || !mgr.CanAcceptPlayerInput) return false;
        if (rocketUsedThisTurn)
        {
            CancelActiveMode();
            mgr.SetStatus("Ya has usado Cohete este turno (1 por turno)");
            return false;
        }

        SetFacing(cursorWorld.x - transform.position.x);
        Vector3 origin = GetAttackOrigin(PlayerActionMode.Rocket);
        Vector2 delta = cursorWorld - (Vector2)origin;
        Vector2 dir = delta.sqrMagnitude > 0.001f ? delta.normalized : new Vector2(FacingDir, 0f);

        ActiveMode = PlayerActionMode.None;
        HideAllPreviews();
        mgr.ExecutePlayerAction(rocketAPCost, PerformRocketRoutine(dir), PlayerActionKind.Rocket);
        return true;
    }

    public IEnumerator PerformRocketRoutine(Vector2 dir)
    {
        CancelActiveMode();
        SetFacing(dir.x);

        rocketUsedThisTurn = true;
        rocketCooldownRemaining = 0;
        Vector3 origin = GetAttackOrigin(PlayerActionMode.Rocket);

        yield return Phase2Projectile.FireRocket(
            origin,
            dir,
            rocketSpeed,
            rocketRange,
            rocketDamage,
            rocketExplosionRadius,
            rocketKnockbackDistance,
            rocketKnockbackSpeed,
            groundMask,
            enemyMask,
            obstacleMask,
            groundMask,
            transform);
    }

    // ---------------- Helpers de selección y previsualización ----------------

    private Vector3 CastLinearPreviewEnd(Vector3 origin, Vector2 dir, float maxDist, float radius)
    {
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin, radius, dir, maxDist, groundMask | enemyMask);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            return hit.distance > 0.0001f ? (Vector3)hit.point : origin;
        }
        return origin + (Vector3)(dir * maxDist);
    }

    private TurnEnemyBase FindTargetNearCursor(IReadOnlyList<TurnEnemyBase> candidates, Vector2 cursorWorld, float maxCursorDist)
    {
        TurnEnemyBase best = null;
        float bestDist = maxCursorDist;

        foreach (TurnEnemyBase enemy in candidates)
        {
            if (enemy == null || !enemy.IsAlive) continue;
            Collider2D col = enemy.GetComponent<Collider2D>();
            if (col != null && col.OverlapPoint(cursorWorld)) return enemy;

            float d = Vector2.Distance(enemy.BodyCenter, cursorWorld);
            if (d <= bestDist)
            {
                bestDist = d;
                best = enemy;
            }
        }
        return best;
    }

    private void UpdateActiveMarkRing()
    {
        if (!HasValidMark)
        {
            if (activeMarkRing != null) activeMarkRing.enabled = false;
            return;
        }

        if (activeMarkRing == null)
        {
            GameObject ringGO = new GameObject("ActiveEnemyMarkRing");
            activeMarkRing = ringGO.AddComponent<LineRenderer>();
            activeMarkRing.useWorldSpace = true;
            activeMarkRing.loop = true;
            activeMarkRing.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            activeMarkRing.sortingOrder = 7;
            activeMarkRing.startWidth = 0.055f;
            activeMarkRing.endWidth = 0.055f;
            activeMarkRing.positionCount = 24;
        }

        float pulse = 0.65f + 0.12f * Mathf.Sin(Time.time * 6f);
        Color col = new Color(0.55f, 1f, 0.85f, 0.92f);
        activeMarkRing.enabled = true;
        activeMarkRing.startColor = col;
        activeMarkRing.endColor = col;
        Phase2Projectile.SetCirclePositions(activeMarkRing, markedWorldPoint, pulse);
    }

    private void OnDestroy()
    {
        if (activeMarkRing != null) Destroy(activeMarkRing.gameObject);
    }

    // ---------------- Salud y muerte ----------------

    public void RecibirDanio(int cantidad)
    {
        if (IsDead || cantidad <= 0) return;

        currentHealth = Mathf.Max(0, currentHealth - cantidad);
        if (overheadBar != null) overheadBar.SetHealth(currentHealth, maxHealth, showWhenFull: true);
        SoundEffectsManager.Instance?.PlayHit();

        if (currentHealth <= 0)
        {
            Die();
        }
        else
        {
            StartCoroutine(HitFlashRoutine());
        }
    }

    private void Die()
    {
        if (IsDead) return;
        IsDead = true;
        CancelJumpMode();

        if (overheadBar != null) overheadBar.SetHealth(0, maxHealth, showWhenFull: false);
        foreach (Collider2D col in GetComponents<Collider2D>()) col.enabled = false;

        if (TurnCombatManager.Instance != null) TurnCombatManager.Instance.NotifyPlayerDied();

        Phase2Projectile.SpawnSparkBurst(BodyCenter, vfxSparkSprite, new Color(1f, 0.4f, 0.2f, 1f), 12, 4.8f, 0.16f);
        StartCoroutine(FadeOutRoutine());
    }

    private IEnumerator HitFlashRoutine()
    {
        if (spriteRenderer == null) yield break;
        Color orig = spriteRenderer.color;
        spriteRenderer.color = new Color(1f, 0.4f, 0.4f, 1f);
        yield return new WaitForSeconds(0.14f);
        if (spriteRenderer != null) spriteRenderer.color = orig;
    }

    private IEnumerator FadeOutRoutine()
    {
        float t = 0f;
        Color c0 = spriteRenderer != null ? spriteRenderer.color : Color.white;
        while (t < 0.4f)
        {
            t += Time.deltaTime;
            if (spriteRenderer != null)
            {
                Color c = c0;
                c.a = 1f - Mathf.Clamp01(t / 0.4f);
                spriteRenderer.color = c;
            }
            yield return null;
        }
    }

    // ---------------- Previsualización del arco ----------------

    private static Sprite GetSolidPillSprite()
    {
        if (solidPillSpriteCache == null)
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            Color32[] pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            tex.SetPixels32(pixels);
            tex.Apply();
            solidPillSpriteCache = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            solidPillSpriteCache.name = "Phase2SolidPill_Runtime";
        }
        return solidPillSpriteCache;
    }

    private void EnsurePreviewVisuals()
    {
        if (previewArc == null)
        {
            GameObject arcGO = new GameObject("JumpPreviewArc");
            arcGO.transform.SetParent(transform, false);
            previewArc = arcGO.AddComponent<LineRenderer>();
            previewArc.useWorldSpace = true;
            previewArc.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            previewArc.sortingOrder = 6;
            previewArc.startWidth = 0.06f;
            previewArc.endWidth = 0.06f;
            previewArc.positionCount = 19;
        }

        if (previewCircle == null)
        {
            GameObject circleGO = new GameObject("ActionPreviewCircle");
            circleGO.transform.SetParent(transform, false);
            previewCircle = circleGO.AddComponent<LineRenderer>();
            previewCircle.useWorldSpace = true;
            previewCircle.loop = true;
            previewCircle.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            previewCircle.sortingOrder = 6;
            previewCircle.startWidth = 0.055f;
            previewCircle.endWidth = 0.055f;
            previewCircle.positionCount = 32;
        }

        if (targetHighlightRing == null)
        {
            GameObject hiGO = new GameObject("TargetHighlightRing");
            hiGO.transform.SetParent(transform, false);
            targetHighlightRing = hiGO.AddComponent<LineRenderer>();
            targetHighlightRing.useWorldSpace = true;
            targetHighlightRing.loop = true;
            targetHighlightRing.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            targetHighlightRing.sortingOrder = 7;
            targetHighlightRing.startWidth = 0.07f;
            targetHighlightRing.endWidth = 0.07f;
            targetHighlightRing.positionCount = 28;
        }

        if (landingMarker == null)
        {
            landingMarker = new GameObject("JumpLandingMarker");
            landingMarker.transform.SetParent(transform, false);
            landingMarker.transform.localScale = new Vector3(0.9f, 0.9f, 1f);
            landingMarkerSR = landingMarker.AddComponent<SpriteRenderer>();
            landingMarkerSR.sprite = vfxGlowSprite != null ? vfxGlowSprite : vfxSparkSprite;
            landingMarkerSR.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            landingMarkerSR.sortingOrder = 6;
        }

        if (previewLabelRoot == null)
        {
            previewLabelRoot = new GameObject("JumpPreviewLabel");
            previewLabelRoot.transform.SetParent(transform, false);

            GameObject backdropGO = new GameObject("Backdrop");
            backdropGO.transform.SetParent(previewLabelRoot.transform, false);
            previewLabelBackdropSR = backdropGO.AddComponent<SpriteRenderer>();
            previewLabelBackdropSR.sprite = GetSolidPillSprite();
            previewLabelBackdropSR.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            previewLabelBackdropSR.sortingOrder = 9;
            previewLabelBackdropSR.color = new Color(0.05f, 0.07f, 0.12f, 0.85f);

            GameObject textGO = new GameObject("LabelText");
            textGO.transform.SetParent(previewLabelRoot.transform, false);
            RectTransform rt = textGO.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(4.2f, 1.4f);

            previewLabelText = textGO.AddComponent<TextMeshPro>();
            TMP_FontAsset fontAsset = TMP_Settings.defaultFontAsset;
            if (fontAsset == null)
            {
                TMP_Text anyTmp = FindAnyObjectByType<TMP_Text>();
                if (anyTmp != null) fontAsset = anyTmp.font;
            }
            if (fontAsset != null) previewLabelText.font = fontAsset;

            previewLabelText.fontSize = 3.2f;
            previewLabelText.fontStyle = FontStyles.Bold;
            previewLabelText.alignment = TextAlignmentOptions.Center;
            previewLabelText.textWrappingMode = TextWrappingModes.NoWrap;
            previewLabelText.sortingOrder = 10;
        }
    }

    private void ShowFloatingLabel(Vector3 worldPos, string text, Color color, Vector2 backdropScale, bool isInvalidStyle = false)
    {
        if (previewLabelRoot == null || previewLabelText == null) return;
        previewLabelRoot.SetActive(true);
        previewLabelRoot.transform.position = worldPos;

        Vector3 pScale = transform.lossyScale;
        previewLabelRoot.transform.localScale = new Vector3(
            1f / Mathf.Max(0.01f, Mathf.Abs(pScale.x)) * Mathf.Sign(pScale.x == 0f ? 1f : pScale.x),
            1f / Mathf.Max(0.01f, Mathf.Abs(pScale.y)),
            1f);

        previewLabelText.text = text;
        previewLabelText.color = color;
        if (previewLabelBackdropSR != null)
        {
            previewLabelBackdropSR.transform.localScale = new Vector3(backdropScale.x, backdropScale.y, 1f);
            previewLabelBackdropSR.color = isInvalidStyle
                ? new Color(0.14f, 0.04f, 0.05f, 0.88f)
                : new Color(0.05f, 0.07f, 0.12f, 0.85f);
        }
    }

    private void UpdateJumpPreview(Vector3 cursorWorld, JumpTrajectory traj, bool isValid, string reason)
    {
        EnsurePreviewVisuals();
        SetFacing(cursorWorld.x - transform.position.x);

        Color color = !isValid
            ? new Color(1f, 0.3f, 0.3f, 0.92f)
            : (traj.apCost <= shortJumpAPCost + 0.01f
                ? new Color(0.3f, 1f, 0.45f, 0.95f)
                : new Color(0.25f, 0.85f, 1f, 0.95f));

        previewArc.enabled = true;
        previewArc.positionCount = 19;
        previewArc.startColor = color;
        previewArc.endColor = color;
        for (int i = 0; i < previewArc.positionCount; i++)
        {
            float t = (float)i / (previewArc.positionCount - 1);
            previewArc.SetPosition(i, Phase2Projectile.EvalParabola(traj.startFeet, traj.endFeet, traj.feetApexY, t));
        }

        landingMarker.SetActive(true);
        landingMarker.transform.position = traj.endFeet;
        if (landingMarkerSR != null) landingMarkerSR.color = color;

        Vector3 apexWorld = Phase2Projectile.EvalParabola(traj.startFeet, traj.endFeet, traj.feetApexY, 0.5f);
        if (isValid)
        {
            string baseCost = traj.apCost <= shortJumpAPCost + 0.01f ? "0.5 PA" : "1 PA";
            string label = traj.foundGround ? baseCost : $"{baseCost} (AIRE)";
            Vector2 bgSize = traj.foundGround ? new Vector2(1.55f, 0.52f) : new Vector2(2.55f, 0.52f);
            ShowFloatingLabel(apexWorld + new Vector3(0f, 0.55f, 0f), label, color, bgSize);
        }
        else
        {
            bool hasReason = !string.IsNullOrEmpty(reason);
            string label = hasReason ? $"NO VÁLIDO\n{reason}" : "NO VÁLIDO";
            ShowFloatingLabel(
                apexWorld + new Vector3(0f, 0.55f, 0f),
                label,
                color,
                hasReason ? new Vector2(4.2f, 0.96f) : new Vector2(2.0f, 0.55f),
                isInvalidStyle: true);
        }
    }

    private void HideJumpPreview() => HideAllPreviews();

    private void HideAllPreviews()
    {
        if (previewArc != null) previewArc.enabled = false;
        if (previewCircle != null) previewCircle.enabled = false;
        if (targetHighlightRing != null) targetHighlightRing.enabled = false;
        if (landingMarker != null) landingMarker.SetActive(false);
        if (previewLabelRoot != null) previewLabelRoot.SetActive(false);
    }
}
