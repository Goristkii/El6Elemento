using System.Collections;
using UnityEngine;

/// <summary>
/// Policía (Enemy_PoliceOfficer): 35 HP.
/// - Si Corben está a altura comparable con línea de tiro horizontal despejada: dispara por 10 de daño.
/// - Si una cobertura bloquea el tiro o Corben está en otra altura y el enfriamiento (3 turnos) lo permite:
///   lanza una granada eléctrica en arco (6 de daño, trayecto validado contra techos sólidos, aviso legible)
///   que además reduce a la mitad el alcance de salto de Corben en su próximo turno.
/// - Si ningún ataque es válido, termina su turno.
/// </summary>
public class PoliceOfficerEnemy : TurnEnemyBase
{
    [Header("Disparo horizontal")]
    [SerializeField] private int shotDamage = 10;
    [SerializeField] private float shotRange = 14f;
    [SerializeField] private float shotSpeed = 18f;

    [Header("Granada eléctrica (Arco)")]
    [SerializeField] private int grenadeDamage = 6;
    [SerializeField] private float grenadeMinRange = 1.5f;
    [SerializeField] private float grenadeMaxRange = 16f;
    [SerializeField] private int grenadeCooldownTurns = 3;
    [SerializeField] private float grenadeTelegraphDuration = 0.45f;
    [SerializeField] private float grenadeFlightDuration = 0.65f;
    [SerializeField] private float grenadeSplashRadius = 1.25f;

    [Header("Penalización de salto (Granada eléctrica)")]
    [SerializeField] private bool halvesPlayerJumpRange = true;
    [SerializeField] private float jumpModifierFactor = 0.5f;

    private int grenadeCooldownRemaining = 0;
    private static readonly float[] CandidateApexOffsets = { 2.0f, 3.2f, 4.4f };

    public int GrenadeCooldownRemaining => grenadeCooldownRemaining;

    protected override void Awake()
    {
        displayName = "Policía";
        maxHealth = 35;
        base.Awake();
    }

    public override void ResetEnemyForLevel()
    {
        base.ResetEnemyForLevel();
        grenadeCooldownRemaining = 0;
    }

    public override IEnumerator ExecuteEnemyTurn(CorbenController player, TurnCombatManager manager)
    {
        if (!IsAlive || player == null || player.IsDead) yield break;

        if (grenadeCooldownRemaining > 0) grenadeCooldownRemaining--;

        FaceTarget(player.transform.position);
        Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;

        // 1. Disparo 360° si hay línea de fuego despejada y no repite la acción anterior
        bool hasShotLine = HasClearRangedLineOfFire(player, shotRange, 0.12f, out Vector2 aimDir);
        if (hasShotLine && CanExecuteAction(EnemyActionKind.Shot))
        {
            RecordCompletedAction(EnemyActionKind.Shot);
            if (manager != null) manager.SetStatus($"{displayName}: ¡Dispara!");
            yield return new WaitForSeconds(0.2f);
            if (!IsAlive || player.IsDead) yield break;

            Bounds? arenaBounds = manager != null ? (Bounds?)manager.CurrentArenaBounds : null;
            yield return Phase2Projectile.FireLinearTracer(
                origin,
                aimDir,
                shotSpeed,
                shotRange + 1.5f,
                shotDamage,
                coverMask,
                playerMask,
                transform,
                Color.white,
                0.12f,
                arenaBounds);
            yield break;
        }

        // 2. Granada eléctrica en arco si está en rango, sin cooldown, sin techos y no repite la acción anterior
        float distToPlayer = Vector2.Distance(origin, player.BodyCenter);
        float validApexY = 0f;
        bool canGrenade = grenadeCooldownRemaining <= 0 &&
            distToPlayer >= grenadeMinRange &&
            distToPlayer <= grenadeMaxRange &&
            TryFindValidGrenadeArc(origin, player.BodyCenter, out validApexY);

        if (canGrenade && CanExecuteAction(EnemyActionKind.Grenade))
        {
            RecordCompletedAction(EnemyActionKind.Grenade);
            if (manager != null) manager.SetStatus($"{displayName}: ¡Granada eléctrica!");
            Vector3 targetPos = player.BodyCenter;

            Phase2Projectile.SpawnTelegraphArcAndWarning(
                origin,
                targetPos,
                validApexY,
                grenadeTelegraphDuration + grenadeFlightDuration,
                new Color(0.3f, 0.85f, 1f, 0.9f),
                glowSprite);

            yield return new WaitForSeconds(grenadeTelegraphDuration);
            if (!IsAlive || player.IsDead) yield break;

            grenadeCooldownRemaining = grenadeCooldownTurns;

            yield return Phase2Projectile.FireArc(
                origin,
                targetPos,
                validApexY,
                grenadeFlightDuration,
                grenadeDamage,
                grenadeSplashRadius,
                coverMask,
                playerMask,
                transform,
                projectileSprite,
                glowSprite,
                new Color(0.35f, 0.9f, 1f, 1f),
                onTargetHit: hitCol =>
                {
                    if (halvesPlayerJumpRange && hitCol != null)
                    {
                        CorbenController hitPlayer = hitCol.GetComponentInParent<CorbenController>();
                        if (hitPlayer != null && !hitPlayer.IsDead)
                        {
                            hitPlayer.ApplyJumpRangeModifier(jumpModifierFactor, 1);
                            if (manager != null) manager.SetStatus("¡Aturdido! Alcance de salto a la mitad el próximo turno");
                        }
                    }
                });
            yield break;
        }

        // 3. Ningún ataque permitido: mantiene/prepara posición visiblemente
        bool blockedByRepeat =
            (hasShotLine && !CanExecuteAction(EnemyActionKind.Shot)) ||
            (canGrenade && !CanExecuteAction(EnemyActionKind.Grenade));
        yield return PerformHoldPrepareRoutine(manager, blockedByRepeat);
    }

    /// <summary>
    /// Valida arcos candidatos contra coverMask para impedir trayectorias imposibles a través de techos sólidos.
    /// </summary>
    public bool TryFindValidGrenadeArc(Vector3 start, Vector3 target, out float bestApexY)
    {
        float baseTop = Mathf.Max(start.y, target.y);
        foreach (float offset in CandidateApexOffsets)
        {
            float candidateApex = baseTop + offset;
            if (IsArcClear(start, target, candidateApex))
            {
                bestApexY = candidateApex;
                return true;
            }
        }
        bestApexY = baseTop + 2.5f;
        return false;
    }

    private bool IsArcClear(Vector3 start, Vector3 target, float apexY)
    {
        const int steps = 14;
        Vector3 prev = start;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector3 next = Phase2Projectile.EvalParabola(start, target, apexY, t);
            // Ignora el tramo final junto a los pies del objetivo
            if (i < steps - 1)
            {
                Vector2 delta = next - prev;
                float dist = delta.magnitude;
                if (dist > 0.001f)
                {
                    RaycastHit2D hit = Physics2D.CircleCast(prev, 0.14f, delta / dist, dist, coverMask);
                    if (hit.collider != null && !hit.collider.transform.IsChildOf(transform))
                    {
                        return false;
                    }
                }
            }
            prev = next;
        }
        return true;
    }
}
