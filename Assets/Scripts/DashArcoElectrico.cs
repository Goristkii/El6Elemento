using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Arco eléctrico dentado en espacio de mundo generado con LineRenderer a lo largo de la estela del dash.
/// Se desvanece suavemente a alpha 0 y se autodestruye.
/// </summary>
public class DashArcoElectrico : MonoBehaviour
{
    private LineRenderer lr;
    private Vector3[] puntosLimpios;

    public void Iniciar(
        List<Vector3> puntosBase,
        float amplitudJitter,
        float anchoInicial,
        Color colorInicio,
        Color colorFin,
        float duracionFade,
        Material material,
        int sortingLayerID,
        int sortingOrder)
    {
        if (puntosBase == null || puntosBase.Count < 2)
        {
            Destroy(gameObject);
            return;
        }

        puntosLimpios = SubdividirPuntos(puntosBase, 8);

        lr = gameObject.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.numCapVertices = 0;
        lr.numCornerVertices = 0;
        lr.alignment = LineAlignment.TransformZ;
        lr.textureMode = LineTextureMode.Stretch;
        lr.sortingLayerID = sortingLayerID;
        lr.sortingOrder = sortingOrder;
        if (material != null) lr.sharedMaterial = material;

        lr.positionCount = puntosLimpios.Length;
        AplicarJitter(amplitudJitter);

        StartCoroutine(RutinaDesvanecer(
            Mathf.Max(0.05f, duracionFade),
            anchoInicial,
            colorInicio,
            colorFin,
            amplitudJitter));
    }

    private static Vector3[] SubdividirPuntos(List<Vector3> origen, int segmentosMinimos)
    {
        if (origen.Count >= segmentosMinimos + 1)
        {
            return origen.ToArray();
        }

        Vector3 inicio = origen[0];
        Vector3 fin = origen[origen.Count - 1];
        int totalPuntos = segmentosMinimos + 1;
        Vector3[] resultado = new Vector3[totalPuntos];

        for (int i = 0; i < totalPuntos; i++)
        {
            float t = (float)i / (totalPuntos - 1);
            // Interpola a lo largo de la lista original si tiene puntos intermedios
            if (origen.Count > 2)
            {
                float f = t * (origen.Count - 1);
                int idx = Mathf.Min(origen.Count - 2, Mathf.FloorToInt(f));
                resultado[i] = Vector3.Lerp(origen[idx], origen[idx + 1], f - idx);
            }
            else
            {
                resultado[i] = Vector3.Lerp(inicio, fin, t);
            }
            resultado[i].z = 0f;
        }
        return resultado;
    }

    private void AplicarJitter(float amplitud)
    {
        if (lr == null || puntosLimpios == null) return;

        Vector3 dirTotal = puntosLimpios[puntosLimpios.Length - 1] - puntosLimpios[0];
        Vector2 perp = dirTotal.sqrMagnitude > 0.0001f
            ? new Vector2(-dirTotal.y, dirTotal.x).normalized
            : Vector2.up;

        for (int i = 0; i < puntosLimpios.Length; i++)
        {
            Vector3 p = puntosLimpios[i];
            if (i > 0 && i < puntosLimpios.Length - 1)
            {
                float offset = Random.Range(-amplitud, amplitud);
                p += (Vector3)(perp * offset);
            }
            lr.SetPosition(i, p);
        }
    }

    private IEnumerator RutinaDesvanecer(
        float duracion,
        float anchoInicial,
        Color colorInicio,
        Color colorFin,
        float amplitudJitter)
    {
        float t = 0f;
        float proximoRejitter = 0.055f;
        int rejitterHechos = 0;

        while (t < duracion)
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duracion);

            // 1-2 micro-rejitters durante la primera mitad para un efecto eléctrico vivo
            if (rejitterHechos < 2 && t >= proximoRejitter && k < 0.55f)
            {
                AplicarJitter(amplitudJitter * (1f - k * 0.5f));
                rejitterHechos++;
                proximoRejitter += 0.06f;
            }

            if (lr != null)
            {
                float alpha = 1f - k;
                float ancho = Mathf.Lerp(anchoInicial, 0.008f, k);
                lr.startWidth = ancho;
                lr.endWidth = ancho * 0.7f;

                Gradient grad = new Gradient();
                grad.SetKeys(
                    new[]
                    {
                        new GradientColorKey(colorInicio, 0f),
                        new GradientColorKey(colorFin, 1f)
                    },
                    new[]
                    {
                        new GradientAlphaKey(colorInicio.a * alpha, 0f),
                        new GradientAlphaKey(colorFin.a * alpha * 0.65f, 1f)
                    });
                lr.colorGradient = grad;
            }

            yield return null;
        }

        Destroy(gameObject);
    }
}
