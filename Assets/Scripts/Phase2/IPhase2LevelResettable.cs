/// <summary>
/// Contrato simple para objetos reutilizables de la Fase 2 (cajas, barriles, escaleras)
/// que deben restaurar su estado físico y visual al reiniciar o cambiar de nivel.
/// </summary>
public interface IPhase2LevelResettable
{
    void ResetForLevel();
}
