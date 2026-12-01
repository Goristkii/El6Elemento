/// <summary>Cualquier objeto al que puedan dañar los proyectiles del jugador (enemigos, jefe...).</summary>
public interface IDanable
{
    void RecibirDanio(int cantidad);
}
