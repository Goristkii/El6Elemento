using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gestor persistente de transiciones de escena con fundido a negro en espacio de pantalla
/// que bloquea la entrada mientras dura la carga para evitar dobles clics o entradas residuales.
/// </summary>
public class SceneTransitionManager : MonoBehaviour
{
    public static SceneTransitionManager Instance { get; private set; }
    public static bool IsAnyTransitioning => Instance != null && Instance.IsTransitioning;

    private Canvas overlayCanvas;
    private CanvasGroup fadeCanvasGroup;
    private Image fadeImage;
    private Coroutine transitionCoroutine;

    public bool IsTransitioning { get; private set; }
    public float CurrentFadeAlpha => fadeCanvasGroup != null ? fadeCanvasGroup.alpha : 0f;
    public bool IsBlockingInput => fadeCanvasGroup != null && fadeCanvasGroup.blocksRaycasts;
    public int CompletedTransitionCount { get; private set; }

    public static SceneTransitionManager EnsureInstance()
    {
        if (Instance != null) return Instance;

        SceneTransitionManager existing = FindAnyObjectByType<SceneTransitionManager>();
        if (existing != null)
        {
            Instance = existing;
            existing.EnsureOverlay();
            return existing;
        }

        GameObject go = new GameObject("SceneTransitionManager");
        return go.AddComponent<SceneTransitionManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureOverlay();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void EnsureOverlay()
    {
        if (overlayCanvas != null && fadeCanvasGroup != null && fadeImage != null) return;

        GameObject canvasGO = new GameObject("TransitionFadeCanvas");
        canvasGO.transform.SetParent(transform, false);

        overlayCanvas = canvasGO.AddComponent<Canvas>();
        overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        overlayCanvas.sortingOrder = 32760;

        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        GameObject panelGO = new GameObject("FadeOverlay");
        panelGO.transform.SetParent(canvasGO.transform, false);

        RectTransform rt = panelGO.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        fadeImage = panelGO.AddComponent<Image>();
        fadeImage.color = Color.black;
        fadeImage.raycastTarget = false;

        fadeCanvasGroup = panelGO.AddComponent<CanvasGroup>();
        fadeCanvasGroup.alpha = 0f;
        fadeCanvasGroup.blocksRaycasts = false;
        fadeCanvasGroup.interactable = false;
    }

    private void SetBlockerActive(bool active)
    {
        if (fadeCanvasGroup != null)
        {
            fadeCanvasGroup.blocksRaycasts = active;
            fadeCanvasGroup.interactable = active;
        }
        if (fadeImage != null)
        {
            fadeImage.raycastTarget = active;
        }
    }

    public bool TransitionToScene(
        string sceneName,
        float delayBeforeFade = 0f,
        float fadeOutDuration = 0.5f,
        float fadeInDuration = 0.5f,
        Action beforeLoad = null,
        Action afterLoad = null)
    {
        if (IsTransitioning || string.IsNullOrEmpty(sceneName)) return false;

        EnsureOverlay();
        IsTransitioning = true;
        if (transitionCoroutine != null) StopCoroutine(transitionCoroutine);
        transitionCoroutine = StartCoroutine(TransitionRoutine(
            sceneName,
            Mathf.Max(0f, delayBeforeFade),
            Mathf.Max(0.01f, fadeOutDuration),
            Mathf.Max(0.01f, fadeInDuration),
            beforeLoad,
            afterLoad));
        return true;
    }

    private IEnumerator TransitionRoutine(
        string sceneName,
        float delayBeforeFade,
        float fadeOutDuration,
        float fadeInDuration,
        Action beforeLoad,
        Action afterLoad)
    {
        if (delayBeforeFade > 0f)
        {
            yield return new WaitForSecondsRealtime(delayBeforeFade);
        }

        SetBlockerActive(true);

        float t = 0f;
        while (t < fadeOutDuration)
        {
            t += Time.unscaledDeltaTime;
            if (fadeCanvasGroup != null) fadeCanvasGroup.alpha = Mathf.Clamp01(t / fadeOutDuration);
            yield return null;
        }
        if (fadeCanvasGroup != null) fadeCanvasGroup.alpha = 1f;

        Time.timeScale = 1f;
        if (BackgroundMusicManager.Instance != null)
        {
            BackgroundMusicManager.Instance.StopMusic();
        }
        beforeLoad?.Invoke();

        AsyncOperation op = SceneManager.LoadSceneAsync(sceneName, LoadSceneMode.Single);
        if (op == null)
        {
            Debug.LogError($"SceneTransitionManager: No se pudo cargar la escena '{sceneName}'.");
            if (fadeCanvasGroup != null) fadeCanvasGroup.alpha = 0f;
            SetBlockerActive(false);
            IsTransitioning = false;
            transitionCoroutine = null;
            yield break;
        }

        while (!op.isDone) yield return null;
        yield return null; // Permite que Awake/Start de la nueva escena se inicialicen antes de aclarar

        afterLoad?.Invoke();

        t = 0f;
        while (t < fadeInDuration)
        {
            t += Time.unscaledDeltaTime;
            if (fadeCanvasGroup != null) fadeCanvasGroup.alpha = 1f - Mathf.Clamp01(t / fadeInDuration);
            yield return null;
        }
        if (fadeCanvasGroup != null) fadeCanvasGroup.alpha = 0f;

        SetBlockerActive(false);
        CompletedTransitionCount++;
        IsTransitioning = false;
        transitionCoroutine = null;
    }
}
