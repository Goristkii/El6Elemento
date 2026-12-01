using UnityEngine;

/// <summary>
/// Controla una barra de vida ligera en espacio de mundo sobre personajes de la Fase 2.
/// </summary>
public class Phase2OverheadBar : MonoBehaviour
{
    [SerializeField] private GameObject rootObj;
    [SerializeField] private Transform fillPivot;

    private void Awake()
    {
        if (rootObj == null)
        {
            Transform hb = transform.Find("HealthBar");
            if (hb != null) rootObj = hb.gameObject;
        }
        if (fillPivot == null && rootObj != null)
        {
            fillPivot = rootObj.transform.Find("FillPivot");
        }
    }

    public void SetHealth(int current, int max, bool showWhenFull = true)
    {
        if (rootObj != null)
        {
            bool visible = current > 0 && (showWhenFull || current < max);
            if (rootObj.activeSelf != visible) rootObj.SetActive(visible);
        }

        if (fillPivot != null)
        {
            float frac = max > 0 ? Mathf.Clamp01((float)current / max) : 0f;
            fillPivot.localScale = new Vector3(frac, 1f, 1f);
        }
    }
}
