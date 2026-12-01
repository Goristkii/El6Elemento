using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Escalera interactiva (Stairs) para la Fase 2:
/// - Al hacer clic cuando Corben está cerca de la entrada inferior y la salida superior está despejada,
///   gasta 1 PA y lo desplaza de forma segura hacia la plataforma superior sin pasar por muros.
/// - Clicar fuera de rango, con salida bloqueada, con PA insuficientes o en turno enemigo gasta 0 PA.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class ClimbableLadder2D : MonoBehaviour, IPhase2LevelResettable
{
    public static readonly List<ClimbableLadder2D> ActiveLadders = new List<ClimbableLadder2D>();

    [Header("Escalera (Stairs)")]
    [SerializeField] private float climbAPCost = 1.0f;
    [SerializeField] private float entranceDistance = 1.9f;
    [SerializeField] private float entranceHeightTolerance = 1.15f;
    [SerializeField] private Vector3 lowerEntranceLocalOffset = new Vector3(0f, -3.83f, 0f);
    [SerializeField] private Vector3 upperExitLocalOffset = new Vector3(2.25f, 2.60f, 0f);
    [SerializeField] private float exitSearchStep = 0.25f;
    [SerializeField] private float maxExitSearchDistance = 2.4f;
    [SerializeField] private float platformTopSearchHeight = 2.0f;

    private BoxCollider2D ladderCol;
    private SpriteRenderer spriteRenderer;
    private Color origColor = Color.white;
    private LineRenderer highlightBox;
    private GameObject labelRoot;
    private TextMeshPro labelText;

    public float ClimbAPCost => climbAPCost;
    public Vector3 LowerEntranceWorld => transform.TransformPoint(lowerEntranceLocalOffset);
    public Vector3 UpperExitWorld => transform.TransformPoint(upperExitLocalOffset);
    public Vector3 LastResolvedExitFeet { get; private set; }
    public string LastBlockReason { get; private set; } = string.Empty;

    private void Awake()
    {
        ladderCol = GetComponent<BoxCollider2D>();
        if (ladderCol != null) ladderCol.isTrigger = true;
        spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (spriteRenderer != null) origColor = spriteRenderer.color;
    }

    private void OnEnable()
    {
        if (!ActiveLadders.Contains(this)) ActiveLadders.Add(this);
    }

    private void OnDisable()
    {
        ActiveLadders.Remove(this);
        HideHoverFeedback();
    }

    public bool ContainsCursor(Vector2 cursorWorld)
    {
        if (!gameObject.activeInHierarchy) return false;
        if (ladderCol != null && ladderCol.OverlapPoint(cursorWorld)) return true;
        Bounds b = spriteRenderer != null ? spriteRenderer.bounds : (ladderCol != null ? ladderCol.bounds : new Bounds(transform.position, new Vector3(1.4f, 3.6f, 1f)));
        b.Expand(0.25f);
        return b.Contains(new Vector3(cursorWorld.x, cursorWorld.y, b.center.z));
    }

    public bool CanClimb(CorbenController player, float availableAP, out string reason)
    {
        reason = string.Empty;
        if (player == null || player.IsDead)
        {
            reason = "No disponible";
            return false;
        }

        if (availableAP < climbAPCost - 0.001f)
        {
            reason = $"Necesitas {climbAPCost:0.#} PA";
            return false;
        }

        if (!player.CanRepeatAction(CorbenController.PlayerActionKind.Climb))
        {
            reason = "No puedes repetir Escalera seguida (Salto reinicia)";
            return false;
        }

        Vector3 entrance = LowerEntranceWorld;
        float dx = Mathf.Abs(player.BodyCenter.x - entrance.x);
        float dy = Mathf.Abs(player.FeetY - entrance.y);
        if (dx > entranceDistance || dy > entranceHeightTolerance)
        {
            reason = "Demasiado lejos de la escalera";
            return false;
        }

        if (!TryFindSafeExitPosition(player, out _, out reason))
        {
            return false;
        }

        return true;
    }

    private static string FormatLadderBlocker(string rawName)
    {
        if (string.IsNullOrEmpty(rawName)) return "Obstáculo";
        if (rawName.Contains("Police")) return "Policía";
        if (rawName.Contains("mangalor") || rawName.Contains("Mangalor")) return "Mangaloriano";
        if (rawName.Contains("Zorg")) return "Zorg";
        if (rawName.StartsWith("Box")) return "Caja";
        if (rawName.StartsWith("Fuel")) return "Barril";
        if (rawName.Contains("Platform") || rawName.Contains("Tilemap") || rawName.Contains("Wall")) return "Plataforma";
        return rawName;
    }

    public bool TryFindSafeExitPosition(CorbenController player, out Vector3 safeFeetPos, out string blockReason)
    {
        safeFeetPos = UpperExitWorld;
        blockReason = string.Empty;
        if (player == null)
        {
            blockReason = "No disponible";
            return false;
        }

        Vector2 bodySize = new Vector2(1.23f, 2.31f);
        ForcedDisplacement2D fd = player.GetComponent<ForcedDisplacement2D>();
        if (fd != null) fd.GetBodyBox(out _, out bodySize);
        if (bodySize.sqrMagnitude < 0.01f) bodySize = new Vector2(1.23f, 2.31f);

        float exitDir = upperExitLocalOffset.x >= 0f ? 1f : -1f;
        Vector3 baseExit = UpperExitWorld;
        Vector3 entrance = LowerEntranceWorld;
        float spriteTopY = spriteRenderer != null ? spriteRenderer.bounds.max.y : baseExit.y;
        float searchTopY = Mathf.Max(baseExit.y, spriteTopY) + Mathf.Max(0.8f, platformTopSearchHeight);
        float searchDist = Mathf.Max(2.0f, searchTopY - entrance.y + 0.5f);
        float step = Mathf.Max(0.15f, exitSearchStep);

        string primaryBlocker = string.Empty;
        string fallbackReason = string.Empty;

        float[] candidateOffsets;
        int steps = Mathf.Max(1, Mathf.FloorToInt(maxExitSearchDistance / step) + 1);
        candidateOffsets = new float[steps + 2];
        candidateOffsets[0] = 0f;
        candidateOffsets[1] = -0.12f;
        candidateOffsets[2] = -0.24f;
        for (int i = 1; i < steps; i++)
        {
            candidateOffsets[i + 2] = i * step;
        }

        foreach (float offset in candidateOffsets)
        {
            float candX = baseExit.x + exitDir * offset;
            if (TryEvaluateCandidateStandPos(candX, searchTopY, searchDist, entrance.y, bodySize, player, out Vector3 candFeet, out string candReason))
            {
                safeFeetPos = candFeet;
                LastResolvedExitFeet = candFeet;
                LastBlockReason = string.Empty;
                return true;
            }
            if (!string.IsNullOrEmpty(candReason))
            {
                if (candReason.StartsWith("Salida bloqueada") && string.IsNullOrEmpty(primaryBlocker)) primaryBlocker = candReason;
                else if (string.IsNullOrEmpty(fallbackReason)) fallbackReason = candReason;
            }
        }

        blockReason = !string.IsNullOrEmpty(primaryBlocker)
            ? primaryBlocker
            : (!string.IsNullOrEmpty(fallbackReason) ? fallbackReason : "¡Salida de escalera bloqueada!");
        LastBlockReason = blockReason;
        return false;
    }

    private bool TryEvaluateCandidateStandPos(
        float candX,
        float searchTopY,
        float searchDist,
        float entranceY,
        Vector2 bodySize,
        CorbenController player,
        out Vector3 candFeet,
        out string blockerReason)
    {
        candFeet = new Vector3(candX, UpperExitWorld.y, 0f);
        blockerReason = string.Empty;

        RaycastHit2D[] downHits = Physics2D.RaycastAll(new Vector2(candX, searchTopY), Vector2.down, searchDist, player.GroundMask);
        System.Array.Sort(downHits, (a, b) => a.distance.CompareTo(b.distance));

        RaycastHit2D bestSurface = default;
        bool foundSurface = false;
        foreach (RaycastHit2D hit in downHits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(player.transform) || hit.collider.transform.IsChildOf(transform)) continue;
            if (hit.collider.GetComponentInParent<BreakableBox2D>() != null || hit.collider.GetComponentInParent<ExplosiveBarrel2D>() != null) continue;
            if (hit.normal.y >= 0.65f && hit.point.y > entranceY + 0.5f)
            {
                bestSurface = hit;
                foundSurface = true;
                break;
            }
        }

        if (!foundSurface)
        {
            blockerReason = "Sin plataforma superior";
            return false;
        }

        // Comprobar apoyo suficiente bajo ambos lados de los pies para no quedar suspendido en un borde estrecho
        float supportRayStartY = bestSurface.point.y + 0.35f;
        float footCheckSpan = Mathf.Clamp(bodySize.x * 0.15f, 0.14f, 0.20f);
        bool leftSupported = HasPlatformTopNear(candX - footCheckSpan, supportRayStartY, bestSurface.point.y, player);
        bool rightSupported = HasPlatformTopNear(candX + footCheckSpan, supportRayStartY, bestSurface.point.y, player);
        if (!leftSupported || !rightSupported)
        {
            blockerReason = "Borde demasiado estrecho";
            return false;
        }

        candFeet = new Vector3(candX, bestSurface.point.y + 0.02f, 0f);

        // Verificar todo el cuerpo de Corben estrictamente POR ENCIMA de la superficie de apoyo
        float bottomY = bestSurface.point.y + 0.14f;
        float checkHeight = Mathf.Max(0.5f, bodySize.y - 0.18f);
        Vector2 checkCenter = new Vector2(candX, bottomY + checkHeight * 0.5f);
        Vector2 checkSize = new Vector2(bodySize.x * 0.78f, checkHeight);

        Collider2D[] blockers = Physics2D.OverlapBoxAll(checkCenter, checkSize, 0f, player.GroundMask | player.EnemyMask);
        foreach (Collider2D col in blockers)
        {
            if (col == null || col.transform.IsChildOf(player.transform) || col.transform.IsChildOf(transform)) continue;
            blockerReason = $"Salida bloqueada ({FormatLadderBlocker(col.name)})";
            return false;
        }

        return true;
    }

    private bool HasPlatformTopNear(float x, float rayStartY, float expectedY, CorbenController player)
    {
        RaycastHit2D[] hits = Physics2D.RaycastAll(new Vector2(x, rayStartY), Vector2.down, 0.8f, player.GroundMask);
        foreach (RaycastHit2D h in hits)
        {
            if (h.collider == null || h.collider.transform.IsChildOf(player.transform) || h.collider.transform.IsChildOf(transform)) continue;
            if (h.collider.GetComponentInParent<BreakableBox2D>() != null || h.collider.GetComponentInParent<ExplosiveBarrel2D>() != null) continue;
            if (h.normal.y >= 0.65f && Mathf.Abs(h.point.y - expectedY) <= 0.28f) return true;
        }
        return false;
    }

    public bool TryInteractAtWorldPos(Vector2 cursorWorld, bool leftClicked, CorbenController player, TurnCombatManager mgr)
    {
        if (!ContainsCursor(cursorWorld))
        {
            HideHoverFeedback();
            return false;
        }

        if (mgr == null || !mgr.CanAcceptPlayerInput || player == null || player.IsDead)
        {
            HideHoverFeedback();
            if (leftClicked && mgr != null && !mgr.CanAcceptPlayerInput)
            {
                mgr.SetStatus("No puedes subir fuera de tu turno");
            }
            return leftClicked;
        }

        bool valid = CanClimb(player, mgr.CurrentAP, out string reason);
        ShowHoverFeedback(valid, valid ? $"SUBIR ({climbAPCost:0.#} PA)" : reason);
        mgr.SetStatus(valid ? $"Subir escalera ({climbAPCost:0.#} PA)" : reason);

        if (leftClicked)
        {
            if (valid)
            {
                HideHoverFeedback();
                mgr.ExecutePlayerAction(climbAPCost, PerformClimbRoutine(player), CorbenController.PlayerActionKind.Climb);
            }
            else
            {
                Phase2Projectile.SpawnProceduralRing(transform.position, 0.5f, 1.3f, new Color(1f, 0.3f, 0.3f, 0.9f), 0.35f, 20);
                mgr.SetStatus(reason);
            }
        }
        return true;
    }

    public IEnumerator PerformClimbRoutine(CorbenController player)
    {
        if (player == null || player.IsDead) yield break;
        HideHoverFeedback();

        if (!TryFindSafeExitPosition(player, out Vector3 safeFeet, out _)) yield break;

        ForcedDisplacement2D fd = player.GetComponent<ForcedDisplacement2D>();
        float rootOffsetFromFeet = player.transform.position.y - player.FeetY;
        float centerOffsetX = player.BodyCenter.x - player.transform.position.x;

        Color climbFx = new Color(0.45f, 1f, 0.65f, 0.9f);
        player.SetFacing(safeFeet.x - LowerEntranceWorld.x);
        player.SetAnimState(CorbenController.AnimJumpPrep);
        Phase2Projectile.SpawnProceduralRing(player.BodyCenter, 0.25f, 0.95f, climbFx, 0.18f, 20);
        Phase2Projectile.SpawnSparkBurst(player.BodyCenter, Phase2Projectile.GetWhitePixelSprite(), climbFx, 6, 3.0f, 0.1f);

        yield return new WaitForSeconds(0.08f);
        if (player == null || player.IsDead) yield break;

        Vector3 destRoot = new Vector3(safeFeet.x - centerOffsetX, safeFeet.y + rootOffsetFromFeet, 0f);
        player.transform.position = destRoot;
        Physics2D.SyncTransforms();
        if (fd != null) fd.SnapToGround(player.GroundMask, 0.45f);
        Physics2D.SyncTransforms();

        player.SetAnimState(CorbenController.AnimJumpLand);
        Phase2Projectile.SpawnProceduralRing(player.BodyCenter, 0.25f, 1.05f, climbFx, 0.22f, 20);
        Phase2Projectile.SpawnSparkBurst(new Vector3(player.BodyCenter.x, player.FeetY, 0f), Phase2Projectile.GetWhitePixelSprite(), climbFx, 7, 2.8f, 0.11f);
        yield return new WaitForSeconds(0.12f);
        if (!player.IsDead) player.SetAnimState(CorbenController.AnimIdle);
    }

    public static void HandleWorldPointer(Vector2 cursorWorld, bool leftClicked, CorbenController player, TurnCombatManager mgr)
    {
        bool anyHandled = false;
        foreach (ClimbableLadder2D ladder in ActiveLadders)
        {
            if (ladder == null) continue;
            if (!anyHandled && ladder.TryInteractAtWorldPos(cursorWorld, leftClicked, player, mgr))
            {
                anyHandled = true;
            }
            else
            {
                ladder.HideHoverFeedback();
            }
        }
    }

    public static void HideAllHoverFeedback()
    {
        foreach (ClimbableLadder2D ladder in ActiveLadders)
        {
            if (ladder != null) ladder.HideHoverFeedback();
        }
    }

    private void ShowHoverFeedback(bool valid, string msg)
    {
        Color col = valid ? new Color(0.35f, 1f, 0.5f, 0.95f) : new Color(1f, 0.35f, 0.3f, 0.95f);
        if (spriteRenderer != null) spriteRenderer.color = valid ? new Color(0.85f, 1f, 0.88f, 1f) : new Color(1f, 0.72f, 0.72f, 1f);

        if (highlightBox == null)
        {
            GameObject hi = new GameObject("LadderHighlight");
            hi.transform.SetParent(transform, false);
            highlightBox = hi.AddComponent<LineRenderer>();
            highlightBox.useWorldSpace = true;
            highlightBox.loop = true;
            highlightBox.sharedMaterial = Phase2Projectile.GetUnlitMaterial();
            highlightBox.sortingOrder = 7;
            highlightBox.startWidth = 0.055f;
            highlightBox.endWidth = 0.055f;
            highlightBox.positionCount = 24;
        }
        highlightBox.enabled = true;
        highlightBox.startColor = col;
        highlightBox.endColor = col;
        Phase2Projectile.SetCirclePositions(highlightBox, transform.position, 1.15f);

        if (labelRoot == null)
        {
            labelRoot = new GameObject("LadderLabel");
            labelRoot.transform.SetParent(transform, false);
            RectTransform rt = labelRoot.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(4.5f, 1.2f);
            labelText = labelRoot.AddComponent<TextMeshPro>();
            TMP_FontAsset font = TMP_Settings.defaultFontAsset ?? FindAnyObjectByType<TMP_Text>()?.font;
            if (font != null) labelText.font = font;
            labelText.fontSize = 3.2f;
            labelText.fontStyle = FontStyles.Bold;
            labelText.alignment = TextAlignmentOptions.Center;
            labelText.textWrappingMode = TextWrappingModes.NoWrap;
            labelText.sortingOrder = 10;
        }
        labelRoot.SetActive(true);
        labelRoot.transform.position = UpperExitWorld + new Vector3(0f, 0.85f, 0f);
        Vector3 s = transform.lossyScale;
        labelRoot.transform.localScale = new Vector3(1f / Mathf.Max(0.01f, Mathf.Abs(s.x)), 1f / Mathf.Max(0.01f, Mathf.Abs(s.y)), 1f);
        labelText.text = msg;
        labelText.color = col;
    }

    public void HideHoverFeedback()
    {
        if (spriteRenderer != null) spriteRenderer.color = origColor;
        if (highlightBox != null) highlightBox.enabled = false;
        if (labelRoot != null) labelRoot.SetActive(false);
    }

    public void ResetForLevel()
    {
        StopAllCoroutines();
        HideHoverFeedback();
    }
}
