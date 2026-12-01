using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Jefe Zorg de la Fase 2 (Nivel 4): combate por turnos con 2 PA por turno y las mismas 5 acciones que Corben:
/// Salto validado, Cuerpo a cuerpo, Disparo 360°, Marca + Disparo guiado y Cohete telegrafiado al siguiente turno.
/// Independiente de CorbenController y del jefe volador de la Fase 1.
/// </summary>
public class ZorgBossEnemy : TurnEnemyBase
{
    [Header("Turnos y PA de Zorg")]
    [SerializeField] private float bossAPPerTurn = 2.0f;
    [SerializeField] private float delayBetweenActions = 0.35f;

    [Header("Cuerpo a cuerpo (20 daño)")]
    [SerializeField] private float meleeAPCost = 1.0f;
    [SerializeField] private int meleeDamage = 20;
    [SerializeField] private float meleeRange = 2.6f;
    [SerializeField] private float meleeKnockback = 1.8f;
    [SerializeField] private float meleeKnockbackSpeed = 10f;

    [Header("Disparo normal 360° (16 daño)")]
    [SerializeField] private float normalShotAPCost = 1.0f;
    [SerializeField] private int normalShotDamage = 16;
    [SerializeField] private float normalShotRange = 15f;
    [SerializeField] private float normalShotSpeed = 22f;

    [Header("Marca + Disparo guiado (12 daño)")]
    [SerializeField] private float marcAPCost = 1.0f;
    [SerializeField] private int marcDurationTurns = 1;
    [SerializeField] private int marcCooldownTurns = 4;
    [SerializeField] private float guidedShotAPCost = 1.0f;
    [SerializeField] private int guidedShotDamage = 12;
    [SerializeField] private float guidedShotRange = 20f;
    [SerializeField] private float guidedShotSpeed = 18f;
    [SerializeField] private float guidedTurnRate = 480f;

    [Header("Cohete telegrafiado (Telegraph turno N -> Impacto turno N+1)")]
    [SerializeField] private float rocketAPCost = 1.0f;
    [SerializeField] private int rocketDamage = 26;
    [SerializeField] private float rocketRadius = 2.4f;
    [SerializeField] private float rocketKnockback = 2.2f;
    [SerializeField] private float rocketKnockbackSpeed = 10.5f;
    [SerializeField] private float rocketSpeed = 15f;
    [SerializeField] private int rocketCooldownTurns = 3;

    [Header("Salto táctico de Zorg")]
    [SerializeField] private float shortJumpMaxDistance = 2.5f;
    [SerializeField] private float shortJumpAPCost = 0.5f;
    [SerializeField] private float longJumpMaxDistance = 5.0f;
    [SerializeField] private float longJumpAPCost = 1.0f;
    [SerializeField] private float upwardHeightWeight = 0.95f;
    [SerializeField] private float downwardHeightWeight = 0.35f;
    [SerializeField] private float jumpArcBonusHeight = 0.9f;
    [SerializeField] private float jumpDurationMin = 0.28f;
    [SerializeField] private float jumpDurationMax = 0.56f;
    [SerializeField] private float arenaMinX = -8.5f;
    [SerializeField] private float arenaMaxX = 20.5f;

    private int marcCooldownRemaining;
    private int playerMarkedTurnsRemaining;
    private Vector3 bossMarkedWorldPoint;
    private int rocketCooldownRemaining;
    private bool hasPendingRocket;
    private Vector3 pendingRocketTarget;

    private CorbenController trackedPlayer;
    private LineRenderer bossMarkRing;
    private GameObject rocketWarningGO;
    private LineRenderer rocketWarningRing;
    private TextMeshPro rocketWarningText;

    public bool HasPendingRocket => hasPendingRocket;
    public Vector3 PendingRocketTarget => pendingRocketTarget;
    public bool IsPlayerMarkedByBoss => playerMarkedTurnsRemaining > 0;
    public int RocketCooldownRemaining => rocketCooldownRemaining;
    public int MarcCooldownRemaining => marcCooldownRemaining;
    public float LastTurnAPSpent { get; private set; }
    public string LastActionSummary { get; private set; } = string.Empty;
    public int TotalJumpsExecuted { get; private set; }
    public int TotalMarcsExecuted { get; private set; }
    public readonly List<EnemyActionKind> ActionHistory = new List<EnemyActionKind>();

    protected override void Awake()
    {
        displayName = "Zorg";
        if (maxHealth < 100) maxHealth = 170;
        base.Awake();
    }

    private void Update()
    {
        UpdateBossMarkVisual();
        UpdateRocketTelegraphPulse();
    }

    public override void ResetEnemyForLevel()
    {
        base.ResetEnemyForLevel();
        marcCooldownRemaining = 0;
        playerMarkedTurnsRemaining = 0;
        rocketCooldownRemaining = 0;
        hasPendingRocket = false;
        LastTurnAPSpent = 0f;
        LastActionSummary = string.Empty;
        TotalJumpsExecuted = 0;
        TotalMarcsExecuted = 0;
        ActionHistory.Clear();
        CleanupBossVisuals();
    }

    protected override void Die()
    {
        hasPendingRocket = false;
        playerMarkedTurnsRemaining = 0;
        CleanupBossVisuals();
        base.Die();
    }

    private void OnDestroy()
    {
        CleanupBossVisuals();
    }

    private void CleanupBossVisuals()
    {
        if (bossMarkRing != null) bossMarkRing.enabled = false;
        if (rocketWarningGO != null)
        {
            Destroy(rocketWarningGO);
            rocketWarningGO = null;
            rocketWarningRing = null;
            rocketWarningText = null;
        }
    }

    public override IEnumerator ExecuteEnemyTurn(CorbenController player, TurnCombatManager manager)
    {
        if (!IsAlive || player == null || player.IsDead) yield break;
        trackedPlayer = player;
        LastTurnAPSpent = 0f;
        LastActionSummary = string.Empty;

        if (marcCooldownRemaining > 0) marcCooldownRemaining--;
        if (rocketCooldownRemaining > 0) rocketCooldownRemaining--;

        // 1. Resolver cohete telegrafiado del turno anterior al INICIO de este turno
        if (hasPendingRocket)
        {
            hasPendingRocket = false;
            Vector3 blastPos = pendingRocketTarget;
            if (rocketWarningGO != null)
            {
                Destroy(rocketWarningGO);
                rocketWarningGO = null;
                rocketWarningRing = null;
                rocketWarningText = null;
            }

            FaceTarget(blastPos);
            Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;
            Vector2 dir = ((Vector2)(blastPos - origin)).sqrMagnitude > 0.001f
                ? ((Vector2)(blastPos - origin)).normalized
                : Vector2.left;

            if (manager != null) manager.SetStatus("Zorg: ¡Lanzando cohete!");
            LastActionSummary += "[ResolveRocket] ";
            float dist = Mathf.Max(0.4f, Vector2.Distance(origin, blastPos));

            yield return Phase2Projectile.FireRocket(
                origin,
                dir,
                rocketSpeed,
                dist,
                rocketDamage,
                rocketRadius,
                rocketKnockback,
                rocketKnockbackSpeed,
                coverMask,
                playerMask,
                obstacleMask,
                coverMask,
                transform);

            if (!IsAlive || player.IsDead) yield break;
            yield return new WaitForSeconds(delayBetweenActions);
        }

        float ap = bossAPPerTurn;
        int jumpsThisTurn = 0;
        int actionsCompletedThisTurn = 0;
        int guard = 0;
        LayerMask enemyLayerMask = LayerMask.GetMask("Enemy");

        while (ap >= 0.49f && IsAlive && player != null && !player.IsDead && guard < 4)
        {
            guard++;
            FaceTarget(player.transform.position);
            Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;
            Bounds arenaBounds = manager != null ? manager.CurrentArenaBounds : new Bounds(new Vector3(6.1f, 0f, 0f), new Vector3(29.97f, 10f, 1f));

            float horizDist = Mathf.Abs(player.BodyCenter.x - BodyCenter.x);
            bool clearMeleeLine = Physics2D.Linecast(BodyCenter, player.BodyCenter, coverMask).collider == null;
            bool inMeleeRange = IsOnComparableTier(player) && horizDist <= meleeRange && clearMeleeLine;
            bool hasClearShot = HasClearRangedLineOfFire(player, normalShotRange, 0.12f, out Vector2 aimDir);
            bool standingInHazard = IsNearIntactBarrel(BodyCenter, 3.0f);
            bool preferredAttackBlockedByRepeat =
                (inMeleeRange && !CanExecuteAction(EnemyActionKind.Melee)) ||
                (!inMeleeRange && hasClearShot && !CanExecuteAction(EnemyActionKind.Shot));

            // 0. Salto táctico proactivo (salir de peligros, romper bloqueo por acción repetida, ganar LOS o mejor alcance manteniendo >= 1 PA)
            if (jumpsThisTurn == 0 && ap >= shortJumpAPCost - 0.001f)
            {
                CorbenController.JumpTrajectory escapeTraj = default;
                bool shouldEscapeHazard = standingInHazard && TryChooseTacticalJump(player, ap, out escapeTraj, minImprovement: -1.5f);
                if (shouldEscapeHazard)
                {
                    ap -= escapeTraj.apCost;
                    LastTurnAPSpent += escapeTraj.apCost;
                    jumpsThisTurn++;
                    actionsCompletedThisTurn++;
                    TotalJumpsExecuted++;
                    RecordBossAction(EnemyActionKind.Jump, $"[Jump({escapeTraj.apCost:0.#})] ");
                    if (manager != null) manager.SetStatus("Zorg esquiva el peligro");
                    yield return PerformBossJump(escapeTraj);
                    if (!IsAlive || player.IsDead) yield break;
                    if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                    continue;
                }

                // Si su ataque preferido está bloqueado por repetición o no tiene ángulo limpio y puede conservar >= 1 PA, salta primero
                float reserveBudget = ap >= 1.5f ? (ap - 1.0f + 0.001f) : ap;
                bool wantRepositionBeforeAttack = ap >= 1.5f && (preferredAttackBlockedByRepeat || !hasClearShot || (!inMeleeRange && CanExecuteAction(EnemyActionKind.Shot)));
                float reqImprovement = preferredAttackBlockedByRepeat ? -0.8f : (hasClearShot ? 0.45f : 0.2f);
                CorbenController.JumpTrajectory preTraj = default;
                if (wantRepositionBeforeAttack && TryChooseTacticalJump(player, reserveBudget, out preTraj, minImprovement: reqImprovement))
                {
                    ap -= preTraj.apCost;
                    LastTurnAPSpent += preTraj.apCost;
                    jumpsThisTurn++;
                    actionsCompletedThisTurn++;
                    TotalJumpsExecuted++;
                    RecordBossAction(EnemyActionKind.Jump, $"[Jump({preTraj.apCost:0.#})] ");
                    if (manager != null) manager.SetStatus("Zorg se reposiciona");
                    yield return PerformBossJump(preTraj);
                    if (!IsAlive || player.IsDead) yield break;
                    if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                    continue;
                }
            }

            // A. Cuerpo a cuerpo si Corben está en rango melee al mismo nivel (respetando no repetir)
            if (ap >= meleeAPCost - 0.001f && inMeleeRange && CanExecuteAction(EnemyActionKind.Melee))
            {
                ap -= meleeAPCost;
                LastTurnAPSpent += meleeAPCost;
                actionsCompletedThisTurn++;
                RecordBossAction(EnemyActionKind.Melee, "[Melee] ");
                if (manager != null) manager.SetStatus("Zorg: ¡Golpe potente!");
                yield return PerformBossMelee(player);
                if (!IsAlive || player.IsDead) yield break;
                if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                continue;
            }

            // B. Disparo guiado si ya hay marca activa (consumido en 1 disparo, evita otros enemigos)
            if (ap >= guidedShotAPCost - 0.001f && playerMarkedTurnsRemaining > 0 && CanExecuteAction(EnemyActionKind.Shot))
            {
                ap -= guidedShotAPCost;
                LastTurnAPSpent += guidedShotAPCost;
                actionsCompletedThisTurn++;
                playerMarkedTurnsRemaining = 0;
                RecordBossAction(EnemyActionKind.Shot, "[GuidedShot] ");
                if (manager != null) manager.SetStatus("Zorg: ¡Disparo guiado!");
                yield return new WaitForSeconds(0.18f);
                if (!IsAlive || player.IsDead) yield break;

                Vector3 fixedTarget = bossMarkedWorldPoint;
                Vector2 fallbackDir = ((Vector2)(fixedTarget - origin)).normalized;
                if (fallbackDir.sqrMagnitude < 0.001f) fallbackDir = Vector2.left;

                yield return Phase2Projectile.FireNavigatedGuidedTracer(
                    origin,
                    fallbackDir,
                    null,
                    () => fixedTarget,
                    arenaBounds,
                    guidedShotSpeed,
                    guidedShotDamage,
                    coverMask,
                    playerMask,
                    transform,
                    new Color(1f, 0.45f, 0.75f, 1f),
                    0.12f,
                    enemyLayerMask);

                if (!IsAlive || player.IsDead) yield break;
                if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                continue;
            }

            // C. Telegrafiar Cohete para el próximo turno del jefe (dando oportunidad justa al jugador de esquivar)
            if (ap >= rocketAPCost - 0.001f &&
                !hasPendingRocket &&
                rocketCooldownRemaining <= 0 &&
                CanExecuteAction(EnemyActionKind.TelegraphRocket) &&
                Vector2.Distance(origin, player.BodyCenter) <= 18f)
            {
                ap -= rocketAPCost;
                LastTurnAPSpent += rocketAPCost;
                actionsCompletedThisTurn++;
                RecordBossAction(EnemyActionKind.TelegraphRocket, "[TelegraphRocket] ");
                hasPendingRocket = true;
                pendingRocketTarget = player.BodyCenter;
                rocketCooldownRemaining = rocketCooldownTurns;
                SpawnRocketTelegraph(pendingRocketTarget);
                if (manager != null) manager.SetStatus("¡Zorg fija un cohete! ¡Muévete en el próximo turno!");
                yield return new WaitForSeconds(0.35f);
                if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                continue;
            }

            // D. Disparo normal 360° si hay línea de fuego despejada y no repite disparo consecutivo
            if (ap >= normalShotAPCost - 0.001f && hasClearShot && CanExecuteAction(EnemyActionKind.Shot))
            {
                ap -= normalShotAPCost;
                LastTurnAPSpent += normalShotAPCost;
                actionsCompletedThisTurn++;
                RecordBossAction(EnemyActionKind.Shot, "[NormalShot] ");
                if (manager != null) manager.SetStatus("Zorg: ¡Disparando!");
                yield return new WaitForSeconds(0.18f);
                if (!IsAlive || player.IsDead) yield break;

                yield return Phase2Projectile.FireLinearTracer(
                    origin,
                    aimDir,
                    normalShotSpeed,
                    normalShotRange + 1.5f,
                    normalShotDamage,
                    coverMask,
                    playerMask,
                    transform,
                    Color.white,
                    0.12f,
                    arenaBounds);

                if (!IsAlive || player.IsDead) yield break;
                if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                continue;
            }

            // E. Marca poco frecuente (como máximo cada ~4 turnos y solo si la cobertura bloquea el tiro directo y hay ruta guiada + >= 2 AP para disparar después)
            if (ap >= marcAPCost + guidedShotAPCost - 0.001f &&
                playerMarkedTurnsRemaining <= 0 &&
                marcCooldownRemaining <= 0 &&
                CanExecuteAction(EnemyActionKind.Marc) &&
                !hasClearShot &&
                !inMeleeRange)
            {
                Vector3 clampedMark = Phase2Pathfinder2D.GetInnerPlayableBounds(arenaBounds, 0.14f).ClosestPoint(player.BodyCenter);
                clampedMark.z = 0f;
                bool hasGuidedRoute = Phase2Pathfinder2D.TryFindPreferredPath(
                    origin,
                    clampedMark,
                    0.12f,
                    coverMask,
                    enemyLayerMask,
                    arenaBounds,
                    transform,
                    player.transform,
                    out _,
                    out _);

                if (hasGuidedRoute)
                {
                    ap -= marcAPCost;
                    LastTurnAPSpent += marcAPCost;
                    actionsCompletedThisTurn++;
                    TotalMarcsExecuted++;
                    RecordBossAction(EnemyActionKind.Marc, "[Marc] ");
                    bossMarkedWorldPoint = clampedMark;
                    playerMarkedTurnsRemaining = 1;
                    marcCooldownRemaining = Mathf.Max(3, marcCooldownTurns);

                    Color mag = new Color(1f, 0.35f, 0.85f, 0.95f);
                    Phase2Projectile.SpawnProceduralRing(bossMarkedWorldPoint, 0.35f, 1.35f, mag, 0.25f, 24);
                    Phase2Projectile.SpawnSparkBurst(origin, null, mag, 5, 3.2f, 0.1f);
                    if (manager != null) manager.SetStatus("Zorg marca una posición");
                    yield return new WaitForSeconds(0.28f);
                    if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                    continue;
                }
            }

            // F. Salto táctico tras ataque o si aún no saltó en el turno (mejora posición con propósito)
            if (jumpsThisTurn == 0 && TryChooseTacticalJump(player, ap, out CorbenController.JumpTrajectory postTraj, minImprovement: 0.35f))
            {
                ap -= postTraj.apCost;
                LastTurnAPSpent += postTraj.apCost;
                jumpsThisTurn++;
                actionsCompletedThisTurn++;
                TotalJumpsExecuted++;
                RecordBossAction(EnemyActionKind.Jump, $"[Jump({postTraj.apCost:0.#})] ");
                if (manager != null) manager.SetStatus("Zorg se reposiciona");
                yield return PerformBossJump(postTraj);
                if (!IsAlive || player.IsDead) yield break;
                if (ap >= 0.49f) yield return new WaitForSeconds(delayBetweenActions);
                continue;
            }

            break;
        }

        // Ninguna marca no disparada de Zorg persiste al siguiente turno
        playerMarkedTurnsRemaining = 0;

        if (actionsCompletedThisTurn == 0)
        {
            bool holdBlocked = !HasClearRangedLineOfFire(player, normalShotRange, 0.12f, out _) ? false : !CanExecuteAction(EnemyActionKind.Shot);
            yield return PerformHoldPrepareRoutine(manager, holdBlocked);
            LastActionSummary += "[Hold] ";
            ActionHistory.Add(EnemyActionKind.Hold);
        }
    }

    private IEnumerator PerformBossMelee(CorbenController player)
    {
        Vector3 startPos = transform.position;
        float dir = player.transform.position.x >= startPos.x ? 1f : -1f;
        FaceTarget(player.transform.position);
        Vector3 lungePos = startPos + new Vector3(dir * 0.38f, 0f, 0f);

        float t = 0f;
        while (t < 0.10f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(startPos, lungePos, Mathf.Clamp01(t / 0.10f));
            yield return null;
        }

        if (IsAlive && player != null && !player.IsDead)
        {
            Vector3 impactPos = Vector3.Lerp(BodyCenter, player.BodyCenter, 0.55f);
            Phase2Projectile.SpawnSparkBurst(impactPos, null, new Color(1f, 0.45f, 0.2f, 1f), 10, 4.8f, 0.14f);
            player.RecibirDanio(meleeDamage);
        }

        t = 0f;
        while (t < 0.11f)
        {
            t += Time.deltaTime;
            transform.position = Vector3.Lerp(lungePos, startPos, Mathf.Clamp01(t / 0.11f));
            yield return null;
        }
        transform.position = startPos;
        Physics2D.SyncTransforms();

        if (IsAlive && player != null && !player.IsDead)
        {
            yield return player.ApplyForcedKnockback(dir, meleeKnockback, meleeKnockbackSpeed);
        }
    }

    private void RecordBossAction(EnemyActionKind kind, string summaryToken)
    {
        RecordCompletedAction(kind);
        LastActionSummary += summaryToken;
        ActionHistory.Add(kind);
    }

    private bool IsNearIntactBarrel(Vector3 worldPos, float radius)
    {
        foreach (ExplosiveBarrel2D barrel in FindObjectsByType<ExplosiveBarrel2D>(FindObjectsInactive.Exclude))
        {
            if (barrel == null || barrel.HasDetonated || !barrel.gameObject.activeInHierarchy) continue;
            if (Vector2.Distance(worldPos, barrel.Center) <= radius) return true;
        }
        return false;
    }

    private bool HasClearLineFrom(Vector3 candidateBody, CorbenController player)
    {
        if (player == null || player.IsDead) return false;
        Vector2 delta = player.BodyCenter - candidateBody;
        float dist = delta.magnitude;
        if (dist <= 0.01f || dist > normalShotRange) return false;

        Vector2 dir = delta / dist;
        RaycastHit2D[] hits = Physics2D.CircleCastAll(candidateBody, 0.12f, dir, dist + 0.4f, coverMask | playerMask);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (((1 << hit.collider.gameObject.layer) & coverMask) != 0) return false;
            if (hit.collider.transform.IsChildOf(player.transform) || ((1 << hit.collider.gameObject.layer) & playerMask) != 0) return true;
        }
        return false;
    }

    public bool TryChooseTacticalJump(CorbenController player, float availableAP, out CorbenController.JumpTrajectory bestTraj, float minImprovement = 0.45f)
    {
        bestTraj = default;
        if (player == null || availableAP < shortJumpAPCost - 0.001f) return false;

        float currentScore = ScorePosition(BodyCenter, FeetY, player);
        float bestScore = currentScore - minImprovement;
        bool currentlyNearBarrel = IsNearIntactBarrel(BodyCenter, 3.0f);
        bool found = false;

        float[] offsetsX = { 4.6f, 3.6f, 2.4f, 1.6f, -1.6f, -2.4f, -3.6f, -4.6f };
        float[] offsetsY = { 0f, 2.2f, -2.2f, 3.6f, -3.6f };

        foreach (float oy in offsetsY)
        {
            foreach (float ox in offsetsX)
            {
                Vector2 candidate = new Vector2(
                    Mathf.Clamp(BodyCenter.x + ox, arenaMinX, arenaMaxX),
                    FeetY + oy);

                if (!EvaluateBossJump(candidate, availableAP, out CorbenController.JumpTrajectory traj)) continue;
                if (!currentlyNearBarrel && IsNearIntactBarrel(traj.endBody, 2.9f)) continue;
                if (hasPendingRocket && Vector2.Distance(traj.endBody, pendingRocketTarget) <= rocketRadius + 0.5f) continue;

                float sc = ScorePosition(traj.endBody, traj.endFeet.y, player);
                if (traj.rawDistance < 1.0f) sc += 0.5f;
                if (sc < bestScore)
                {
                    bestScore = sc;
                    bestTraj = traj;
                    found = true;
                }
            }
        }
        return found;
    }

    private float ScorePosition(Vector3 candidateBody, float candidateFeetY, CorbenController player)
    {
        Vector3 playerBody = player.BodyCenter;
        float dx = Mathf.Abs(candidateBody.x - playerBody.x);
        float dy = Mathf.Abs(candidateBody.y - playerBody.y);

        // Rango óptimo de combate entre 2.4u y 6.5u para combinar disparo/melee con margen
        float distPenalty = dx < 2.2f ? (2.2f - dx) * 1.4f : (dx > 6.5f ? (dx - 6.5f) * 0.85f : 0f);
        distPenalty += dy * 1.15f;

        if (HasClearLineFrom(candidateBody, player)) distPenalty -= 4.2f;
        bool sameTier = Mathf.Abs(player.FeetY - candidateFeetY) <= tierHeightTolerance;
        if (sameTier && dx <= meleeRange && Physics2D.Linecast(candidateBody, playerBody, coverMask).collider == null)
        {
            distPenalty -= 2.2f;
        }
        if (IsNearIntactBarrel(candidateBody, 3.0f)) distPenalty += 12.0f;
        if (hasPendingRocket && Vector2.Distance(candidateBody, pendingRocketTarget) <= rocketRadius + 0.6f) distPenalty += 10.0f;

        return distPenalty;
    }

    public bool EvaluateBossJump(Vector2 targetWorld, float availableAP, out CorbenController.JumpTrajectory trajectory)
    {
        forcedDisplacement.GetBodyBox(out Vector2 startCenter, out Vector2 bodySize);
        float startFeetY = forcedDisplacement.GetFeetY();

        Vector3 rootStart = transform.position;
        Vector3 rootToFeet = new Vector3(startCenter.x - rootStart.x, startFeetY - rootStart.y, 0f);
        Vector3 rootToBody = new Vector3(startCenter.x - rootStart.x, startCenter.y - rootStart.y, 0f);
        Vector3 startFeet = rootStart + rootToFeet;

        trajectory = default;
        if (targetWorld.x < arenaMinX || targetWorld.x > arenaMaxX) return false;

        RaycastHit2D[] groundHits = Physics2D.RaycastAll(new Vector2(targetWorld.x, targetWorld.y + 1.2f), Vector2.down, 4.5f, coverMask);
        bool foundGround = false;
        float bestDist = float.MaxValue;
        Vector2 landFeet2D = Vector2.zero;

        foreach (RaycastHit2D hit in groundHits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.normal.y < 0.7f) continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                landFeet2D = hit.point;
                foundGround = true;
            }
        }
        if (!foundGround) return false;
        if (landFeet2D.x < arenaMinX || landFeet2D.x > arenaMaxX) return false;

        Vector3 endFeet = new Vector3(landFeet2D.x, landFeet2D.y, 0f);
        Vector3 endRoot = endFeet - rootToFeet;
        float rawDist = Vector2.Distance(startFeet, endFeet);
        if (rawDist < 0.35f) return false;

        float dx = Mathf.Abs(endFeet.x - startFeet.x);
        float dy = endFeet.y - startFeet.y;
        float wy = dy > 0f ? dy * upwardHeightWeight : Mathf.Abs(dy) * downwardHeightWeight;
        float effectiveDist = Mathf.Sqrt(dx * dx + wy * wy);

        float apCost;
        if (effectiveDist <= shortJumpMaxDistance + 0.0005f) apCost = shortJumpAPCost;
        else if (effectiveDist <= longJumpMaxDistance + 0.0005f) apCost = longJumpAPCost;
        else return false;

        if (apCost > availableAP + 0.001f) return false;

        float feetApexY = Mathf.Max(startFeet.y, endFeet.y) + jumpArcBonusHeight;
        float rootApexY = feetApexY - rootToFeet.y;
        Vector3 startBody = rootStart + rootToBody;
        Vector3 endBody = endRoot + rootToBody;
        float bodyApexY = feetApexY + (rootToBody.y - rootToFeet.y);

        // Prohibir aterrizar dentro de terreno sólido, sobre Corben u otro enemigo vivo
        Vector2 destCheck = new Vector2(endBody.x, endBody.y + 0.05f);
        Collider2D[] blockers = Physics2D.OverlapBoxAll(destCheck, new Vector2(bodySize.x * 0.9f, bodySize.y * 0.85f), 0f, coverMask | playerMask | LayerMask.GetMask("Enemy"));
        foreach (Collider2D col in blockers)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;
            TurnEnemyBase otherEnemy = col.GetComponentInParent<TurnEnemyBase>();
            if (otherEnemy != null && !otherEnemy.IsAlive) continue;
            return false;
        }

        // Prohibir atravesar techos o paredes sólidas a lo largo del arco
        const int samples = 12;
        for (int i = 1; i < samples; i++)
        {
            float t = (float)i / samples;
            Vector3 p = Phase2Projectile.EvalParabola(startBody, endBody, bodyApexY, t);
            Collider2D hit = Physics2D.OverlapBox(p, new Vector2(bodySize.x * 0.65f, bodySize.y * 0.55f), 0f, coverMask);
            if (hit != null && !hit.transform.IsChildOf(transform)) return false;
        }

        float dur = Mathf.Lerp(jumpDurationMin, jumpDurationMax, Mathf.Clamp01(Mathf.InverseLerp(0.4f, longJumpMaxDistance, rawDist)));
        trajectory = new CorbenController.JumpTrajectory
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
            effectiveDistance = effectiveDist,
            apCost = apCost,
            duration = dur,
            foundGround = true
        };
        return true;
    }

    public IEnumerator PerformBossJump(CorbenController.JumpTrajectory traj)
    {
        FaceTarget(traj.endRoot);
        Vector3 origVisualScale = spriteRenderer != null ? spriteRenderer.transform.localScale : Vector3.one;
        if (spriteRenderer != null)
        {
            spriteRenderer.transform.localScale = new Vector3(origVisualScale.x * 1.06f, origVisualScale.y * 0.92f, origVisualScale.z);
        }
        yield return new WaitForSeconds(0.08f);
        if (spriteRenderer != null)
        {
            spriteRenderer.transform.localScale = new Vector3(origVisualScale.x * 0.94f, origVisualScale.y * 1.07f, origVisualScale.z);
        }

        float dur = Mathf.Max(0.16f, traj.duration);
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            transform.position = Phase2Projectile.EvalParabola(traj.startRoot, traj.endRoot, traj.rootApexY, k);
            yield return null;
        }

        transform.position = traj.endRoot;
        Physics2D.SyncTransforms();
        if (forcedDisplacement != null) forcedDisplacement.SnapToGround(coverMask, 0.4f);

        if (spriteRenderer != null) spriteRenderer.transform.localScale = origVisualScale;
        Phase2Projectile.SpawnSparkBurst(new Vector3(transform.position.x, FeetY, 0f), null, new Color(1f, 0.65f, 0.3f, 0.85f), 6, 2.5f, 0.1f);
        yield return new WaitForSeconds(0.12f);
    }

    private void SpawnRocketTelegraph(Vector3 targetPos)
    {
        CleanupRocketTelegraphOnly();

        rocketWarningGO = new GameObject("ZorgRocketTelegraph");
        rocketWarningGO.transform.position = targetPos;

        rocketWarningRing = rocketWarningGO.AddComponent<LineRenderer>();
        rocketWarningRing.useWorldSpace = true;
        rocketWarningRing.loop = true;
        rocketWarningRing.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
        rocketWarningRing.sortingOrder = 7;
        rocketWarningRing.startWidth = 0.08f;
        rocketWarningRing.endWidth = 0.08f;
        rocketWarningRing.positionCount = 32;
        Phase2Projectile.SetCirclePositions(rocketWarningRing, targetPos, rocketRadius);

        GameObject txtGO = new GameObject("WarningLabel");
        txtGO.transform.SetParent(rocketWarningGO.transform, false);
        txtGO.transform.localPosition = new Vector3(0f, rocketRadius + 0.45f, 0f);
        RectTransform rt = txtGO.AddComponent<RectTransform>();
        rt.sizeDelta = new Vector2(5f, 1.2f);

        rocketWarningText = txtGO.AddComponent<TextMeshPro>();
        TMP_FontAsset fontAsset = TMP_Settings.defaultFontAsset;
        if (fontAsset == null)
        {
            TMP_Text anyTmp = FindAnyObjectByType<TMP_Text>();
            if (anyTmp != null) fontAsset = anyTmp.font;
        }
        if (fontAsset != null) rocketWarningText.font = fontAsset;
        rocketWarningText.text = "¡COHETE EN CAMINO!";
        rocketWarningText.fontSize = 3.2f;
        rocketWarningText.fontStyle = FontStyles.Bold;
        rocketWarningText.alignment = TextAlignmentOptions.Center;
        rocketWarningText.color = new Color(1f, 0.3f, 0.2f, 1f);
        rocketWarningText.sortingOrder = 10;
    }

    private void CleanupRocketTelegraphOnly()
    {
        if (rocketWarningGO != null)
        {
            Destroy(rocketWarningGO);
            rocketWarningGO = null;
            rocketWarningRing = null;
            rocketWarningText = null;
        }
    }

    private void UpdateRocketTelegraphPulse()
    {
        if (rocketWarningRing == null) return;
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 8f);
        Color rc = new Color(1f, 0.22f, 0.16f, 0.55f + 0.4f * pulse);
        rocketWarningRing.startColor = rc;
        rocketWarningRing.endColor = rc;
    }

    private void UpdateBossMarkVisual()
    {
        if (!IsAlive || playerMarkedTurnsRemaining <= 0)
        {
            if (bossMarkRing != null) bossMarkRing.enabled = false;
            return;
        }

        if (bossMarkRing == null)
        {
            GameObject ringGO = new GameObject("BossMarkRing");
            bossMarkRing = ringGO.AddComponent<LineRenderer>();
            bossMarkRing.useWorldSpace = true;
            bossMarkRing.loop = true;
            bossMarkRing.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            bossMarkRing.sortingOrder = 7;
            bossMarkRing.startWidth = 0.06f;
            bossMarkRing.endWidth = 0.06f;
            bossMarkRing.positionCount = 24;
        }

        float pulse = 0.75f + 0.12f * Mathf.Sin(Time.time * 6f);
        Color mag = new Color(1f, 0.35f, 0.85f, 0.92f);
        bossMarkRing.enabled = true;
        bossMarkRing.startColor = mag;
        bossMarkRing.endColor = mag;
        Phase2Projectile.SetCirclePositions(bossMarkRing, bossMarkedWorldPoint, pulse);
    }
}
