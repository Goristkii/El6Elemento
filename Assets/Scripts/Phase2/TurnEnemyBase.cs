using System.Collections;
using UnityEngine;

/// <summary>
/// Clase base para enemigos ordinarios por turnos en la Fase 2.
/// No caminan ni persiguen voluntariamente en su turno, pero aceptan desplazamiento forzado externo
/// (retroceso cuerpo a cuerpo, explosiones) mediante ForcedDisplacement2D.
/// </summary>
[RequireComponent(typeof(ForcedDisplacement2D))]
public abstract class TurnEnemyBase : MonoBehaviour, IDanable
{
    public enum EnemyActionKind
    {
        None,
        Hold,
        Jump,
        Melee,
        Shot,
        Grenade,
        Burst,
        Marc,
        TelegraphRocket
    }

    [Header("Identidad y Salud")]
    [SerializeField] protected string displayName = "Enemigo";
    [SerializeField] protected int maxHealth = 35;
    [SerializeField] protected int fallDamage = 10;

    [Header("Línea de visión y altura")]
    [Tooltip("Diferencia vertical máxima (pies) para considerar que Corben está en el mismo nivel.")]
    [SerializeField] protected float tierHeightTolerance = 1.1f;
    [SerializeField] protected LayerMask coverMask;
    [SerializeField] protected LayerMask playerMask;
    [SerializeField] protected LayerMask obstacleMask;

    [Header("Referencias visuales")]
    [SerializeField] protected Transform attackPoint;
    [SerializeField] protected SpriteRenderer spriteRenderer;
    [Tooltip("Marca si el sprite original mira hacia la izquierda.")]
    [SerializeField] protected bool spriteFacesLeft = true;
    [SerializeField] protected Phase2OverheadBar overheadBar;
    [SerializeField] protected ForcedDisplacement2D forcedDisplacement;
    [SerializeField] protected Sprite projectileSprite;
    [SerializeField] protected Sprite glowSprite;

    protected int currentHealth;
    private float initialAttackPointLocalX;
    private Vector3 initialLocalPos;
    private Vector3 initialSpriteLocalPos;
    private Vector3 initialSpriteLocalScale = Vector3.one;
    private Color initialSpriteColor = Color.white;
    private bool capturedInitialState;
    private bool notifiedDeath;

    private static Material silhouetteMaterialCache;
    private static readonly Vector2[] OutlineDirections =
    {
        new Vector2(1f, 0f),
        new Vector2(-1f, 0f),
        new Vector2(0f, 1f),
        new Vector2(0f, -1f),
        new Vector2(0.707f, 0.707f),
        new Vector2(-0.707f, 0.707f),
        new Vector2(0.707f, -0.707f),
        new Vector2(-0.707f, -0.707f),
        new Vector2(1f, 0f),
        new Vector2(-1f, 0f),
        new Vector2(0f, 1f),
        new Vector2(0f, -1f)
    };

    private GameObject activeOutlineRoot;
    private SpriteRenderer[] activeOutlineRenderers;
    private bool isActiveTurnHighlighted;

    public bool IsAlive { get; protected set; } = true;
    public int CurrentHealth => currentHealth;
    public int MaxHealth => maxHealth;
    public string DisplayName => displayName;
    public EnemyActionKind LastCompletedAction { get; protected set; } = EnemyActionKind.None;
    public bool IsActiveTurnHighlighted => isActiveTurnHighlighted;

    public float FeetY => forcedDisplacement != null ? forcedDisplacement.GetFeetY() : transform.position.y - 1f;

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

    protected virtual void Awake()
    {
        if (forcedDisplacement == null) forcedDisplacement = GetComponent<ForcedDisplacement2D>();
        if (overheadBar == null) overheadBar = GetComponent<Phase2OverheadBar>();
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (attackPoint != null) initialAttackPointLocalX = Mathf.Abs(attackPoint.localPosition.x);

        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            if (spriteRenderer != null)
            {
                initialSpriteColor = spriteRenderer.color;
                initialSpriteLocalPos = spriteRenderer.transform.localPosition;
                initialSpriteLocalScale = spriteRenderer.transform.localScale;
            }
        }

        LastCompletedAction = EnemyActionKind.None;
        currentHealth = Mathf.Max(1, maxHealth);
        IsAlive = true;
        if (overheadBar != null) overheadBar.SetHealth(currentHealth, maxHealth, showWhenFull: true);
    }

    protected virtual void OnDisable()
    {
        SetActiveTurnHighlight(false);
    }

    protected virtual void LateUpdate()
    {
        if (isActiveTurnHighlighted)
        {
            SyncActiveOutlineVisuals();
        }
    }

    public bool CanExecuteAction(EnemyActionKind action)
    {
        if (action == EnemyActionKind.None || action == EnemyActionKind.Hold || action == EnemyActionKind.Jump)
        {
            return true;
        }
        return LastCompletedAction != action;
    }

    protected void RecordCompletedAction(EnemyActionKind action)
    {
        if (action != EnemyActionKind.None)
        {
            LastCompletedAction = action;
        }
    }

    public void ClearActionHistory()
    {
        LastCompletedAction = EnemyActionKind.None;
    }

    protected IEnumerator PerformHoldPrepareRoutine(TurnCombatManager manager, bool blockedByRepeat)
    {
        RecordCompletedAction(EnemyActionKind.Hold);
        if (manager != null)
        {
            manager.SetStatus(blockedByRepeat
                ? $"{displayName}: Prepara el arma (espera)"
                : $"{displayName}: Mantiene la posición");
        }

        Vector3 baseScale = spriteRenderer != null ? initialSpriteLocalScale : Vector3.one;
        float dur = 0.34f;
        float t = 0f;
        while (t < dur)
        {
            t += Time.deltaTime;
            if (spriteRenderer != null)
            {
                float k = Mathf.Sin(Mathf.Clamp01(t / dur) * Mathf.PI);
                spriteRenderer.transform.localScale = new Vector3(
                    baseScale.x * (1f + 0.05f * k),
                    baseScale.y * (1f - 0.05f * k),
                    baseScale.z);
            }
            yield return null;
        }

        if (spriteRenderer != null)
        {
            spriteRenderer.transform.localScale = baseScale;
        }
    }

    private static Material GetSilhouetteMaterial()
    {
        if (silhouetteMaterialCache == null)
        {
            Shader sh = Shader.Find("Phase2/SpriteSilhouette");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                silhouetteMaterialCache = new Material(sh);
                silhouetteMaterialCache.name = "Phase2ActiveEnemySilhouette_Runtime";
            }
        }
        return silhouetteMaterialCache;
    }

    public void SetActiveTurnHighlight(bool active)
    {
        if (spriteRenderer == null) spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        bool shouldShow = active && IsAlive && gameObject.activeInHierarchy && spriteRenderer != null;
        isActiveTurnHighlighted = shouldShow;

        if (!shouldShow)
        {
            if (activeOutlineRoot != null) activeOutlineRoot.SetActive(false);
            return;
        }

        if (activeOutlineRoot == null)
        {
            activeOutlineRoot = new GameObject("ActiveTurnOutline");
            activeOutlineRoot.transform.SetParent(spriteRenderer.transform, false);
            activeOutlineRenderers = new SpriteRenderer[OutlineDirections.Length];

            Material mat = GetSilhouetteMaterial();
            for (int i = 0; i < OutlineDirections.Length; i++)
            {
                GameObject seg = new GameObject($"Outline_{i}");
                seg.transform.SetParent(activeOutlineRoot.transform, false);
                SpriteRenderer sr = seg.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = mat;
                activeOutlineRenderers[i] = sr;
            }
        }

        activeOutlineRoot.SetActive(true);
        SyncActiveOutlineVisuals();
    }

    private void SyncActiveOutlineVisuals()
    {
        if (activeOutlineRoot == null || activeOutlineRenderers == null || spriteRenderer == null)
        {
            if (activeOutlineRoot != null) activeOutlineRoot.SetActive(false);
            isActiveTurnHighlighted = false;
            return;
        }

        Vector3 lossy = spriteRenderer.transform.lossyScale;
        float invX = 1f / Mathf.Max(0.05f, Mathf.Abs(lossy.x));
        float invY = 1f / Mathf.Max(0.05f, Mathf.Abs(lossy.y));
        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * 7f);

        Color innerCyan = new Color(0.05f, 0.96f, 1f, 0.95f * pulse);
        Color outerTurquoise = new Color(0.18f, 1f, 0.92f, 0.45f * pulse);

        for (int i = 0; i < activeOutlineRenderers.Length; i++)
        {
            SpriteRenderer sr = activeOutlineRenderers[i];
            if (sr == null) continue;
            bool isOuter = i >= 8;
            float worldDist = isOuter ? 0.19f : 0.11f;
            Vector2 dir = OutlineDirections[i];
            sr.transform.localPosition = new Vector3(dir.x * worldDist * invX, dir.y * worldDist * invY, 0f);
            sr.sprite = spriteRenderer.sprite;
            sr.flipX = spriteRenderer.flipX;
            sr.flipY = spriteRenderer.flipY;
            sr.sortingLayerID = spriteRenderer.sortingLayerID;
            sr.sortingOrder = spriteRenderer.sortingOrder - (isOuter ? 2 : 1);
            sr.color = isOuter ? outerTurquoise : innerCyan;
        }
    }

    protected virtual void Start()
    {
        // Alinea suavemente con el suelo por si fue colocado unos píxeles sobre la plataforma
        if (forcedDisplacement != null) forcedDisplacement.SnapToGround(coverMask, 0.5f);
    }

    public virtual void ResetEnemyForLevel()
    {
        StopAllCoroutines();
        SetActiveTurnHighlight(false);
        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            if (spriteRenderer != null)
            {
                initialSpriteColor = spriteRenderer.color;
                initialSpriteLocalPos = spriteRenderer.transform.localPosition;
                initialSpriteLocalScale = spriteRenderer.transform.localScale;
            }
        }

        LastCompletedAction = EnemyActionKind.None;
        transform.localPosition = initialLocalPos;
        gameObject.SetActive(true);
        foreach (Collider2D col in GetComponents<Collider2D>()) col.enabled = true;

        if (spriteRenderer != null)
        {
            spriteRenderer.color = initialSpriteColor;
            spriteRenderer.transform.localPosition = initialSpriteLocalPos;
            spriteRenderer.transform.localScale = initialSpriteLocalScale;
        }

        currentHealth = Mathf.Max(1, maxHealth);
        IsAlive = true;
        notifiedDeath = false;

        Physics2D.SyncTransforms();
        if (forcedDisplacement != null) forcedDisplacement.SnapToGround(coverMask, 0.6f);
        Physics2D.SyncTransforms();

        if (overheadBar != null) overheadBar.SetHealth(currentHealth, maxHealth, showWhenFull: true);
    }

    /// <summary>Gira el sprite y el punto de disparo hacia la posición objetivo.</summary>
    public void FaceTarget(Vector3 targetPos)
    {
        bool targetOnRight = targetPos.x >= transform.position.x;
        if (spriteRenderer != null)
        {
            spriteRenderer.flipX = spriteFacesLeft ? targetOnRight : !targetOnRight;
        }
        if (attackPoint != null)
        {
            Vector3 lp = attackPoint.localPosition;
            lp.x = targetOnRight ? initialAttackPointLocalX : -initialAttackPointLocalX;
            attackPoint.localPosition = lp;
        }
    }

    public bool IsOnComparableTier(CorbenController player)
    {
        if (player == null) return false;
        return Mathf.Abs(player.FeetY - FeetY) <= tierHeightTolerance;
    }

    /// <summary>Comprueba línea de fuego a cualquier ángulo (360°), validando distancia y primer impacto contra cobertura y jugador.</summary>
    public bool HasClearRangedLineOfFire(CorbenController player, float maxRange, float shotRadius, out Vector2 aimDir)
    {
        aimDir = Vector2.left;
        if (player == null || player.IsDead) return false;

        Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;
        Vector2 delta = player.BodyCenter - origin;
        float dist = delta.magnitude;
        if (dist <= 0.01f || dist > maxRange) return false;

        aimDir = delta / dist;
        RaycastHit2D[] hits = Physics2D.CircleCastAll(origin, shotRadius, aimDir, dist + 0.6f, coverMask | playerMask);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (((1 << hit.collider.gameObject.layer) & coverMask) != 0) return false;
            if (hit.collider.transform.IsChildOf(player.transform) || ((1 << hit.collider.gameObject.layer) & playerMask) != 0) return true;
        }
        return false;
    }

    /// <summary>Comprueba alcance horizontal, mismo nivel de altura y línea de fuego despejada contra coverMask.</summary>
    public bool HasClearHorizontalLineOfFire(CorbenController player, float maxRange)
    {
        if (player == null || player.IsDead) return false;
        if (!IsOnComparableTier(player)) return false;

        Vector3 origin = attackPoint != null ? attackPoint.position : BodyCenter;
        Vector3 aimPos = new Vector3(player.BodyCenter.x, origin.y, 0f);
        float horizDist = Mathf.Abs(player.transform.position.x - transform.position.x);
        if (horizDist > maxRange) return false;

        // Comprueba que no haya plataformas o cajas bloqueando la línea horizontal
        RaycastHit2D wallHit = Physics2D.Linecast(origin, aimPos, coverMask);
        return wallHit.collider == null;
    }

    public virtual void RecibirDanio(int cantidad)
    {
        if (!IsAlive || cantidad <= 0) return;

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

    /// <summary>Empuja al enemigo externamente (cuerpo a cuerpo, explosiones) respetando colisiones y caídas.</summary>
    public IEnumerator ApplyForcedKnockback(float dirX, float distance, float speed)
    {
        if (!IsAlive || forcedDisplacement == null) yield break;

        yield return forcedDisplacement.ApplyKnockback(
            dirX,
            distance,
            speed,
            obstacleMask,
            coverMask,
            onLandedFromFall: _ =>
            {
                if (IsAlive)
                {
                    Phase2Projectile.SpawnSparkBurst(new Vector3(transform.position.x, FeetY, 0f), projectileSprite, new Color(1f, 0.7f, 0.3f, 0.95f), 8, 3.5f, 0.12f);
                    RecibirDanio(fallDamage);
                }
            },
            onFellIntoPit: () =>
            {
                if (IsAlive)
                {
                    currentHealth = 0;
                    Die();
                }
            });
    }

    protected virtual void Die()
    {
        if (!IsAlive) return;
        IsAlive = false;
        SetActiveTurnHighlight(false);

        if (overheadBar != null) overheadBar.SetHealth(0, maxHealth, showWhenFull: false);
        foreach (Collider2D col in GetComponents<Collider2D>()) col.enabled = false;

        if (!notifiedDeath)
        {
            notifiedDeath = true;
            if (TurnCombatManager.Instance != null) TurnCombatManager.Instance.UnregisterEnemy(this);
        }

        StartCoroutine(DeathSequenceRoutine());
    }

    private IEnumerator HitFlashRoutine()
    {
        if (spriteRenderer == null) yield break;
        Color orig = spriteRenderer.color;
        Vector3 origLocalPos = spriteRenderer.transform.localPosition;

        spriteRenderer.color = new Color(1f, 0.45f, 0.45f, 1f);
        spriteRenderer.transform.localPosition = origLocalPos + new Vector3(0.08f, 0f, 0f);
        yield return new WaitForSeconds(0.08f);
        spriteRenderer.transform.localPosition = origLocalPos - new Vector3(0.06f, 0f, 0f);
        yield return new WaitForSeconds(0.07f);

        if (spriteRenderer != null)
        {
            spriteRenderer.color = orig;
            spriteRenderer.transform.localPosition = origLocalPos;
        }
    }

    private IEnumerator DeathSequenceRoutine()
    {
        Phase2Projectile.SpawnSparkBurst(BodyCenter, projectileSprite, new Color(1f, 0.45f, 0.25f, 1f), 10, 4.5f, 0.15f);

        float t = 0f;
        float dur = 0.35f;
        Color startColor = spriteRenderer != null ? spriteRenderer.color : Color.white;
        while (t < dur)
        {
            t += Time.deltaTime;
            if (spriteRenderer != null)
            {
                Color c = startColor;
                c.a = 1f - Mathf.Clamp01(t / dur);
                spriteRenderer.color = c;
            }
            yield return null;
        }
        if (spriteRenderer != null)
        {
            Color c = startColor;
            c.a = 0f;
            spriteRenderer.color = c;
        }
        gameObject.SetActive(false);
    }

    /// <summary>Ejecuta como máximo UN ataque durante el turno de este enemigo.</summary>
    public abstract IEnumerator ExecuteEnemyTurn(CorbenController player, TurnCombatManager manager);
}
