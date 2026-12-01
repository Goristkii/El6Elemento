using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Barril explosivo (Fuel) para la Fase 2:
/// - Detona UNA vez al recibir daño (balas, cohetes, cuerpo a cuerpo u otra explosión en cadena).
/// - Inflige daño en área (35 por defecto, letal para PoliceOfficer 35 HP) respetando muros sólidos.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class ExplosiveBarrel2D : MonoBehaviour, IDanable, IPhase2LevelResettable
{
    public static int ActiveExplosionCount { get; private set; }

    public static void CancelAllActiveExplosions()
    {
        ActiveExplosionCount = 0;
        FuelExplosionVFX.DestroyAllActive();
    }

    [Header("Explosión de Barril (Fuel)")]
    [SerializeField] private int explosionDamage = 35;
    [SerializeField] private float explosionRadius = 3.0f;
    [SerializeField] private float knockbackDistance = 2.0f;
    [SerializeField] private float knockbackSpeed = 10.5f;
    [SerializeField] private float boxPushImpulse = 6.5f;
    [SerializeField] private float chainReactionDelay = 0.08f;
    [SerializeField] private bool checkWallOcclusion = true;
    [SerializeField] private LayerMask solidWallMask;
    [SerializeField] private LayerMask damageMask;

    [Header("Animación de Explosión (Explosion_v2)")]
    [SerializeField] private Sprite[] explosionFrames;
    [SerializeField] private float explosionFps = 15f;
    [SerializeField] private float explosionVisualScale = 2.2f;
    [SerializeField] private int explosionSortingOrder = 9;

    private BoxCollider2D barrelCol;
    private SpriteRenderer spriteRenderer;
    private Vector3 initialLocalPos;
    private Color initialColor = Color.white;
    private bool capturedInitialState;
    private bool hasDetonated;

    public bool HasDetonated => hasDetonated;
    public int ExplosionDamage => explosionDamage;
    public float ExplosionRadius => explosionRadius;
    public Vector3 Center => barrelCol != null ? barrelCol.bounds.center : transform.position;

    private void Awake()
    {
        barrelCol = GetComponent<BoxCollider2D>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            if (spriteRenderer != null) initialColor = spriteRenderer.color;
        }
        if (solidWallMask.value == 0) solidWallMask = LayerMask.GetMask("Ground");
        if (damageMask.value == 0) damageMask = LayerMask.GetMask("Ground", "Player", "Enemy");
    }

    public void RecibirDanio(int cantidad)
    {
        if (hasDetonated || cantidad <= 0) return;
        Detonate(0f);
    }

    public void TriggerChainDetonation(float delay)
    {
        if (hasDetonated) return;
        Detonate(delay);
    }

    private void Detonate(float delay)
    {
        if (hasDetonated) return;
        hasDetonated = true;

        int gen = TurnCombatManager.ActiveLevelGeneration;
        MonoBehaviour host = TurnCombatManager.Instance != null ? (MonoBehaviour)TurnCombatManager.Instance : this;
        ActiveExplosionCount++;
        host.StartCoroutine(DetonateRoutine(delay, gen));
    }

    private IEnumerator DetonateRoutine(float delay, int gen)
    {
        if (delay > 0.001f) yield return new WaitForSeconds(delay);
        if (gen != TurnCombatManager.ActiveLevelGeneration) yield break;

        Vector3 center = Center;
        if (barrelCol != null) barrelCol.enabled = false;
        if (spriteRenderer != null) spriteRenderer.enabled = false;

        SoundEffectsManager.Instance?.PlayFuelExplosion();
        FuelExplosionVFX.Spawn(center, explosionFrames, explosionFps, explosionVisualScale, explosionSortingOrder);
        Phase2Projectile.SpawnSparkBurst(center, Phase2Projectile.GetWhitePixelSprite(), new Color(1f, 0.58f, 0.18f, 1f), 8, 5.5f, 0.12f);

        Collider2D[] hits = Physics2D.OverlapCircleAll(center, explosionRadius, damageMask);
        HashSet<IDanable> damaged = new HashSet<IDanable>();
        List<TurnEnemyBase> knockEnemies = new List<TurnEnemyBase>();
        List<CorbenController> knockCorbens = new List<CorbenController>();

        foreach (Collider2D col in hits)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration) yield break;
            if (col == null || col.transform.IsChildOf(transform)) continue;

            Vector3 targetPt = col.bounds.center;
            if (checkWallOcclusion && IsBlockedBySolidWall(center, targetPt, col)) continue;

            ExplosiveBarrel2D otherBarrel = col.GetComponentInParent<ExplosiveBarrel2D>();
            if (otherBarrel != null && otherBarrel != this)
            {
                otherBarrel.TriggerChainDetonation(chainReactionDelay);
                continue;
            }

            BreakableBox2D box = col.GetComponentInParent<BreakableBox2D>();
            if (box != null && !box.IsBroken && damaged.Add(box))
            {
                box.ApplyExplosionPush(center, explosionRadius, boxPushImpulse);
                box.RecibirDanio(explosionDamage);
                continue;
            }

            IDanable danable = col.GetComponentInParent<IDanable>();
            if (danable != null && damaged.Add(danable))
            {
                danable.RecibirDanio(explosionDamage);

                TurnEnemyBase enemy = col.GetComponentInParent<TurnEnemyBase>();
                if (enemy != null && enemy.IsAlive)
                {
                    knockEnemies.Add(enemy);
                }
                else
                {
                    CorbenController corben = col.GetComponentInParent<CorbenController>();
                    if (corben != null && !corben.IsDead)
                    {
                        knockCorbens.Add(corben);
                    }
                }
            }
        }

        if (gen != TurnCombatManager.ActiveLevelGeneration) yield break;

        // Ejecutar todos los retrocesos y esperar a que terminen
        int activeKnockbacks = 0;
        MonoBehaviour host = TurnCombatManager.Instance != null ? (MonoBehaviour)TurnCombatManager.Instance : this;

        foreach (TurnEnemyBase enemy in knockEnemies)
        {
            if (enemy == null || !enemy.IsAlive) continue;
            float dirX = enemy.transform.position.x >= center.x ? 1f : -1f;
            if (Mathf.Abs(enemy.transform.position.x - center.x) < 0.05f) dirX = 1f;
            activeKnockbacks++;
            host.StartCoroutine(RunTracked(enemy.ApplyForcedKnockback(dirX, knockbackDistance, knockbackSpeed), () => activeKnockbacks--));
        }

        foreach (CorbenController corben in knockCorbens)
        {
            if (corben == null || corben.IsDead) continue;
            float dirX = corben.transform.position.x >= center.x ? 1f : -1f;
            if (Mathf.Abs(corben.transform.position.x - center.x) < 0.05f) dirX = 1f;
            activeKnockbacks++;
            host.StartCoroutine(RunTracked(corben.ApplyForcedKnockback(dirX, knockbackDistance, knockbackSpeed), () => activeKnockbacks--));
        }

        while (activeKnockbacks > 0)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration) yield break;
            yield return null;
        }
        if (gen == TurnCombatManager.ActiveLevelGeneration)
        {
            ActiveExplosionCount = Mathf.Max(0, ActiveExplosionCount - 1);
        }
    }

    private bool IsBlockedBySolidWall(Vector3 center, Vector3 targetPt, Collider2D targetCol)
    {
        RaycastHit2D[] wallHits = Physics2D.LinecastAll(center, targetPt, solidWallMask);
        foreach (RaycastHit2D hit in wallHits)
        {
            if (hit.collider == null) continue;
            if (hit.collider == targetCol) continue;
            if (hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.transform.IsChildOf(targetCol.transform)) continue;
            // Si hay otro barril o caja o tilemap sólido delante del objetivo, bloquea la onda
            return true;
        }
        return false;
    }

    private static IEnumerator RunTracked(IEnumerator routine, System.Action onDone)
    {
        if (routine != null) yield return routine;
        onDone?.Invoke();
    }

    public void ResetForLevel()
    {
        StopAllCoroutines();
        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            if (spriteRenderer != null) initialColor = spriteRenderer.color;
        }

        hasDetonated = false;
        transform.localPosition = initialLocalPos;

        if (barrelCol != null) barrelCol.enabled = true;
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
            spriteRenderer.color = initialColor;
        }
        Physics2D.SyncTransforms();
    }
}
