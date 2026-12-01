using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Gestor persistente del cursor personalizado en todo el juego (MainMenu, NaveShooting y Plataformer):
/// - Basic: cursor por defecto.
/// - Finger: al pasar sobre botones habilitados u otros elementos realmente clicables (incluyendo UI modal/DEV y objetivos interactivos en Fase 2).
/// - Fist: mientras se mantiene pulsado el botón izquierdo del ratón; al soltarlo vuelve inmediatamente a Finger o Basic según lo que haya debajo.
/// Restaura el cursor del sistema al salir de Play Mode o cerrar la aplicación.
/// </summary>
public class CustomCursorManager : MonoBehaviour
{
    public enum CursorState
    {
        Basic,
        Finger,
        Fist
    }

    public static CustomCursorManager Instance { get; private set; }

    [Header("Texturas de cursor (64x64)")]
    [SerializeField] private Texture2D basicCursor;
    [SerializeField] private Vector2 basicHotspot = new Vector2(12f, 1f);
    [SerializeField] private Texture2D fingerCursor;
    [SerializeField] private Vector2 fingerHotspot = new Vector2(23f, 2f);
    [SerializeField] private Texture2D fistCursor;
    [SerializeField] private Vector2 fistHotspot = new Vector2(31f, 24f);
    [SerializeField] private CursorMode cursorMode = CursorMode.Auto;

    private readonly List<RaycastResult> raycastResults = new List<RaycastResult>(16);
    private PointerEventData pointerData;
    private EventSystem cachedEventSystem;
    private Camera cachedMainCamera;

    public CursorState CurrentState { get; private set; } = CursorState.Basic;
    public Vector2 ActiveHotspot { get; private set; }
    public Texture2D ActiveTexture { get; private set; }
    public bool IsDefaultCursorRestored { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
#if UNITY_EDITOR
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
    }

    private void Start()
    {
        if (Instance != this) return;
        RefreshCursorNow(forceApply: true);
    }

    private void LateUpdate()
    {
        if (Instance != this) return;
        RefreshCursorNow(forceApply: false);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance != this) return;
        cachedMainCamera = Camera.main;
        RefreshCursorNow(forceApply: true);
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (Instance != this || !hasFocus) return;
        RefreshCursorNow(forceApply: true);
    }

    private void OnApplicationQuit()
    {
        if (Instance == this)
        {
            RestoreSystemCursor();
        }
    }

    private void OnDestroy()
    {
        if (Instance != this) return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
#if UNITY_EDITOR
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
#endif
        RestoreSystemCursor();
        Instance = null;
    }

#if UNITY_EDITOR
    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode && Instance == this)
        {
            RestoreSystemCursor();
        }
    }
#endif

    public void RestoreSystemCursor()
    {
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        ActiveTexture = null;
        ActiveHotspot = Vector2.zero;
        IsDefaultCursorRestored = true;
    }

    public CursorState RefreshCursorNow(bool forceApply = false)
    {
        CursorState nextState = EvaluateCursorState();
        ApplyCursorState(nextState, forceApply);
        return nextState;
    }

    private CursorState EvaluateCursorState()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return CursorState.Basic;

        if (mouse.leftButton.isPressed)
        {
            return CursorState.Fist;
        }

        Vector2 screenPos = mouse.position.ReadValue();
        if (IsPointerOverClickable(screenPos))
        {
            return CursorState.Finger;
        }

        return CursorState.Basic;
    }

    private void ApplyCursorState(CursorState state, bool forceApply)
    {
        if (!forceApply && !IsDefaultCursorRestored && state == CurrentState)
        {
            return;
        }

        CurrentState = state;
        Texture2D tex = basicCursor;
        Vector2 hotspot = basicHotspot;

        if (state == CursorState.Finger && fingerCursor != null)
        {
            tex = fingerCursor;
            hotspot = fingerHotspot;
        }
        else if (state == CursorState.Fist && fistCursor != null)
        {
            tex = fistCursor;
            hotspot = fistHotspot;
        }

        ActiveTexture = tex;
        ActiveHotspot = tex != null ? hotspot : Vector2.zero;
        IsDefaultCursorRestored = tex == null;
        Cursor.SetCursor(tex, ActiveHotspot, cursorMode);
    }

    private bool IsPointerOverClickable(Vector2 screenPos)
    {
        if (SceneTransitionManager.IsAnyTransitioning)
        {
            return false;
        }

        EventSystem es = EventSystem.current;
        if (es != null)
        {
            if (pointerData == null || cachedEventSystem != es)
            {
                cachedEventSystem = es;
                pointerData = new PointerEventData(es);
            }

            pointerData.Reset();
            pointerData.position = screenPos;
            raycastResults.Clear();
            es.RaycastAll(pointerData, raycastResults);

            if (raycastResults.Count > 0)
            {
                GameObject topHit = raycastResults[0].gameObject;
                if (topHit == null) return false;

                GameObject clickHandler = ExecuteEvents.GetEventHandler<IPointerClickHandler>(topHit);
                if (clickHandler != null)
                {
                    Selectable sel = clickHandler.GetComponent<Selectable>();
                    if (sel != null)
                    {
                        return sel.IsActive() && sel.IsInteractable();
                    }
                }

                Selectable parentSel = topHit.GetComponentInParent<Selectable>();
                if (parentSel != null &&
                    parentSel.IsActive() &&
                    parentSel.IsInteractable() &&
                    clickHandler == parentSel.gameObject)
                {
                    return true;
                }

                // La UI superior (decorativa, deshabilitada o fondo modal) bloquea cualquier interacción mundial inferior.
                return false;
            }
        }

        return IsPointerOverPhase2WorldClickable(screenPos);
    }

    private bool IsPointerOverPhase2WorldClickable(Vector2 screenPos)
    {
        if (GameplayPauseAndInstructions.IsGameplayFrozen)
        {
            return false;
        }

        TurnCombatManager mgr = TurnCombatManager.Instance;
        if (mgr == null || !mgr.CanAcceptPlayerInput)
        {
            return false;
        }

        CorbenController player = mgr.Player;
        if (player == null || player.IsDead)
        {
            return false;
        }

        if (cachedMainCamera == null || !cachedMainCamera.isActiveAndEnabled)
        {
            cachedMainCamera = Camera.main;
        }
        if (cachedMainCamera == null)
        {
            return false;
        }

        if (screenPos.x < 0f || screenPos.y < 0f || screenPos.x > Screen.width || screenPos.y > Screen.height)
        {
            return false;
        }

        if (player.ActiveMode != CorbenController.PlayerActionMode.None)
        {
            return player.IsCurrentPreviewValid;
        }

        Vector3 worldPos = cachedMainCamera.ScreenToWorldPoint(new Vector3(screenPos.x, screenPos.y, -cachedMainCamera.transform.position.z));
        List<ClimbableLadder2D> ladders = ClimbableLadder2D.ActiveLadders;
        for (int i = 0; i < ladders.Count; i++)
        {
            ClimbableLadder2D ladder = ladders[i];
            if (ladder != null &&
                ladder.isActiveAndEnabled &&
                ladder.ContainsCursor(worldPos) &&
                ladder.CanClimb(player, mgr.CurrentAP, out _))
            {
                return true;
            }
        }

        return false;
    }
}
