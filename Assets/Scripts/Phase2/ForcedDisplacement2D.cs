using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Desplazamiento forzado reutilizable para personajes con Rigidbody2D Kinematic (retroceso cuerpo a cuerpo,
/// futuras explosiones/cohetes, etc.). Respeta colisiones sólidas y aplica caída con daño si supera un borde.
/// </summary>
public class ForcedDisplacement2D : MonoBehaviour
{
    [Header("Física de caída forzada")]
    [SerializeField] private float fallGravity = 28f;
    [SerializeField] private float fallDamageMinHeight = 1.5f;
    [SerializeField] private float pitDeathY = -8f;
    [SerializeField] private float skinWidth = 0.04f;

    private Collider2D bodyCollider;

    private void Awake()
    {
        bodyCollider = GetComponent<Collider2D>();
    }

    public void GetBodyBox(out Vector2 center, out Vector2 size)
    {
        if (bodyCollider == null) bodyCollider = GetComponent<Collider2D>();
        if (bodyCollider != null)
        {
            Bounds b = bodyCollider.bounds;
            if (b.size.sqrMagnitude > 0.001f)
            {
                center = b.center;
                size = new Vector2(Mathf.Max(0.2f, b.size.x), Mathf.Max(0.2f, b.size.y));
                return;
            }
        }
        center = transform.position;
        size = new Vector2(1.0f, 1.8f);
    }

    public float GetFeetY()
    {
        GetBodyBox(out Vector2 center, out Vector2 size);
        return center.y - size.y * 0.5f;
    }

    /// <summary>Coloca suavemente los pies del personaje sobre el suelo sólido inmediatamente debajo.</summary>
    public void SnapToGround(LayerMask groundMask, float maxDist = 0.6f)
    {
        GetBodyBox(out Vector2 center, out Vector2 size);
        Vector2 castSize = new Vector2(size.x * 0.65f, 0.1f);
        float topOffset = 0.35f;
        Vector2 origin = new Vector2(center.x, GetFeetY() + topOffset);
        RaycastHit2D[] hits = Physics2D.BoxCastAll(origin, castSize, 0f, Vector2.down, maxDist + topOffset, groundMask);

        float bestDist = float.MaxValue;
        float bestY = 0f;
        bool found = false;
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.normal.y < 0.65f) continue;
            if (hit.distance < bestDist)
            {
                bestDist = hit.distance;
                bestY = hit.point.y;
                found = true;
            }
        }

        if (found)
        {
            float deltaY = bestY - GetFeetY();
            transform.position += new Vector3(0f, deltaY, 0f);
            Physics2D.SyncTransforms();
        }
    }

    /// <summary>
    /// Empuja al personaje horizontalmente y, si sale de una plataforma, lo hace caer hasta suelo firme o vacío.
    /// </summary>
    public IEnumerator ApplyKnockback(
        float directionX,
        float distance,
        float speed,
        LayerMask obstacleMask,
        LayerMask groundMask,
        Action<float> onLandedFromFall = null,
        Action onFellIntoPit = null)
    {
        float dir = directionX >= 0f ? 1f : -1f;
        float remaining = Mathf.Max(0f, distance);
        float moveSpeed = Mathf.Max(1f, speed);

        // 1. Fase de empuje horizontal respetando paredes, cajas y otros personajes
        while (remaining > 0.001f)
        {
            float step = Mathf.Min(remaining, moveSpeed * Time.deltaTime);
            if (!TryMoveHorizontal(dir, step, obstacleMask, out float moved))
            {
                break;
            }
            remaining -= moved;
            if (moved < step * 0.99f) break;
            yield return null;
        }

        // Si el centro del personaje quedó ligeramente fuera del borde pero la esquina del collider roza,
        // damos un pequeño avance si está despejado para que no se quede enganchado en la arista.
        if (!HasGroundDirectlyUnder(groundMask, 0.18f))
        {
            TryMoveHorizontal(dir, 0.25f, obstacleMask, out _);
        }

        // 2. Fase de caída por gravedad si quedó en el aire tras el empuje
        if (!HasGroundDirectlyUnder(groundMask, 0.12f))
        {
            yield return FallToGround(obstacleMask, groundMask, onLandedFromFall, onFellIntoPit, dir);
        }
    }

    /// <summary>
    /// Simula una caída vertical por gravedad hasta aterrizar en suelo sólido o caer al vacío.
    /// Reutilizada por saltos en espacio libre y por retrocesos forzados.
    /// </summary>
    public IEnumerator FallToGround(
        LayerMask obstacleMask,
        LayerMask groundMask,
        Action<float> onLandedFromFall = null,
        Action onFellIntoPit = null,
        float preferredResolveDir = 1f)
    {
        float startFeetY = GetFeetY();
        float verticalVel = 0f;
        float elapsed = 0f;

        while (elapsed < 4.5f)
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            verticalVel += fallGravity * dt;
            float fallStep = verticalVel * dt;

            GetBodyBox(out Vector2 center, out Vector2 size);
            Vector2 footCastSize = new Vector2(size.x * 0.6f, size.y * 0.85f);
            RaycastHit2D[] hits = Physics2D.BoxCastAll(center, footCastSize, 0f, Vector2.down, fallStep + skinWidth, groundMask);

            float bestGroundDist = float.MaxValue;
            bool landed = false;
            foreach (RaycastHit2D hit in hits)
            {
                if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
                if (hit.normal.y < 0.65f) continue;
                if (hit.distance < bestGroundDist)
                {
                    bestGroundDist = hit.distance;
                    landed = true;
                }
            }

            if (landed)
            {
                float snapMove = Mathf.Max(0f, bestGroundDist - skinWidth * 0.5f);
                transform.position += Vector3.down * snapMove;
                Physics2D.SyncTransforms();

                // Evita solaparse con otro personaje si aterriza justo encima
                ResolveLandingCharacterOverlap(preferredResolveDir, obstacleMask, groundMask);

                float fallHeight = startFeetY - GetFeetY();
                if (fallHeight >= fallDamageMinHeight)
                {
                    onLandedFromFall?.Invoke(fallHeight);
                }
                yield break;
            }

            transform.position += Vector3.down * fallStep;
            Physics2D.SyncTransforms();

            if (transform.position.y < pitDeathY)
            {
                onFellIntoPit?.Invoke();
                yield break;
            }

            yield return null;
        }

        onFellIntoPit?.Invoke();
    }

    private bool TryMoveHorizontal(float dir, float step, LayerMask obstacleMask, out float moved)
    {
        GetBodyBox(out Vector2 center, out Vector2 size);
        // Levantamos ligeramente la caja para no engancharnos con el suelo sobre el que caminamos
        Vector2 castCenter = center + new Vector2(0f, 0.08f);
        Vector2 castSize = new Vector2(size.x * 0.88f, size.y * 0.78f);

        RaycastHit2D[] hits = Physics2D.BoxCastAll(castCenter, castSize, 0f, Vector2.right * dir, step + skinWidth, obstacleMask);
        float minHitDist = step;
        bool blocked = false;

        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            // Ignora superficies puramente horizontales (suelo) si no bloquean lateralmente
            if (Mathf.Abs(hit.normal.x) < 0.25f && hit.normal.y > 0.65f) continue;
            if (hit.normal.x * dir > 0.1f) continue;

            float allowed = Mathf.Max(0f, hit.distance - skinWidth);
            if (allowed < minHitDist)
            {
                minHitDist = allowed;
                blocked = true;
            }
        }

        if (minHitDist > 0.0001f)
        {
            transform.position += new Vector3(dir * minHitDist, 0f, 0f);
            Physics2D.SyncTransforms();
        }

        moved = minHitDist;
        return !blocked || minHitDist > 0.001f;
    }

    public bool HasGroundDirectlyUnder(LayerMask groundMask, float checkDist = 0.14f)
    {
        GetBodyBox(out Vector2 center, out Vector2 size);
        Vector2 castSize = new Vector2(size.x * 0.52f, 0.12f);
        float topOffset = 0.28f;
        Vector2 origin = new Vector2(center.x, GetFeetY() + topOffset);
        RaycastHit2D[] hits = Physics2D.BoxCastAll(origin, castSize, 0f, Vector2.down, checkDist + topOffset, groundMask);

        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.normal.y >= 0.65f) return true;
        }
        return false;
    }

    private void ResolveLandingCharacterOverlap(float preferredDir, LayerMask obstacleMask, LayerMask groundMask)
    {
        GetBodyBox(out Vector2 center, out Vector2 size);
        Collider2D[] overlaps = Physics2D.OverlapBoxAll(center, size * 0.85f, 0f, obstacleMask);
        foreach (Collider2D col in overlaps)
        {
            if (col == null || col.transform.IsChildOf(transform)) continue;
            if (((1 << col.gameObject.layer) & groundMask) != 0) continue;

            // Otro personaje ocupa exactamente el punto de aterrizaje: desplázate un paso lateral si hay suelo
            float nudge = (size.x + 0.15f) * preferredDir;
            if (TryMoveHorizontal(preferredDir, Mathf.Abs(nudge), obstacleMask, out _))
            {
                SnapToGround(groundMask, 0.35f);
            }
            break;
        }
    }
}
