using System.Collections;
using UnityEngine;

/// <summary>
/// Caja destructible (Box) con física 2D dinámica para la Fase 2:
/// cae sobre plataformas sin atravesarlas, bloquea balas, saltos y pathfinding mientras sigue intacta,
/// y se destruye al llegar a 0 HP liberando el paso y restaurándose al reiniciar nivel.
/// </summary>
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D))]
public class BreakableBox2D : MonoBehaviour, IDanable, IPhase2LevelResettable
{
    [Header("Caja destructible")]
    [SerializeField] private int maxHealth = 30;
    [SerializeField] private float pitDespawnY = -9f;

    private Rigidbody2D rb;
    private BoxCollider2D boxCol;
    private SpriteRenderer spriteRenderer;

    private int currentHealth;
    private Vector3 initialLocalPos;
    private Quaternion initialLocalRot;
    private Color initialColor = Color.white;
    private bool capturedInitialState;

    public bool IsBroken { get; private set; }
    public int CurrentHealth => currentHealth;
    public int MaxHealth => maxHealth;
    public Vector3 Center => boxCol != null ? boxCol.bounds.center : transform.position;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        boxCol = GetComponent<BoxCollider2D>();
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            initialLocalRot = transform.localRotation;
            if (spriteRenderer != null) initialColor = spriteRenderer.color;
        }

        currentHealth = Mathf.Max(1, maxHealth);
        IsBroken = false;
    }

    private void Update()
    {
        if (!IsBroken && transform.position.y < pitDespawnY)
        {
            BreakBox();
        }
    }

    public void RecibirDanio(int cantidad)
    {
        if (IsBroken || cantidad <= 0) return;

        currentHealth = Mathf.Max(0, currentHealth - cantidad);
        if (currentHealth <= 0)
        {
            BreakBox();
        }
        else
        {
            StartCoroutine(HitFlashRoutine());
        }
    }

    public void ApplyExplosionPush(Vector3 blastCenter, float radius, float impulseStrength)
    {
        if (IsBroken || rb == null || !rb.simulated) return;

        Vector2 dir = (Vector2)(Center - blastCenter);
        float dist = dir.magnitude;
        float factor = radius > 0.01f ? Mathf.Clamp01(1f - (dist / radius) * 0.65f) : 1f;
        Vector2 pushDir = dist > 0.05f ? (dir / dist) : Vector2.right;
        pushDir.y = Mathf.Max(0.25f, pushDir.y + 0.35f);
        rb.AddForce(pushDir.normalized * (impulseStrength * factor), ForceMode2D.Impulse);
    }

    private void BreakBox()
    {
        if (IsBroken) return;
        IsBroken = true;
        StopAllCoroutines();

        Phase2Projectile.SpawnSparkBurst(
            Center,
            Phase2Projectile.GetWhitePixelSprite(),
            new Color(0.85f, 0.62f, 0.32f, 1f),
            10,
            5.2f,
            0.14f);

        if (boxCol != null) boxCol.enabled = false;
        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
            rb.simulated = false;
        }
        if (spriteRenderer != null) spriteRenderer.enabled = false;
    }

    private IEnumerator HitFlashRoutine()
    {
        if (spriteRenderer == null) yield break;
        spriteRenderer.color = new Color(1f, 0.55f, 0.4f, 1f);
        yield return new WaitForSeconds(0.12f);
        if (spriteRenderer != null && !IsBroken) spriteRenderer.color = initialColor;
    }

    public void ResetForLevel()
    {
        StopAllCoroutines();
        if (!capturedInitialState)
        {
            capturedInitialState = true;
            initialLocalPos = transform.localPosition;
            initialLocalRot = transform.localRotation;
            if (spriteRenderer != null) initialColor = spriteRenderer.color;
        }

        IsBroken = false;
        currentHealth = Mathf.Max(1, maxHealth);
        transform.localPosition = initialLocalPos;
        transform.localRotation = initialLocalRot;

        if (boxCol != null) boxCol.enabled = true;
        if (rb != null)
        {
            rb.simulated = true;
            rb.linearVelocity = Vector2.zero;
            rb.angularVelocity = 0f;
        }
        if (spriteRenderer != null)
        {
            spriteRenderer.enabled = true;
            spriteRenderer.color = initialColor;
        }
        Physics2D.SyncTransforms();
    }
}
