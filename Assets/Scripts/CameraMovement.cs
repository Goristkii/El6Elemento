using UnityEngine;

public class CameraMovement : MonoBehaviour
{
    [SerializeField] private float movingSpeed = 1f;
    [Tooltip("Al completarse todas las oleadas la cámara frena suavemente (llega el jefe / planeta).")]
    [SerializeField] private bool detenerAlCompletarNivel = true;
    [SerializeField] private float suavizadoFrenado = 1.5f;

    private float velocidadActual;

    private void Start()
    {
        velocidadActual = movingSpeed;
    }

    private void Update()
    {
        bool detener = detenerAlCompletarNivel &&
                       GameManager.Instancia != null &&
                       GameManager.Instancia.NivelCompletado;

        float objetivo = detener ? 0f : movingSpeed;
        velocidadActual = Mathf.MoveTowards(velocidadActual, objetivo, suavizadoFrenado * Time.deltaTime);

        transform.position += Vector3.right * velocidadActual * Time.deltaTime;
    }
}
