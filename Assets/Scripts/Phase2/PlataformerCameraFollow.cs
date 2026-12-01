using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Seguimiento horizontal suave de cámara para Plataformer.unity, limitado a los bordes de la arena actual.
/// Permite alternar vista completa del mapa con la tecla M y hacer zoom suave a vista completa durante el turno enemigo,
/// restaurando al finalizar el modo que el jugador tenía antes.
/// </summary>
public class PlataformerCameraFollow : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private SpriteRenderer backgroundBoundsSource;
    [SerializeField] private float smoothTime = 0.25f;
    [SerializeField] private float overviewPadding = 0.8f;
    [SerializeField] private float overviewTransitionDuration = 0.32f;

    private Camera cam;
    private float velX;
    private float normalOrthoSize = 5f;
    private float normalY;
    private Color normalBackgroundColor;
    private Bounds currentArenaBounds;
    private bool hasArenaBounds;
    private bool manualOverviewActive;
    private bool enemyPhaseOverviewActive;
    private float overviewBlend;
    private bool initializedDefaults;

    public bool IsOverviewActive => enemyPhaseOverviewActive || manualOverviewActive;
    public bool IsManualOverviewActive => manualOverviewActive;
    public bool IsEnemyPhaseOverviewActive => enemyPhaseOverviewActive;
    public float NormalOrthoSize => normalOrthoSize;
    public float OverviewTransitionDuration => overviewTransitionDuration;
    public float OverviewBlend => overviewBlend;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void EnsureInitialized()
    {
        if (cam == null) cam = GetComponent<Camera>();
        if (!initializedDefaults && cam != null)
        {
            initializedDefaults = true;
            normalOrthoSize = cam.orthographicSize;
            normalBackgroundColor = cam.backgroundColor;
            normalY = transform.position.y;
        }
    }

    public void SetTarget(Transform newTarget)
    {
        // Durante el turno enemigo el foco por enemigo no reemplaza la vista completa de arena
        if (enemyPhaseOverviewActive) return;
        target = newTarget;
    }

    public void SetArenaBounds(Bounds worldBounds)
    {
        currentArenaBounds = worldBounds;
        hasArenaBounds = worldBounds.size.x > 1f && worldBounds.size.y > 1f;
        if (IsOverviewActive && overviewBlend >= 0.99f) ApplyOverviewCameraImmediate();
    }

    public void ToggleOverview()
    {
        if (enemyPhaseOverviewActive) return;
        SetOverview(!manualOverviewActive);
    }

    public void SetOverview(bool active)
    {
        EnsureInitialized();
        if (cam == null || enemyPhaseOverviewActive) return;

        manualOverviewActive = active;
        overviewBlend = active ? 1f : 0f;
        if (active)
        {
            ApplyOverviewCameraImmediate();
        }
        else
        {
            cam.orthographicSize = normalOrthoSize;
            cam.backgroundColor = normalBackgroundColor;
            transform.position = ComputeFollowPosition(instant: true);
            velX = 0f;
        }
    }

    public void BeginEnemyPhaseOverview()
    {
        EnsureInitialized();
        enemyPhaseOverviewActive = true;
    }

    public void EndEnemyPhaseOverview()
    {
        EnsureInitialized();
        enemyPhaseOverviewActive = false;
    }

    public void ResetCameraForLevel(Transform playerTarget, Bounds arenaBounds)
    {
        EnsureInitialized();
        enemyPhaseOverviewActive = false;
        manualOverviewActive = false;
        overviewBlend = 0f;
        velX = 0f;
        target = playerTarget;
        currentArenaBounds = arenaBounds;
        hasArenaBounds = arenaBounds.size.x > 1f && arenaBounds.size.y > 1f;

        if (cam != null)
        {
            cam.orthographicSize = normalOrthoSize;
            cam.backgroundColor = normalBackgroundColor;
            transform.position = ComputeFollowPosition(instant: true);
        }
    }

    private void Update()
    {
        if (GameplayPauseAndInstructions.IsGameplayFrozen) return;

        if (Keyboard.current != null && Keyboard.current.mKey.wasPressedThisFrame)
        {
            ToggleOverview();
        }
    }

    private Bounds GetActiveBounds()
    {
        if (hasArenaBounds) return currentArenaBounds;
        if (backgroundBoundsSource != null) return backgroundBoundsSource.bounds;
        return new Bounds(new Vector3(6f, 0f, 0f), new Vector3(30f, 10f, 1f));
    }

    private void ComputeOverviewPose(out Vector3 pos, out float orthoSize)
    {
        Bounds b = GetActiveBounds();
        float aspect = Mathf.Max(0.5f, cam != null ? cam.aspect : 1.777f);
        float halfH = b.extents.y + overviewPadding;
        float halfW = (b.extents.x + overviewPadding) / aspect;
        orthoSize = Mathf.Max(normalOrthoSize, Mathf.Max(halfH, halfW));
        pos = new Vector3(b.center.x, b.center.y, transform.position.z);
    }

    private void ApplyOverviewCameraImmediate()
    {
        if (cam == null) return;
        ComputeOverviewPose(out Vector3 pos, out float ortho);
        cam.orthographicSize = ortho;
        cam.backgroundColor = Color.black;
        transform.position = pos;
    }

    private Vector3 ComputeFollowPosition(bool instant)
    {
        float desiredX = target != null ? target.position.x : transform.position.x;
        float followX = instant ? desiredX : Mathf.SmoothDamp(transform.position.x, desiredX, ref velX, smoothTime);

        Bounds b = backgroundBoundsSource != null ? backgroundBoundsSource.bounds : GetActiveBounds();
        if (hasArenaBounds && backgroundBoundsSource != null)
        {
            b.Encapsulate(currentArenaBounds);
        }

        float aspect = Mathf.Max(0.5f, cam != null ? cam.aspect : 1.777f);
        float halfW = normalOrthoSize * aspect;
        float minX = b.min.x + halfW;
        float maxX = b.max.x - halfW;
        if (maxX >= minX) followX = Mathf.Clamp(followX, minX, maxX);

        return new Vector3(followX, normalY, transform.position.z);
    }

    private void LateUpdate()
    {
        EnsureInitialized();
        if (cam == null) return;

        float targetBlend = IsOverviewActive ? 1f : 0f;
        float step = Time.deltaTime / Mathf.Max(0.05f, overviewTransitionDuration);
        overviewBlend = Mathf.MoveTowards(overviewBlend, targetBlend, step);

        if (overviewBlend <= 0.0001f)
        {
            cam.orthographicSize = normalOrthoSize;
            cam.backgroundColor = normalBackgroundColor;
            transform.position = ComputeFollowPosition(instant: false);
            return;
        }

        ComputeOverviewPose(out Vector3 ovPos, out float ovOrtho);
        if (overviewBlend >= 0.9999f)
        {
            cam.orthographicSize = ovOrtho;
            cam.backgroundColor = Color.black;
            transform.position = ovPos;
            return;
        }

        Vector3 followPos = ComputeFollowPosition(instant: true);
        float k = Mathf.SmoothStep(0f, 1f, overviewBlend);
        cam.orthographicSize = Mathf.Lerp(normalOrthoSize, ovOrtho, k);
        cam.backgroundColor = Color.Lerp(normalBackgroundColor, Color.black, k);
        transform.position = Vector3.Lerp(followPos, ovPos, k);
    }
}
