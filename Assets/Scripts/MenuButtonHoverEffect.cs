using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Aplica una ampliación suave (~1.08x en 0.12s) al pasar el puntero o seleccionar el botón
/// con teclado/mando, y restaura exactamente la escala original al salir, deshabilitarse o cambiar de escena.
/// </summary>
[DisallowMultipleComponent]
public class MenuButtonHoverEffect : MonoBehaviour,
    IPointerEnterHandler,
    IPointerExitHandler,
    ISelectHandler,
    IDeselectHandler
{
    [SerializeField] private float hoverScaleMultiplier = 1.08f;
    [SerializeField] private float transitionDuration = 0.12f;

    private Button button;
    private Vector3 originalScale = Vector3.one;
    private bool hasCapturedOriginalScale;
    private bool isPointerHovered;
    private bool isSelected;
    private float currentBlend;

    public Vector3 OriginalScale => originalScale;
    public float HoverScaleMultiplier => hoverScaleMultiplier;
    public float TransitionDuration => transitionDuration;
    public float CurrentBlend => currentBlend;
    public bool IsPointerHovered => isPointerHovered;
    public bool IsSelected => isSelected;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (!hasCapturedOriginalScale)
        {
            originalScale = transform.localScale;
            hasCapturedOriginalScale = true;
        }
    }

    private void OnEnable()
    {
        if (!hasCapturedOriginalScale)
        {
            originalScale = transform.localScale;
            hasCapturedOriginalScale = true;
        }
        ResetScaleImmediate();
    }

    private void OnDisable()
    {
        ResetScaleImmediate();
    }

    private void OnDestroy()
    {
        ResetScaleImmediate();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (!CanEnlarge()) return;
        isPointerHovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isPointerHovered = false;
    }

    public void OnSelect(BaseEventData eventData)
    {
        if (!CanEnlarge()) return;
        isSelected = true;
    }

    public void OnDeselect(BaseEventData eventData)
    {
        isSelected = false;
    }

    public void ResetScaleImmediate()
    {
        isPointerHovered = false;
        isSelected = false;
        currentBlend = 0f;
        if (hasCapturedOriginalScale)
        {
            transform.localScale = originalScale;
        }
    }

    private bool CanEnlarge()
    {
        return isActiveAndEnabled &&
               (button == null || button.interactable) &&
               !SceneTransitionManager.IsAnyTransitioning;
    }

    private void Update()
    {
        bool canEnlarge = CanEnlarge();
        if (!canEnlarge)
        {
            isPointerHovered = false;
            isSelected = false;
        }

        float target = canEnlarge && (isPointerHovered || isSelected) ? 1f : 0f;
        float duration = Mathf.Max(0.01f, transitionDuration);
        currentBlend = Mathf.MoveTowards(currentBlend, target, Time.unscaledDeltaTime / duration);

        if (currentBlend <= 0f)
        {
            transform.localScale = originalScale;
        }
        else
        {
            float eased = Mathf.SmoothStep(0f, 1f, currentBlend);
            transform.localScale = originalScale * Mathf.Lerp(1f, hoverScaleMultiplier, eased);
        }
    }
}
