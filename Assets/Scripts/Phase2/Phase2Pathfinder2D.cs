using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Buscador de rutas 2D acotado (A* con tolerancia de radio y suavizado de segmentos)
/// para que los disparos guiados hacia una marca rodeen plataformas, muros y cajas sin atravesarlos.
/// </summary>
public static class Phase2Pathfinder2D
{
    private const float CellSize = 0.25f;
    private const int MaxGridCols = 140;
    private const int MaxGridRows = 64;

    private static readonly int[] DX = { 1, -1, 0, 0, 1, 1, -1, -1 };
    private static readonly int[] DY = { 0, 0, 1, -1, 1, -1, 1, -1 };
    private static readonly float[] StepCost = { 1f, 1f, 1f, 1f, 1.4142f, 1.4142f, 1.4142f, 1.4142f };

    public static Bounds GetInnerPlayableBounds(Bounds arenaBounds, float inset)
    {
        float minX = arenaBounds.min.x + inset;
        float maxX = arenaBounds.max.x - inset;
        if (minX > maxX) minX = maxX = arenaBounds.center.x;

        float minY = arenaBounds.min.y + inset;
        float maxY = arenaBounds.max.y - inset;
        if (minY > maxY) minY = maxY = arenaBounds.center.y;

        return new Bounds(
            new Vector3((minX + maxX) * 0.5f, (minY + maxY) * 0.5f, arenaBounds.center.z),
            new Vector3(Mathf.Max(0.01f, maxX - minX), Mathf.Max(0.01f, maxY - minY), Mathf.Max(1f, arenaBounds.size.z)));
    }

    public static bool TryFindPreferredPath(
        Vector3 start,
        Vector3 goal,
        float projectileRadius,
        LayerMask solidObstacleMask,
        LayerMask avoidCharacterMask,
        Bounds arenaBounds,
        Transform shooterTransform,
        Transform goalTargetTransform,
        out List<Vector3> waypoints,
        out bool avoidedCharacters)
    {
        if (avoidCharacterMask.value != 0)
        {
            float solidClearance = Mathf.Max(0.06f, projectileRadius + 0.04f);
            float charClearance = Mathf.Max(solidClearance, projectileRadius + 0.14f);
            if (TryFindPathInternal(
                start,
                goal,
                projectileRadius,
                solidObstacleMask,
                solidClearance,
                avoidCharacterMask,
                charClearance,
                arenaBounds,
                shooterTransform,
                goalTargetTransform,
                out waypoints))
            {
                avoidedCharacters = true;
                return true;
            }
        }

        avoidedCharacters = false;
        return TryFindPath(
            start,
            goal,
            projectileRadius,
            solidObstacleMask,
            arenaBounds,
            shooterTransform,
            goalTargetTransform,
            out waypoints);
    }

    public static bool TryFindPath(
        Vector3 start,
        Vector3 goal,
        float projectileRadius,
        LayerMask obstacleMask,
        Bounds arenaBounds,
        Transform shooterTransform,
        Transform goalTargetTransform,
        out List<Vector3> waypoints)
    {
        float clearance = Mathf.Max(0.06f, projectileRadius + 0.04f);
        return TryFindPathInternal(
            start,
            goal,
            projectileRadius,
            obstacleMask,
            clearance,
            default,
            clearance,
            arenaBounds,
            shooterTransform,
            goalTargetTransform,
            out waypoints);
    }

    private static bool TryFindPathInternal(
        Vector3 start,
        Vector3 goal,
        float projectileRadius,
        LayerMask solidObstacleMask,
        float solidClearance,
        LayerMask avoidCharacterMask,
        float charClearance,
        Bounds arenaBounds,
        Transform shooterTransform,
        Transform goalTargetTransform,
        out List<Vector3> waypoints)
    {
        waypoints = new List<Vector3>();
        float clearance = Mathf.Max(0.06f, solidClearance);

        Bounds bounds = arenaBounds;
        if (bounds.size.x < 2f || bounds.size.y < 2f)
        {
            bounds = new Bounds(new Vector3(6.1f, 0f, 0f), new Vector3(29.97f, 10f, 1f));
        }
        Bounds inner = GetInnerPlayableBounds(bounds, clearance);

        Vector3 goalCheck = new Vector3(goal.x, goal.y, inner.center.z);
        if (goalTargetTransform == null)
        {
            if (!inner.Contains(goalCheck)) return false;
            if (IsPointBlockedWithAvoidance(goal, projectileRadius * 0.9f, solidObstacleMask, projectileRadius * 0.9f, avoidCharacterMask, shooterTransform, null))
            {
                return false;
            }
        }
        else if (!bounds.Contains(new Vector3(goal.x, goal.y, bounds.center.z)))
        {
            return false;
        }

        Vector3 startCheck = new Vector3(start.x, start.y, bounds.center.z);
        Bounds expandedStartCheck = bounds;
        expandedStartCheck.Expand(new Vector3(0.5f, 0.5f, 2f));
        if (!expandedStartCheck.Contains(startCheck)) return false;

        Vector3 clampedStart = inner.ClosestPoint(new Vector3(start.x, start.y, inner.center.z));
        clampedStart.z = 0f;
        Vector3 clampedGoal = inner.ClosestPoint(goalCheck);
        clampedGoal.z = 0f;

        bool startInsideInner = inner.Contains(new Vector3(start.x, start.y, inner.center.z));
        Vector3 effectiveStart = startInsideInner ? new Vector3(start.x, start.y, 0f) : clampedStart;
        Vector3 effectiveGoal = new Vector3(goal.x, goal.y, 0f);
        if (goalTargetTransform == null) effectiveGoal = clampedGoal;

        // Ruta directa sin obstáculos ni enemigos evitados
        if (HasClearSegmentWithAvoidance(effectiveStart, effectiveGoal, clearance, solidObstacleMask, charClearance, avoidCharacterMask, shooterTransform, goalTargetTransform))
        {
            waypoints.Add(effectiveStart);
            waypoints.Add(effectiveGoal);
            return true;
        }

        int cols = Mathf.Clamp(Mathf.CeilToInt(inner.size.x / CellSize) + 1, 8, MaxGridCols);
        int rows = Mathf.Clamp(Mathf.CeilToInt(inner.size.y / CellSize) + 1, 8, MaxGridRows);
        Vector2 origin = new Vector2(inner.min.x, inner.min.y);
        float cellStepX = inner.size.x / Mathf.Max(1, cols - 1);
        float cellStepY = inner.size.y / Mathf.Max(1, rows - 1);

        int WorldToCellX(float wx) => Mathf.Clamp(Mathf.RoundToInt((wx - origin.x) / cellStepX), 0, cols - 1);
        int WorldToCellY(float wy) => Mathf.Clamp(Mathf.RoundToInt((wy - origin.y) / cellStepY), 0, rows - 1);
        Vector3 CellToWorld(int cx, int cy) => new Vector3(origin.x + cx * cellStepX, origin.y + cy * cellStepY, 0f);

        int total = cols * rows;
        bool[] blocked = new bool[total];
        for (int y = 0; y < rows; y++)
        {
            for (int x = 0; x < cols; x++)
            {
                Vector3 wp = CellToWorld(x, y);
                blocked[y * cols + x] = IsPointBlockedWithAvoidance(wp, clearance, solidObstacleMask, charClearance, avoidCharacterMask, shooterTransform, goalTargetTransform);
            }
        }

        int sx = WorldToCellX(effectiveStart.x);
        int sy = WorldToCellY(effectiveStart.y);
        int gx = WorldToCellX(effectiveGoal.x);
        int gy = WorldToCellY(effectiveGoal.y);

        int startIdx = sy * cols + sx;
        int goalIdx = gy * cols + gx;

        // Si la celda del objetivo fijo está bloqueada en todos sus bordes, verificar si algún vecino toca directamente al objetivo
        if (blocked[goalIdx] && goalTargetTransform == null)
        {
            if (!TryFindWalkableNeighborTouchingGoal(gx, gy, cols, rows, blocked, effectiveGoal, clearance, solidObstacleMask, charClearance, avoidCharacterMask, shooterTransform, out int altGx, out int altGy, CellToWorld))
            {
                return false;
            }
            gx = altGx;
            gy = altGy;
            goalIdx = gy * cols + gx;
        }
        else
        {
            blocked[goalIdx] = false;
        }

        // Permitir salida desde la celda inicial si está en el borde de un collider propio/enemigo
        blocked[startIdx] = false;

        float[] gCost = new float[total];
        int[] parent = new int[total];
        bool[] closed = new bool[total];
        for (int i = 0; i < total; i++)
        {
            gCost[i] = float.MaxValue;
            parent[i] = -1;
        }

        gCost[startIdx] = 0f;
        MinHeap open = new MinHeap(256);
        open.Push(startIdx, Heuristic(sx, sy, gx, gy));

        int expanded = 0;
        int maxExpanded = total;
        bool reached = false;

        while (open.Count > 0 && expanded < maxExpanded)
        {
            int cur = open.Pop();
            if (cur == goalIdx)
            {
                reached = true;
                break;
            }
            if (closed[cur]) continue;
            closed[cur] = true;
            expanded++;

            int cx = cur % cols;
            int cy = cur / cols;

            for (int d = 0; d < 8; d++)
            {
                int nx = cx + DX[d];
                int ny = cy + DY[d];
                if (nx < 0 || nx >= cols || ny < 0 || ny >= rows) continue;

                int nIdx = ny * cols + nx;
                if (closed[nIdx] || blocked[nIdx]) continue;

                // Impedir cortar esquinas diagonales si cualquiera de las dos ortogonales está bloqueada
                if (d >= 4)
                {
                    if (blocked[cy * cols + nx] || blocked[ny * cols + cx]) continue;
                }

                float tentativeG = gCost[cur] + StepCost[d];
                if (tentativeG < gCost[nIdx])
                {
                    gCost[nIdx] = tentativeG;
                    parent[nIdx] = cur;
                    open.Push(nIdx, tentativeG + Heuristic(nx, ny, gx, gy));
                }
            }
        }

        if (!reached) return false;

        // Reconstruir ruta bruta en orden inicio -> fin
        List<Vector3> raw = new List<Vector3>();
        int trace = goalIdx;
        while (trace != -1)
        {
            raw.Add(CellToWorld(trace % cols, trace / cols));
            if (trace == startIdx) break;
            trace = parent[trace];
        }
        raw.Reverse();

        if (raw.Count == 0) return false;
        raw[0] = effectiveStart;
        raw[raw.Count - 1] = effectiveGoal;

        // Suavizado por string-pulling validado con CircleCast y tolerancia de radio
        waypoints.Add(effectiveStart);
        int anchor = 0;
        while (anchor < raw.Count - 1)
        {
            int furthest = anchor + 1;
            for (int probe = raw.Count - 1; probe > anchor + 1; probe--)
            {
                if (HasClearSegmentWithAvoidance(raw[anchor], raw[probe], clearance, solidObstacleMask, charClearance, avoidCharacterMask, shooterTransform, goalTargetTransform))
                {
                    furthest = probe;
                    break;
                }
            }
            waypoints.Add(raw[furthest]);
            anchor = furthest;
        }

        return waypoints.Count >= 2;
    }

    public static bool HasClearSegmentWithAvoidance(
        Vector3 a,
        Vector3 b,
        float solidRadius,
        LayerMask solidObstacleMask,
        float charRadius,
        LayerMask avoidCharacterMask,
        Transform shooterTransform,
        Transform goalTargetTransform)
    {
        if (!HasClearSegment(a, b, solidRadius, solidObstacleMask, shooterTransform, goalTargetTransform))
        {
            return false;
        }
        if (avoidCharacterMask.value != 0 &&
            !HasClearSegment(a, b, charRadius, avoidCharacterMask, shooterTransform, goalTargetTransform))
        {
            return false;
        }
        return true;
    }

    public static bool HasClearSegment(
        Vector3 a,
        Vector3 b,
        float radius,
        LayerMask obstacleMask,
        Transform shooterTransform,
        Transform goalTargetTransform)
    {
        Vector2 delta = b - a;
        float dist = delta.magnitude;
        if (dist <= 0.001f)
        {
            return !IsPointBlocked(a, radius, obstacleMask, shooterTransform, goalTargetTransform);
        }

        Vector2 dir = delta / dist;
        RaycastHit2D[] hits = Physics2D.CircleCastAll(a, radius, dir, dist, obstacleMask);
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null) continue;
            if (shooterTransform != null && hit.collider.transform.IsChildOf(shooterTransform)) continue;
            if (goalTargetTransform != null && hit.collider.transform.IsChildOf(goalTargetTransform)) continue;
            TurnEnemyBase enemy = hit.collider.GetComponentInParent<TurnEnemyBase>();
            if (enemy != null && !enemy.IsAlive) continue;
            return false;
        }
        return true;
    }

    private static bool IsPointBlockedWithAvoidance(
        Vector3 point,
        float solidRadius,
        LayerMask solidObstacleMask,
        float charRadius,
        LayerMask avoidCharacterMask,
        Transform shooterTransform,
        Transform goalTargetTransform)
    {
        if (IsPointBlocked(point, solidRadius, solidObstacleMask, shooterTransform, goalTargetTransform))
        {
            return true;
        }
        if (avoidCharacterMask.value != 0 &&
            IsPointBlocked(point, charRadius, avoidCharacterMask, shooterTransform, goalTargetTransform))
        {
            return true;
        }
        return false;
    }

    public static bool IsPointBlocked(
        Vector3 point,
        float radius,
        LayerMask obstacleMask,
        Transform shooterTransform,
        Transform goalTargetTransform)
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(point, radius, obstacleMask);
        foreach (Collider2D col in hits)
        {
            if (col == null) continue;
            if (shooterTransform != null && col.transform.IsChildOf(shooterTransform)) continue;
            if (goalTargetTransform != null && col.transform.IsChildOf(goalTargetTransform)) continue;
            TurnEnemyBase enemy = col.GetComponentInParent<TurnEnemyBase>();
            if (enemy != null && !enemy.IsAlive) continue;
            return true;
        }
        return false;
    }

    private static bool TryFindWalkableNeighborTouchingGoal(
        int gx,
        int gy,
        int cols,
        int rows,
        bool[] blocked,
        Vector3 goal,
        float clearance,
        LayerMask solidObstacleMask,
        float charClearance,
        LayerMask avoidCharacterMask,
        Transform shooterTransform,
        out int outX,
        out int outY,
        System.Func<int, int, Vector3> cellToWorld)
    {
        outX = gx;
        outY = gy;
        for (int d = 0; d < 8; d++)
        {
            int nx = gx + DX[d];
            int ny = gy + DY[d];
            if (nx < 0 || nx >= cols || ny < 0 || ny >= rows) continue;
            if (blocked[ny * cols + nx]) continue;

            Vector3 p = cellToWorld(nx, ny);
            if (HasClearSegmentWithAvoidance(p, goal, clearance * 0.9f, solidObstacleMask, charClearance * 0.9f, avoidCharacterMask, shooterTransform, null))
            {
                outX = nx;
                outY = ny;
                return true;
            }
        }
        return false;
    }

    private static float Heuristic(int x0, int y0, int x1, int y1)
    {
        float dx = Mathf.Abs(x1 - x0);
        float dy = Mathf.Abs(y1 - y0);
        return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy);
    }

    private sealed class MinHeap
    {
        private readonly List<(int node, float f)> items;

        public MinHeap(int capacity)
        {
            items = new List<(int, float)>(capacity);
        }

        public int Count => items.Count;

        public void Push(int node, float f)
        {
            items.Add((node, f));
            int i = items.Count - 1;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (items[p].f <= items[i].f) break;
                var tmp = items[p];
                items[p] = items[i];
                items[i] = tmp;
                i = p;
            }
        }

        public int Pop()
        {
            int root = items[0].node;
            int last = items.Count - 1;
            items[0] = items[last];
            items.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = (i << 1) + 1;
                if (l >= items.Count) break;
                int r = l + 1;
                int best = (r < items.Count && items[r].f < items[l].f) ? r : l;
                if (items[i].f <= items[best].f) break;
                var tmp = items[i];
                items[i] = items[best];
                items[best] = tmp;
                i = best;
            }
            return root;
        }
    }
}
