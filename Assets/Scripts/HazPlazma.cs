using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Haz horizontal de Plazma en espacio de mundo (desacoplado de la nave).
/// Mantiene la Y fija al disparar, aplica daño perforante único durante su fase activa
/// (con el límite derecho del hitbox recortado exactamente al borde derecho de la cámara)
/// y se desvanece rápidamente antes de destruirse, incluso si el jugador muere o se reinicia.
/// </summary>
public class HazPlazma : MonoBehaviour
{
    public void Iniciar(
        Vector3 origenMundo,
        float grosor,
        float duracionFade,
        float duracionActiva,
        int danio,
        Camera camara,
        Sprite spriteHaz,
        int sortingOrder,
        Action alTerminar = null)
    {
        StartCoroutine(RutinaHaz(
            origenMundo,
            grosor,
            Mathf.Max(0.05f, duracionFade),
            Mathf.Clamp(duracionActiva, 0f, Mathf.Max(0.05f, duracionFade)),
            danio,
            camara,
            spriteHaz,
            sortingOrder,
            alTerminar));
    }

    private IEnumerator RutinaHaz(
        Vector3 origen,
        float grosor,
        float duracionFade,
        float duracionActiva,
        int danio,
        Camera camara,
        Sprite spriteHaz,
        int sortingOrder,
        Action alTerminar)
    {
        float xDerechaInicial = ObtenerBordeDerechoCamara(camara, origen.x + 20f);
        float largoVisual = Mathf.Max(1f, (xDerechaInicial + 1.5f) - origen.x);

        transform.position = new Vector3(origen.x + largoVisual * 0.5f, origen.y, 0f);
        transform.localScale = new Vector3(largoVisual, grosor, 1f);

        SpriteRenderer srExt = gameObject.AddComponent<SpriteRenderer>();
        srExt.sprite = spriteHaz;
        srExt.sortingOrder = sortingOrder;
        Color colorInicialExt = new Color(0.15f, 0.95f, 1f, 0.9f);
        srExt.color = colorInicialExt;

        // Núcleo blanco interior para dar aspecto de láser intenso
        GameObject nucleoGO = new GameObject("Nucleo");
        nucleoGO.transform.SetParent(transform, false);
        nucleoGO.transform.localScale = new Vector3(1f, 0.4f, 1f);
        SpriteRenderer srInt = nucleoGO.AddComponent<SpriteRenderer>();
        srInt.sprite = spriteHaz;
        srInt.sortingOrder = sortingOrder + 1;
        Color colorInicialInt = new Color(0.9f, 1f, 1f, 1f);
        srInt.color = colorInicialInt;

        HashSet<IDanable> golpeados = new HashSet<IDanable>();

        // Comprobación inmediata en el frame de disparo (recortada al borde derecho del viewport)
        AplicarDanioEnPantalla(origen, grosor, danio, camara, golpeados);

        float t = 0f;
        while (t < duracionFade)
        {
            t += Time.deltaTime;

            // Durante la fase visible del núcleo, seguimos detectando enemigos que entren en el haz
            // reutilizando el mismo HashSet para garantizar un único golpe por enemigo.
            if (t <= duracionActiva)
            {
                AplicarDanioEnPantalla(origen, grosor, danio, camara, golpeados);
            }

            float k = 1f - Mathf.Clamp01(t / duracionFade);

            Color cExt = colorInicialExt;
            cExt.a = colorInicialExt.a * k;
            srExt.color = cExt;

            Color cInt = colorInicialInt;
            cInt.a = colorInicialInt.a * k;
            srInt.color = cInt;

            transform.localScale = new Vector3(largoVisual, grosor * Mathf.Lerp(0.25f, 1f, k), 1f);
            yield return null;
        }

        alTerminar?.Invoke();
        Destroy(gameObject);
    }

    private static void AplicarDanioEnPantalla(
        Vector3 origen,
        float grosor,
        int danio,
        Camera camara,
        HashSet<IDanable> golpeados)
    {
        float xDerechaCamara = ObtenerBordeDerechoCamara(camara, origen.x + 20f);
        float largoHitbox = xDerechaCamara - origen.x;
        if (largoHitbox <= 0.01f) return;

        Vector2 centroHitbox = new Vector2(origen.x + largoHitbox * 0.5f, origen.y);
        Collider2D[] impactos = Physics2D.OverlapBoxAll(centroHitbox, new Vector2(largoHitbox, grosor), 0f);
        foreach (Collider2D col in impactos)
        {
            if (col == null || !col.CompareTag("Enemigo")) continue;
            IDanable danable = col.GetComponentInParent<IDanable>();
            if (danable != null && golpeados.Add(danable))
            {
                danable.RecibirDanio(danio);
            }
        }
    }

    private static float ObtenerBordeDerechoCamara(Camera camara, float fallback)
    {
        if (camara == null) return fallback;
        return camara.ViewportToWorldPoint(new Vector3(1f, 0.5f, -camara.transform.position.z)).x;
    }
}
