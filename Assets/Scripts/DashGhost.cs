using System.Collections;
using UnityEngine;

/// <summary>
/// Fantasma o chispa eléctrica en espacio de mundo.
/// Se desvanece hasta alpha 0 y se destruye automáticamente, incluso si el jugador muere o la escena se reinicia.
/// </summary>
public class DashGhost : MonoBehaviour
{
    public void Iniciar(
        Sprite sprite,
        Color colorInicial,
        float duracionFade,
        Material material,
        int sortingLayerID,
        int sortingOrder,
        bool flipX = false,
        bool flipY = false,
        Vector2 velocidad = default,
        float arrastre = 0f,
        float escalaFinalFactor = 1f)
    {
        if (sprite == null)
        {
            Destroy(gameObject);
            return;
        }

        SpriteRenderer sr = gameObject.AddComponent<SpriteRenderer>();
        sr.sprite = sprite;
        sr.color = colorInicial;
        if (material != null) sr.sharedMaterial = material;
        sr.sortingLayerID = sortingLayerID;
        sr.sortingOrder = sortingOrder;
        sr.flipX = flipX;
        sr.flipY = flipY;

        StartCoroutine(RutinaDesvanecer(
            sr,
            colorInicial,
            Mathf.Max(0.02f, duracionFade),
            velocidad,
            arrastre,
            transform.localScale,
            escalaFinalFactor));
    }

    private IEnumerator RutinaDesvanecer(
        SpriteRenderer sr,
        Color colorInicial,
        float duracion,
        Vector2 velocidad,
        float arrastre,
        Vector3 escalaInicial,
        float escalaFinalFactor)
    {
        float t = 0f;
        Vector3 escalaFinal = escalaInicial * escalaFinalFactor;

        while (t < duracion)
        {
            float dt = Time.deltaTime;
            t += dt;

            if (velocidad.sqrMagnitude > 0.0001f)
            {
                transform.position += (Vector3)(velocidad * dt);
                if (arrastre > 0f)
                {
                    velocidad *= Mathf.Exp(-arrastre * dt);
                }
            }

            float k = Mathf.Clamp01(t / duracion);
            if (sr != null)
            {
                Color c = colorInicial;
                c.a = colorInicial.a * (1f - k);
                sr.color = c;
            }

            if (!Mathf.Approximately(escalaFinalFactor, 1f))
            {
                transform.localScale = Vector3.Lerp(escalaInicial, escalaFinal, k);
            }

            yield return null;
        }

        Destroy(gameObject);
    }
}
