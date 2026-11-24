using UnityEngine;

/// <summary>Utilidades para efectos visuales temporales.</summary>
public static class Efectos
{
    /// <summary>Instancia un efecto (p. ej. una explosión animada) y lo destruye pasado 'vida' segundos.</summary>
    public static GameObject Crear(GameObject prefab, Vector3 posicion, float vida)
    {
        if (prefab == null) return null;
        GameObject go = Object.Instantiate(prefab, posicion, Quaternion.identity);
        Object.Destroy(go, vida);
        return go;
    }
}
