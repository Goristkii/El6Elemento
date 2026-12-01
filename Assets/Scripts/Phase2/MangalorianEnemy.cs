using System.Collections;
using UnityEngine;

/// <summary>
/// Mangaloriano (Enemy_mangalor): 55 HP.
/// - Si Corben está a distancia corta cuerpo a cuerpo en el mismo nivel: golpea por 18 de daño.
/// - Si no, si hay línea de tiro horizontal despejada a alcance corto-medio: dispara una ráfaga por 14 de daño TOTAL.
/// - Si ningún ataque es válido, termina su turno.
/// </summary>
public class MangalorianEnemy : TurnEnemyBase
{
    [Header("Ataque cuerpo a cuerpo")]
    [SerializeField] private int meleeDamage = 18;
    [SerializeField] private float meleeRange = 2.15f;

    [Header("Ráfaga de alcance completo")]
    [SerializeField] private int burstTotalDamage = 14;
    [SerializeField] private int burstShots = 3;
    [SerializeField] private float burstShotInterval = 0.11f;
    [SerializeField] private float burstRange = 28f;
    [SerializeField] private float burstProjectileSpeed = 19f;

    protected override void Awake()
    {
        displayName = "Mangaloriano";
        maxHealth = 55;
        base.Awake();
    }

    public override IEnumerator ExecuteEnemyTurn(CorbenController player, TurnCombatManager manager)
    {
        if (!IsAlive || player == null || player.IsDead) yield break;

        FaceTarget(player.transform.position);

        float horizDist = Mathf.Abs(player.transform.position.x - transform.position.x);
        bool sameTier = IsOnComparableTier(player);
        bool clearBodyLine = Physics2D.Linecast(BodyCenter, player.BodyCenter, coverMask).collider == null;

        // 1. Ataque cuerpo a cuerpo si está en alcance corto en el mismo nivel y no repite la acción anterior
        bool canMelee = sameTier && horizDist <= meleeRange && clearBodyLine;
        if (canMelee && CanExecuteAction(EnemyActionKind.Melee))
        {
            RecordCompletedAction(EnemyActionKind.Melee);
            if (manager != null) manager.SetStatus($"{displayName}: ¡Golpe potente!");
            Vector3 startPos = transform.position;
            float dir = player.transform.position.x >= startPos.x ? 1f : -1f;
            Vector3 lungePos = startPos + new Vector3(dir * 0.35f, 0f, 0f);

            float t = 0f;
            while (t < 0.11f)
            {
                t += Time.deltaTime;
                transform.position = Vector3.Lerp(startPos, lungePos, Mathf.Clamp01(t / 0.11f));
                yield return null;
            }

            if (IsAlive && !player.IsDead)
            {
                Vector3 hitFxPos = Vector3.Lerp(BodyCenter, player.BodyCenter, 0.55f);
                Phase2Projectile.SpawnSparkBurst(hitFxPos, projectileSprite, new Color(1f, 0.5f, 0.2f, 1f), 8, 4.5f, 0.14f);
                player.RecibirDanio(meleeDamage);
            }

            t = 0f;
            while (t < 0.12f)
            {
                t += Time.deltaTime;
                transform.position = Vector3.Lerp(lungePos, startPos, Mathf.Clamp01(t / 0.12f));
                yield return null;
            }
            transform.position = startPos;
            yield break;
        }

        // 2. Ráfaga completa de 3 disparos = UNA acción (no tres acciones separadas)
        Vector3 initialOrigin = attackPoint != null ? attackPoint.position : BodyCenter;
        float distToPlayer = Vector2.Distance(initialOrigin, player.BodyCenter);
        bool canBurst = distToPlayer > 0.01f && distToPlayer <= burstRange;
        if (canBurst && CanExecuteAction(EnemyActionKind.Burst))
        {
            RecordCompletedAction(EnemyActionKind.Burst);
            if (manager != null) manager.SetStatus($"{displayName}: ¡Fuego en ráfaga!");
            yield return new WaitForSeconds(0.18f);

            int shots = Mathf.Max(1, burstShots);
            int baseDmg = burstTotalDamage / shots;
            int remainder = burstTotalDamage % shots;
            Bounds? arenaBounds = manager != null ? (Bounds?)manager.CurrentArenaBounds : null;

            for (int i = 0; i < shots; i++)
            {
                if (!IsAlive || player.IsDead) yield break;

                FaceTarget(player.transform.position);
                int shotDmg = baseDmg + (i < remainder ? 1 : 0);
                Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;
                Vector2 delta = player.BodyCenter - origin;
                Vector2 aimDir = delta.sqrMagnitude > 0.0001f ? delta.normalized : Vector2.left;

                yield return Phase2Projectile.FireLinearTracer(
                    origin,
                    aimDir,
                    burstProjectileSpeed,
                    burstRange + 4f,
                    shotDmg,
                    coverMask,
                    playerMask,
                    transform,
                    Color.white,
                    0.12f,
                    arenaBounds);

                if (i < shots - 1) yield return new WaitForSeconds(burstShotInterval);
            }
            yield break;
        }

        // 3. Ningún ataque permitido: mantiene/prepara posición visiblemente
        bool blockedByRepeat =
            (canMelee && !CanExecuteAction(EnemyActionKind.Melee)) ||
            (canBurst && !CanExecuteAction(EnemyActionKind.Burst));
        yield return PerformHoldPrepareRoutine(manager, blockedByRepeat);
    }
}
