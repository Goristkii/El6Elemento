using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Proyectil pixel-art por turnos para la Fase 2 (disparos rectos y granada eléctrica en arco).
/// Respeta coberturas sólidas (Ground/cajas) y permite hacer yield hasta su impacto.
/// </summary>
public class Phase2Projectile : MonoBehaviour
{
    public bool IsDone { get; private set; }
    public static Vector3 LastImpactPoint { get; private set; }
    public static string LastImpactColliderName { get; private set; } = string.Empty;
    public static bool LastStoppedAtBoundary { get; private set; }

    private static Material unlitMaterialCache;
    private static Sprite whitePixelSpriteCache;

    public static Material GetUnlitMaterial()
    {
        if (unlitMaterialCache == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh != null)
            {
                unlitMaterialCache = new Material(sh);
                unlitMaterialCache.name = "Phase2Unlit_Runtime";
            }
        }
        return unlitMaterialCache;
    }

    public static Sprite GetWhitePixelSprite()
    {
        if (whitePixelSpriteCache == null)
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            Color32[] pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
            tex.SetPixels32(pixels);
            tex.Apply();
            whitePixelSpriteCache = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
            whitePixelSpriteCache.name = "Phase2WhitePixel_Runtime";
        }
        return whitePixelSpriteCache;
    }

    private static TrailRenderer AttachTracerTrail(GameObject go, Color color, float time, float startWidth, float endWidth)
    {
        TrailRenderer tr = go.AddComponent<TrailRenderer>();
        tr.sharedMaterial = GetUnlitMaterial();
        tr.sortingOrder = 8;
        tr.time = time;
        tr.minVertexDistance = 0.04f;
        tr.startWidth = startWidth;
        tr.endWidth = endWidth;
        tr.numCapVertices = 2;

        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
            new[] { new GradientAlphaKey(color.a, 0f), new GradientAlphaKey(0f, 1f) }
        );
        tr.colorGradient = grad;
        return tr;
    }

    /// <summary>Crea un anillo procedural con LineRenderer (sin depender de sprites).</summary>
    public static void SpawnProceduralRing(Vector3 center, float startRadius, float endRadius, Color color, float duration, int segments = 28)
    {
        GameObject ringGO = new GameObject("Phase2ProceduralRing");
        LineRenderer lr = ringGO.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.sharedMaterial = GetUnlitMaterial();
        lr.sortingOrder = 8;
        lr.startWidth = 0.06f;
        lr.endWidth = 0.06f;
        lr.positionCount = Mathf.Max(8, segments);

        Phase2Projectile helper = ringGO.AddComponent<Phase2Projectile>();
        helper.StartCoroutine(helper.RingExpandRoutine(lr, center, startRadius, endRadius, color, Mathf.Max(0.05f, duration)));
    }

    /// <summary>Dibuja un círculo estático o actualizable mediante un LineRenderer existente.</summary>
    public static void SetCirclePositions(LineRenderer lr, Vector3 center, float radius)
    {
        if (lr == null) return;
        int count = lr.positionCount;
        if (count < 8)
        {
            count = 28;
            lr.positionCount = count;
        }
        lr.loop = true;
        for (int i = 0; i < count; i++)
        {
            float a = (Mathf.PI * 2f * i) / count;
            lr.SetPosition(i, new Vector3(center.x + Mathf.Cos(a) * radius, center.y + Mathf.Sin(a) * radius, 0f));
        }
    }

    /// <summary>Dispara un proyectil tracer blanco/lineal sin sprite de bala y espera hasta impacto o alcance.</summary>
    public static IEnumerator FireLinearTracer(
        Vector3 start,
        Vector2 direction,
        float speed,
        float maxDistance,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Color tracerColor,
        float radius = 0.12f,
        Bounds? arenaBounds = null)
    {
        GameObject go = new GameObject("Phase2TracerShot");
        go.transform.position = start;
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
        go.transform.localScale = new Vector3(0.32f, 0.09f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhitePixelSprite();
        sr.color = tracerColor;
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 8;

        AttachTracerTrail(go, tracerColor, 0.085f, 0.09f, 0.01f);
        SoundEffectsManager.Instance?.PlayNormalShot();

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.LinearRoutine(dir, speed, maxDistance, damage, coverMask, targetMask, shooterRoot, GetWhitePixelSprite(), tracerColor, radius, keepTrailAlive: true, arenaBounds: arenaBounds));

        while (proj != null && !proj.IsDone) yield return null;
    }

    public static IEnumerator FireNavigatedGuidedTracer(
        Vector3 start,
        Vector2 fallbackDir,
        Transform targetTransform,
        Func<Vector3> getTargetPoint,
        Bounds arenaBounds,
        float speed,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterTransform,
        Color tracerColor,
        float radius = 0.12f,
        LayerMask avoidCharacterMask = default)
    {
        GameObject go = new GameObject("Phase2GuidedShot");
        go.transform.position = start;
        Vector2 dir = fallbackDir.sqrMagnitude > 0.0001f ? fallbackDir.normalized : Vector2.right;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
        go.transform.localScale = new Vector3(0.36f, 0.10f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhitePixelSprite();
        sr.color = tracerColor;
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 8;

        AttachTracerTrail(go, tracerColor, 0.14f, 0.10f, 0.01f);
        SoundEffectsManager.Instance?.PlayNormalShot();

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.NavigatedGuidedRoutine(
            start,
            dir,
            targetTransform,
            getTargetPoint,
            arenaBounds,
            speed,
            damage,
            coverMask,
            targetMask,
            shooterTransform,
            tracerColor,
            radius,
            avoidCharacterMask));

        while (proj != null && !proj.IsDone) yield return null;
    }

    public static readonly List<Vector3> LastNavigatedPath = new List<Vector3>();
    public static bool LastNavigatedUsedFallback { get; private set; }
    public static bool LastNavigatedAvoidedCharacters { get; private set; }

    /// <summary>Dispara un proyectil guiado hacia un objetivo vivo, respetando colisión barrida contra cobertura sólida.</summary>
    public static IEnumerator FireGuidedTracer(
        Vector3 start,
        Vector2 initialDir,
        Transform targetTransform,
        Func<Vector3> getTargetPoint,
        float speed,
        float turnRateDegPerSec,
        float maxDistance,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Color tracerColor,
        float radius = 0.12f)
    {
        GameObject go = new GameObject("Phase2GuidedShot");
        go.transform.position = start;
        Vector2 dir = initialDir.sqrMagnitude > 0.0001f ? initialDir.normalized : Vector2.right;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
        go.transform.localScale = new Vector3(0.36f, 0.10f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhitePixelSprite();
        sr.color = tracerColor;
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 8;

        AttachTracerTrail(go, tracerColor, 0.12f, 0.10f, 0.01f);

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.GuidedRoutine(dir, targetTransform, getTargetPoint, speed, turnRateDegPerSec, maxDistance, damage, coverMask, targetMask, shooterRoot, tracerColor, radius));

        while (proj != null && !proj.IsDone) yield return null;
    }

    /// <summary>Dispara un cohete procedural con estela ROJA y explosión en área con retroceso.</summary>
    public static IEnumerator FireRocket(
        Vector3 start,
        Vector2 direction,
        float speed,
        float maxDistance,
        int damage,
        float explosionRadius,
        float knockbackDistance,
        float knockbackSpeed,
        LayerMask coverMask,
        LayerMask targetMask,
        LayerMask knockbackObstacleMask,
        LayerMask knockbackGroundMask,
        Transform shooterRoot)
    {
        GameObject go = new GameObject("Phase2Rocket");
        go.transform.position = start;
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.right;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
        go.transform.localScale = new Vector3(0.42f, 0.18f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetWhitePixelSprite();
        sr.color = new Color(1f, 0.35f, 0.12f, 1f);
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 8;

        AttachTracerTrail(go, new Color(1f, 0.16f, 0.12f, 0.95f), 0.18f, 0.17f, 0.02f);

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.RocketRoutine(dir, speed, maxDistance, damage, explosionRadius, knockbackDistance, knockbackSpeed, coverMask, targetMask, knockbackObstacleMask, knockbackGroundMask, shooterRoot));

        while (proj != null && !proj.IsDone) yield return null;
    }

    /// <summary>Detona un cohete en una posición dada, dañando y desplazando personajes/cobertura destructible dentro del radio.</summary>
    public static IEnumerator DetonateRocketAt(
        Vector3 center,
        int damage,
        float explosionRadius,
        float knockbackDistance,
        float knockbackSpeed,
        LayerMask damageMask,
        LayerMask knockbackObstacleMask,
        LayerMask knockbackGroundMask,
        Transform ignoreRoot = null)
    {
        SoundEffectsManager.Instance?.PlayRocketExplosion();
        SpawnProceduralRing(center, 0.25f, explosionRadius, new Color(1f, 0.32f, 0.15f, 0.95f), 0.28f, 32);
        SpawnSparkBurst(center, GetWhitePixelSprite(), new Color(1f, 0.55f, 0.18f, 1f), 14, 6.5f, 0.13f);

        Collider2D[] cols = Physics2D.OverlapCircleAll(center, explosionRadius, damageMask);
        HashSet<IDanable> damaged = new HashSet<IDanable>();
        List<CorbenController> knockCorbens = new List<CorbenController>();
        List<TurnEnemyBase> knockEnemies = new List<TurnEnemyBase>();

        foreach (Collider2D col in cols)
        {
            if (col == null) continue;
            if (ignoreRoot != null && col.transform.IsChildOf(ignoreRoot)) continue;

            BreakableBox2D box = col.GetComponentInParent<BreakableBox2D>();
            if (box != null && !box.IsBroken)
            {
                box.ApplyExplosionPush(center, explosionRadius, 5.5f);
            }

            IDanable danable = col.GetComponentInParent<IDanable>();
            if (danable != null && damaged.Add(danable))
            {
                danable.RecibirDanio(damage);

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

        // Ejecutar desplazamientos forzados y esperar a que todos terminen de caer/aterrizar
        if (knockEnemies.Count > 0 || knockCorbens.Count > 0)
        {
            int gen = TurnCombatManager.ActiveLevelGeneration;
            GameObject hostGO = new GameObject("RocketKnockbackHost");
            Phase2Projectile host = hostGO.AddComponent<Phase2Projectile>();
            int active = 0;

            foreach (TurnEnemyBase enemy in knockEnemies)
            {
                if (enemy == null || !enemy.IsAlive) continue;
                float dirX = enemy.transform.position.x >= center.x ? 1f : -1f;
                if (Mathf.Abs(enemy.transform.position.x - center.x) < 0.05f) dirX = 1f;
                active++;
                host.StartCoroutine(host.TrackSubRoutine(enemy.ApplyForcedKnockback(dirX, knockbackDistance, knockbackSpeed), () => active--));
            }

            foreach (CorbenController corben in knockCorbens)
            {
                if (corben == null || corben.IsDead) continue;
                float dirX = corben.transform.position.x >= center.x ? 1f : -1f;
                if (Mathf.Abs(corben.transform.position.x - center.x) < 0.05f) dirX = 1f;
                active++;
                host.StartCoroutine(host.TrackSubRoutine(corben.ApplyForcedKnockback(dirX, knockbackDistance, knockbackSpeed), () => active--));
            }

            while (active > 0)
            {
                if (gen != TurnCombatManager.ActiveLevelGeneration)
                {
                    if (hostGO != null) Destroy(hostGO);
                    yield break;
                }
                yield return null;
            }
            if (hostGO != null) Destroy(hostGO);
        }
    }

    /// <summary>Dispara un proyectil horizontal/lineal y espera hasta que impacte en objetivo, cobertura o alcance máximo.</summary>
    public static IEnumerator FireLinear(
        Vector3 start,
        Vector2 direction,
        float speed,
        float maxDistance,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Sprite sprite,
        Color color,
        Vector2 scale,
        float radius = 0.14f)
    {
        GameObject go = new GameObject("Phase2Shot");
        go.transform.position = start;
        go.transform.localScale = new Vector3(scale.x, scale.y, 1f);
        Vector2 dir = direction.sqrMagnitude > 0.0001f ? direction.normalized : Vector2.left;
        go.transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = color;
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 7;

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.LinearRoutine(dir, speed, maxDistance, damage, coverMask, targetMask, shooterRoot, sprite, color, radius));

        while (proj != null && !proj.IsDone) yield return null;
    }

    /// <summary>Lanza una granada eléctrica parabólica validada previamente y espera hasta la detonación.</summary>
    public static IEnumerator FireArc(
        Vector3 start,
        Vector3 target,
        float apexY,
        float flightDuration,
        int damage,
        float splashRadius,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Sprite grenadeSprite,
        Sprite glowSprite,
        Color color,
        Action<Collider2D> onTargetHit = null)
    {
        GameObject go = new GameObject("ShockGrenade");
        go.transform.position = start;
        go.transform.localScale = new Vector3(0.24f, 0.24f, 1f);

        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = grenadeSprite;
        sr.color = color;
        sr.sharedMaterial = GetUnlitMaterial();
        sr.sortingOrder = 7;

        Phase2Projectile proj = go.AddComponent<Phase2Projectile>();
        proj.StartCoroutine(proj.ArcRoutine(start, target, apexY, flightDuration, damage, splashRadius, coverMask, targetMask, shooterRoot, grenadeSprite, glowSprite, color, onTargetHit));

        while (proj != null && !proj.IsDone) yield return null;
    }

    /// <summary>Muestra la trayectoria prevista de la granada y un anillo pulsante en el punto de impacto.</summary>
    public static void SpawnTelegraphArcAndWarning(
        Vector3 start,
        Vector3 target,
        float apexY,
        float duration,
        Color color,
        Sprite ringSprite)
    {
        GameObject lineGO = new GameObject("GrenadeTelegraphArc");
        LineRenderer lr = lineGO.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.sharedMaterial = GetUnlitMaterial();
        lr.sortingOrder = 6;
        lr.startWidth = 0.06f;
        lr.endWidth = 0.06f;
        lr.numCapVertices = 0;

        const int segments = 18;
        lr.positionCount = segments + 1;
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            lr.SetPosition(i, EvalParabola(start, target, apexY, t));
        }

        // Anillo de advertencia en la zona de aterrizaje
        GameObject ringGO = null;
        SpriteRenderer ringSR = null;
        if (ringSprite != null)
        {
            ringGO = new GameObject("GrenadeWarningRing");
            ringGO.transform.position = target;
            ringGO.transform.localScale = new Vector3(1.5f, 1.5f, 1f);
            ringSR = ringGO.AddComponent<SpriteRenderer>();
            ringSR.sprite = ringSprite;
            ringSR.sharedMaterial = GetUnlitMaterial();
            ringSR.sortingOrder = 6;
            ringSR.color = color;
        }

        Phase2Projectile helper = lineGO.AddComponent<Phase2Projectile>();
        helper.StartCoroutine(helper.TelegraphFadeRoutine(lr, ringGO, ringSR, color, Mathf.Max(0.1f, duration)));
    }

    public static Vector3 EvalParabola(Vector3 start, Vector3 end, float apexY, float t)
    {
        float x = Mathf.Lerp(start.x, end.x, t);
        float linearY = Mathf.Lerp(start.y, end.y, t);
        float midBaseY = (start.y + end.y) * 0.5f;
        float arcLift = Mathf.Max(0f, apexY - midBaseY);
        float y = linearY + 4f * arcLift * t * (1f - t);
        return new Vector3(x, y, 0f);
    }

    public static void SpawnSparkBurst(Vector3 pos, Sprite sprite, Color color, int count = 6, float speed = 4f, float size = 0.12f)
    {
        Sprite usedSprite = sprite != null ? sprite : GetWhitePixelSprite();
        Material mat = GetUnlitMaterial();
        for (int i = 0; i < count; i++)
        {
            float angle = (360f / count) * i + UnityEngine.Random.Range(-20f, 20f);
            Vector2 dir = (Quaternion.Euler(0f, 0f, angle) * Vector3.right).normalized;
            GameObject sp = new GameObject("Phase2Spark");
            sp.transform.position = pos;
            sp.transform.localScale = new Vector3(size, size, 1f);
            DashGhost ghost = sp.AddComponent<DashGhost>();
            ghost.Iniciar(usedSprite, color, 0.22f, mat, 0, 8, velocidad: dir * speed, arrastre: 7f, escalaFinalFactor: 0.2f);
        }
    }

    private void FinishProjectile(bool keepTrailAlive, float trailLingerTime = 0.06f)
    {
        IsDone = true;
        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr != null) sr.enabled = false;
        TrailRenderer tr = GetComponent<TrailRenderer>();
        if (tr != null) tr.emitting = false;

        if (keepTrailAlive && trailLingerTime > 0.01f)
        {
            Destroy(gameObject, Mathf.Min(trailLingerTime, 0.06f));
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private bool TryApplySweepCollision(
        RaycastHit2D[] hits,
        Vector2 dir,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Sprite sparkSprite,
        Color targetSparkColor,
        bool keepTrailAlive,
        float trailLingerTime)
    {
        Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || (shooterRoot != null && hit.collider.transform.IsChildOf(shooterRoot))) continue;

            Vector3 hitPos = hit.distance > 0.0001f ? (Vector3)hit.point : transform.position;
            transform.position = hitPos;
            LastImpactPoint = hitPos;
            LastImpactColliderName = hit.collider.name;
            LastStoppedAtBoundary = false;

            ExplosiveBarrel2D barrel = hit.collider.GetComponentInParent<ExplosiveBarrel2D>();
            if (barrel != null && !barrel.HasDetonated)
            {
                barrel.RecibirDanio(damage);
                SpawnSparkBurst(hitPos, sparkSprite, new Color(1f, 0.65f, 0.2f, 0.95f), 7, 4.0f, 0.11f);
                FinishProjectile(keepTrailAlive, trailLingerTime);
                return true;
            }

            int layerBit = 1 << hit.collider.gameObject.layer;
            if ((layerBit & coverMask) != 0)
            {
                IDanable coverDanable = hit.collider.GetComponentInParent<IDanable>();
                if (coverDanable != null) coverDanable.RecibirDanio(damage);
                SpawnSparkBurst(hitPos, sparkSprite, new Color(1f, 0.85f, 0.45f, 0.95f), 6, 3.6f, 0.1f);
                FinishProjectile(keepTrailAlive, trailLingerTime);
                return true;
            }

            if ((layerBit & targetMask) != 0)
            {
                IDanable danable = hit.collider.GetComponentInParent<IDanable>();
                if (danable != null) danable.RecibirDanio(damage);
                SpawnSparkBurst(hitPos, sparkSprite, targetSparkColor, 8, 4.4f, 0.12f);
                FinishProjectile(keepTrailAlive, trailLingerTime);
                return true;
            }
        }
        return false;
    }

    private static bool TryClipStepToBounds(Vector3 from, Vector2 dir, float step, Bounds bounds, out float clippedStep, out Vector3 boundaryPos)
    {
        Vector3 to = from + (Vector3)(dir * step);
        Vector3 min = bounds.min;
        Vector3 max = bounds.max;
        if (to.x >= min.x && to.x <= max.x && to.y >= min.y && to.y <= max.y)
        {
            clippedStep = step;
            boundaryPos = to;
            return false;
        }

        float minT = 1f;
        if (Mathf.Abs(dir.x) > 0.0001f)
        {
            if (to.x < min.x) minT = Mathf.Min(minT, Mathf.Clamp01((min.x - from.x) / (dir.x * step)));
            else if (to.x > max.x) minT = Mathf.Min(minT, Mathf.Clamp01((max.x - from.x) / (dir.x * step)));
        }
        if (Mathf.Abs(dir.y) > 0.0001f)
        {
            if (to.y < min.y) minT = Mathf.Min(minT, Mathf.Clamp01((min.y - from.y) / (dir.y * step)));
            else if (to.y > max.y) minT = Mathf.Min(minT, Mathf.Clamp01((max.y - from.y) / (dir.y * step)));
        }

        clippedStep = step * Mathf.Max(0f, minT);
        boundaryPos = from + (Vector3)(dir * clippedStep);
        boundaryPos.x = Mathf.Clamp(boundaryPos.x, min.x, max.x);
        boundaryPos.y = Mathf.Clamp(boundaryPos.y, min.y, max.y);
        return true;
    }

    private IEnumerator LinearRoutine(
        Vector2 dir,
        float speed,
        float maxDistance,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Sprite sprite,
        Color color,
        float radius,
        bool keepTrailAlive = false,
        Bounds? arenaBounds = null)
    {
        int gen = TurnCombatManager.ActiveLevelGeneration;
        float traveled = 0f;
        LayerMask hitMask = coverMask | targetMask;
        Bounds? clipBounds = arenaBounds.HasValue ? (Bounds?)Phase2Pathfinder2D.GetInnerPlayableBounds(arenaBounds.Value, Mathf.Min(0.06f, radius * 0.5f)) : null;

        while (traveled < maxDistance)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration)
            {
                FinishProjectile(false, 0f);
                yield break;
            }

            float step = Mathf.Min(speed * Time.deltaTime, maxDistance - traveled);
            bool hitBoundary = false;
            Vector3 boundaryPos = transform.position;
            if (clipBounds.HasValue)
            {
                hitBoundary = TryClipStepToBounds(transform.position, dir, step, clipBounds.Value, out step, out boundaryPos);
            }

            if (step > 0.0001f)
            {
                RaycastHit2D[] hits = Physics2D.CircleCastAll(transform.position, radius, dir, step, hitMask);
                if (TryApplySweepCollision(hits, dir, damage, coverMask, targetMask, shooterRoot, sprite, color, keepTrailAlive, 0.05f))
                {
                    yield break;
                }
            }

            if (hitBoundary)
            {
                transform.position = boundaryPos;
                LastStoppedAtBoundary = true;
                LastImpactPoint = boundaryPos;
                LastImpactColliderName = "ArenaBoundary";
                SpawnSparkBurst(boundaryPos, sprite, color, 5, 3.2f, 0.1f);
                FinishProjectile(keepTrailAlive, 0.05f);
                yield break;
            }

            transform.position += (Vector3)(dir * step);
            traveled += step;
            yield return null;
        }

        FinishProjectile(keepTrailAlive, 0.05f);
    }

    private IEnumerator GuidedRoutine(
        Vector2 dir,
        Transform targetTransform,
        Func<Vector3> getTargetPoint,
        float speed,
        float turnRateDegPerSec,
        float maxDistance,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Color color,
        float radius)
    {
        int gen = TurnCombatManager.ActiveLevelGeneration;
        float traveled = 0f;
        LayerMask hitMask = coverMask | targetMask;
        Sprite whiteSprite = GetWhitePixelSprite();

        while (traveled < maxDistance)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration)
            {
                FinishProjectile(false, 0f);
                yield break;
            }

            if (targetTransform != null && targetTransform.gameObject.activeInHierarchy && getTargetPoint != null)
            {
                Vector2 toTarget = (getTargetPoint() - transform.position);
                if (toTarget.sqrMagnitude > 0.001f)
                {
                    float curAngle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
                    float targetAngle = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg;
                    float nextAngle = Mathf.MoveTowardsAngle(curAngle, targetAngle, turnRateDegPerSec * Time.deltaTime);
                    dir = new Vector2(Mathf.Cos(nextAngle * Mathf.Deg2Rad), Mathf.Sin(nextAngle * Mathf.Deg2Rad)).normalized;
                    transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
                }
            }

            float step = Mathf.Min(speed * Time.deltaTime, maxDistance - traveled);
            RaycastHit2D[] hits = Physics2D.CircleCastAll(transform.position, radius, dir, step, hitMask);
            if (TryApplySweepCollision(hits, dir, damage, coverMask, targetMask, shooterRoot, whiteSprite, color, true, 0.05f))
            {
                yield break;
            }

            transform.position += (Vector3)(dir * step);
            traveled += step;
            yield return null;
        }

        FinishProjectile(true, 0.05f);
    }

    private IEnumerator NavigatedGuidedRoutine(
        Vector3 start,
        Vector2 fallbackDir,
        Transform targetTransform,
        Func<Vector3> getTargetPoint,
        Bounds arenaBounds,
        float speed,
        int damage,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterTransform,
        Color color,
        float radius,
        LayerMask avoidCharacterMask)
    {
        int gen = TurnCombatManager.ActiveLevelGeneration;
        Sprite whiteSprite = GetWhitePixelSprite();
        LastStoppedAtBoundary = false;
        Vector3 initialGoal = getTargetPoint != null ? getTargetPoint() : (start + (Vector3)(fallbackDir * 10f));
        List<Vector3> waypoints;
        bool avoidedChars;
        bool hasPath = Phase2Pathfinder2D.TryFindPreferredPath(start, initialGoal, radius, coverMask, avoidCharacterMask, arenaBounds, shooterTransform, targetTransform, out waypoints, out avoidedChars);

        LastNavigatedPath.Clear();
        if (hasPath) LastNavigatedPath.AddRange(waypoints);
        LastNavigatedUsedFallback = !hasPath;
        LastNavigatedAvoidedCharacters = avoidedChars;

        // Si no existe ruta válida (punto encerrado o fuera de límites), disparo recto de fallback hasta el primer muro o límite
        if (!hasPath || waypoints == null || waypoints.Count < 2)
        {
            yield return LinearRoutine(fallbackDir, speed, 45f, damage, coverMask, targetMask, shooterTransform, whiteSprite, color, radius, keepTrailAlive: true, arenaBounds: arenaBounds);
            yield break;
        }

        float plannedLength = 0f;
        for (int i = 1; i < waypoints.Count; i++)
        {
            plannedLength += Vector3.Distance(waypoints[i - 1], waypoints[i]);
        }

        Bounds clipBounds = Phase2Pathfinder2D.GetInnerPlayableBounds(arenaBounds, Mathf.Min(0.06f, radius * 0.5f));
        int wpIndex = 1;
        Vector3 lastPlannedGoal = initialGoal;
        float lastReplanTime = Time.time;
        int replansLeft = 24;
        float elapsed = 0f;
        float maxPathDistance = Mathf.Max(140f, plannedLength * 2.5f + 25f);
        float maxFlightTime = Mathf.Max(12f, (maxPathDistance / Mathf.Max(4f, speed)) + 4f);
        float totalTraveled = 0f;
        LayerMask hitMask = coverMask | targetMask;
        float solidClearance = Mathf.Max(0.06f, radius + 0.04f);
        float charClearance = Mathf.Max(solidClearance, radius + 0.14f);

        while (elapsed < maxFlightTime && totalTraveled < maxPathDistance && wpIndex < waypoints.Count)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration)
            {
                FinishProjectile(false, 0f);
                yield break;
            }

            float dt = Time.deltaTime;
            elapsed += dt;

            // Replanificar de forma acotada si un muro o enemigo desplazado bloquea el siguiente tramo
            if (replansLeft > 0 && Time.time - lastReplanTime >= 0.14f)
            {
                bool targetAlive = targetTransform != null && targetTransform.gameObject.activeInHierarchy;
                Vector3 liveGoal = targetAlive && getTargetPoint != null ? getTargetPoint() : waypoints[waypoints.Count - 1];
                bool goalShifted = targetAlive && Vector3.Distance(liveGoal, lastPlannedGoal) > 0.45f;
                bool segBlocked = !Phase2Pathfinder2D.HasClearSegmentWithAvoidance(
                    transform.position,
                    waypoints[wpIndex],
                    solidClearance,
                    coverMask,
                    charClearance,
                    avoidedChars ? avoidCharacterMask : default,
                    shooterTransform,
                    targetTransform);

                if (goalShifted || segBlocked)
                {
                    lastReplanTime = Time.time;
                    replansLeft--;
                    if (Phase2Pathfinder2D.TryFindPreferredPath(transform.position, liveGoal, radius, coverMask, avoidCharacterMask, arenaBounds, shooterTransform, targetAlive ? targetTransform : null, out List<Vector3> newPath, out bool newAvoided)
                        && newPath.Count >= 2)
                    {
                        waypoints = newPath;
                        avoidedChars = newAvoided;
                        LastNavigatedAvoidedCharacters = avoidedChars;
                        LastNavigatedPath.Clear();
                        LastNavigatedPath.AddRange(newPath);
                        wpIndex = 1;
                        lastPlannedGoal = liveGoal;
                    }
                    else
                    {
                        Vector2 straightDir = (waypoints[wpIndex] - transform.position).normalized;
                        if (straightDir.sqrMagnitude < 0.001f) straightDir = fallbackDir;
                        yield return LinearRoutine(straightDir, speed, 36f, damage, coverMask, targetMask, shooterTransform, whiteSprite, color, radius, keepTrailAlive: true, arenaBounds: arenaBounds);
                        yield break;
                    }
                }
            }

            float stepRemaining = speed * dt;
            while (stepRemaining > 0.0001f && wpIndex < waypoints.Count)
            {
                Vector3 nextWp = waypoints[wpIndex];
                Vector2 toWp = nextWp - transform.position;
                float distToWp = toWp.magnitude;

                if (distToWp <= 0.02f)
                {
                    wpIndex++;
                    continue;
                }

                Vector2 dir = toWp / distToWp;
                transform.rotation = Quaternion.FromToRotation(Vector3.right, dir);
                float subStep = Mathf.Min(stepRemaining, distToWp);
                bool hitBoundary = TryClipStepToBounds(transform.position, dir, subStep, clipBounds, out subStep, out Vector3 boundaryPos);

                if (subStep > 0.0001f)
                {
                    RaycastHit2D[] hits = Physics2D.CircleCastAll(transform.position, radius, dir, subStep, hitMask);
                    if (TryApplySweepCollision(hits, dir, damage, coverMask, targetMask, shooterTransform, whiteSprite, color, true, 0.05f))
                    {
                        yield break;
                    }
                }

                if (hitBoundary)
                {
                    transform.position = boundaryPos;
                    LastStoppedAtBoundary = true;
                    LastImpactPoint = boundaryPos;
                    LastImpactColliderName = "ArenaBoundary";
                    SpawnSparkBurst(boundaryPos, whiteSprite, color, 5, 3.2f, 0.1f);
                    FinishProjectile(true, 0.05f);
                    yield break;
                }

                transform.position += (Vector3)(dir * subStep);
                stepRemaining -= subStep;
                totalTraveled += subStep;

                if (Vector3.Distance(transform.position, nextWp) <= 0.05f)
                {
                    wpIndex++;
                }
            }

            yield return null;
        }

        // Llegó al punto fijo marcado o terminó su recorrido dentro de la arena
        LastImpactPoint = transform.position;
        LastImpactColliderName = string.Empty;
        SpawnSparkBurst(transform.position, whiteSprite, color, 6, 3.4f, 0.1f);
        FinishProjectile(true, 0.05f);
    }

    private IEnumerator RocketRoutine(
        Vector2 dir,
        float speed,
        float maxDistance,
        int damage,
        float explosionRadius,
        float knockbackDistance,
        float knockbackSpeed,
        LayerMask coverMask,
        LayerMask targetMask,
        LayerMask knockbackObstacleMask,
        LayerMask knockbackGroundMask,
        Transform shooterRoot)
    {
        int gen = TurnCombatManager.ActiveLevelGeneration;
        float traveled = 0f;
        LayerMask hitMask = coverMask | targetMask;
        Vector3 impactCenter = transform.position + (Vector3)(dir * maxDistance);
        bool impacted = false;

        while (traveled < maxDistance && !impacted)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration)
            {
                FinishProjectile(false, 0f);
                yield break;
            }

            float step = Mathf.Min(speed * Time.deltaTime, maxDistance - traveled);
            RaycastHit2D[] hits = Physics2D.CircleCastAll(transform.position, 0.16f, dir, step, hitMask);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit2D hit in hits)
            {
                if (hit.collider == null || (shooterRoot != null && hit.collider.transform.IsChildOf(shooterRoot))) continue;
                impactCenter = hit.distance > 0.0001f ? (Vector3)hit.point : transform.position;
                transform.position = impactCenter;
                LastImpactPoint = impactCenter;
                LastImpactColliderName = hit.collider.name;
                LastStoppedAtBoundary = false;
                impacted = true;
                break;
            }

            if (!impacted)
            {
                transform.position += (Vector3)(dir * step);
                traveled += step;
                yield return null;
            }
        }

        if (!impacted) impactCenter = transform.position;

        SpriteRenderer sr = GetComponent<SpriteRenderer>();
        if (sr != null) sr.enabled = false;
        TrailRenderer tr = GetComponent<TrailRenderer>();
        if (tr != null) tr.emitting = false;

        if (gen != TurnCombatManager.ActiveLevelGeneration)
        {
            IsDone = true;
            Destroy(gameObject);
            yield break;
        }

        yield return DetonateRocketAt(
            impactCenter,
            damage,
            explosionRadius,
            knockbackDistance,
            knockbackSpeed,
            hitMask,
            knockbackObstacleMask,
            knockbackGroundMask,
            ignoreRoot: null);

        IsDone = true;
        Destroy(gameObject, 0.06f);
    }

    private IEnumerator TrackSubRoutine(IEnumerator routine, Action onDone)
    {
        if (routine != null) yield return StartCoroutine(routine);
        onDone?.Invoke();
    }

    private IEnumerator RingExpandRoutine(LineRenderer lr, Vector3 center, float startRadius, float endRadius, Color color, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            float r = Mathf.Lerp(startRadius, endRadius, k);
            if (lr != null)
            {
                SetCirclePositions(lr, center, r);
                Color c = new Color(color.r, color.g, color.b, color.a * (1f - k));
                lr.startColor = c;
                lr.endColor = c;
            }
            yield return null;
        }
        Destroy(gameObject);
    }

    private IEnumerator ArcRoutine(
        Vector3 start,
        Vector3 target,
        float apexY,
        float flightDuration,
        int damage,
        float splashRadius,
        LayerMask coverMask,
        LayerMask targetMask,
        Transform shooterRoot,
        Sprite grenadeSprite,
        Sprite glowSprite,
        Color color,
        Action<Collider2D> onTargetHit)
    {
        int gen = TurnCombatManager.ActiveLevelGeneration;
        float dur = Mathf.Max(0.15f, flightDuration);
        float elapsed = 0f;
        Vector3 prevPos = start;

        while (elapsed < dur)
        {
            if (gen != TurnCombatManager.ActiveLevelGeneration)
            {
                IsDone = true;
                Destroy(gameObject);
                yield break;
            }
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / dur);
            Vector3 nextPos = EvalParabola(start, target, apexY, t);

            Vector2 delta = nextPos - prevPos;
            float dist = delta.magnitude;
            if (dist > 0.001f && t > 0.05f)
            {
                RaycastHit2D[] hits = Physics2D.CircleCastAll(prevPos, 0.14f, delta / dist, dist, coverMask | targetMask);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (RaycastHit2D hit in hits)
                {
                    if (hit.collider == null || (shooterRoot != null && hit.collider.transform.IsChildOf(shooterRoot))) continue;
                    // Detona al chocar con un objetivo o con cobertura sólida en el descenso
                    if (((1 << hit.collider.gameObject.layer) & targetMask) != 0 || t > 0.35f)
                    {
                        DetonateShock(hit.point, damage, splashRadius, targetMask, grenadeSprite, glowSprite, color, onTargetHit);
                        IsDone = true;
                        Destroy(gameObject);
                        yield break;
                    }
                }
            }

            transform.position = nextPos;
            transform.Rotate(0f, 0f, -540f * Time.deltaTime);
            prevPos = nextPos;
            yield return null;
        }

        DetonateShock(target, damage, splashRadius, targetMask, grenadeSprite, glowSprite, color, onTargetHit);
        IsDone = true;
        Destroy(gameObject);
    }

    private static void DetonateShock(
        Vector3 center,
        int damage,
        float splashRadius,
        LayerMask targetMask,
        Sprite sparkSprite,
        Sprite glowSprite,
        Color color,
        Action<Collider2D> onTargetHit)
    {
        SpawnSparkBurst(center, sparkSprite, color, 12, 5.5f, 0.14f);

        if (glowSprite != null)
        {
            GameObject flash = new GameObject("ShockWaveFlash");
            flash.transform.position = center;
            flash.transform.localScale = new Vector3(splashRadius * 2f, splashRadius * 2f, 1f);
            DashGhost g = flash.AddComponent<DashGhost>();
            g.Iniciar(glowSprite, new Color(color.r, color.g, color.b, 0.7f), 0.25f, GetUnlitMaterial(), 0, 7, escalaFinalFactor: 1.35f);
        }

        Collider2D[] cols = Physics2D.OverlapCircleAll(center, splashRadius, targetMask);
        HashSet<IDanable> hitTargets = new HashSet<IDanable>();
        foreach (Collider2D col in cols)
        {
            if (col == null) continue;
            BreakableBox2D box = col.GetComponentInParent<BreakableBox2D>();
            if (box != null && !box.IsBroken)
            {
                box.ApplyExplosionPush(center, splashRadius, 5.5f);
            }

            IDanable danable = col.GetComponentInParent<IDanable>();
            if (danable != null && hitTargets.Add(danable))
            {
                danable.RecibirDanio(damage);
                onTargetHit?.Invoke(col);
            }
        }
    }

    private IEnumerator TelegraphFadeRoutine(LineRenderer lr, GameObject ringGO, SpriteRenderer ringSR, Color color, float duration)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            float pulse = 0.55f + 0.45f * Mathf.Sin(t * 18f);

            if (lr != null)
            {
                Color c = new Color(color.r, color.g, color.b, color.a * pulse * (1f - k * 0.4f));
                lr.startColor = c;
                lr.endColor = c;
            }
            if (ringSR != null)
            {
                Color rc = new Color(color.r, color.g, color.b, color.a * pulse);
                ringSR.color = rc;
                float sc = Mathf.Lerp(1.6f, 1.1f, pulse);
                ringGO.transform.localScale = new Vector3(sc, sc, 1f);
            }
            yield return null;
        }

        if (ringGO != null) Destroy(ringGO);
        Destroy(gameObject);
    }
}
