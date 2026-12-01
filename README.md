# El Sexto Elemento

Proyecto académico de videojuego 2D en Unity. Incluye una primera fase de disparos y una segunda fase de plataformas con combate por turnos.

## Abrir el proyecto

1. Instalar **Unity 6000.6.2f1** mediante Unity Hub.
2. Clonar el repositorio con Git. Los sprites, fondos y archivos de audio están incluidos:

   ```bash
   git clone https://github.com/Goristkii/El6Elemento.git
   cd El6Elemento
   ```

3. En Unity Hub, usar **Add project from disk** y seleccionar la carpeta clonada. Esperar a que Unity importe los recursos y paquetes.
4. Abrir `Assets/Scenes/MainMenu.unity` y pulsar Play. Esta escena también figura primero en Build Settings.

No hace falta descargar `Library`, `Temp` ni `Builds`: Unity genera esos directorios al abrir o compilar el proyecto.

## Escenas y controles

| Escena | Contenido | Controles principales |
| --- | --- | --- |
| `MainMenu.unity` | Nueva partida, salir y acceso de desarrollo | Ratón |
| `NaveShooting.unity` | Primera fase, disparos | WASD, Espacio para disparar, Shift izquierdo para el dash |
| `Plataformer.unity` | Segunda fase, cuatro niveles y jefe Zorg | Ratón para elegir acciones y objetivos, M para ver el mapa completo, botón **Terminar turno** |

**Escape** abre la pausa durante ambas fases. Las instrucciones aparecen dentro del juego antes de cada fase. En la segunda fase, Corben dispone de **2 PA por turno**: el salto cuesta 0,5 o 1 PA según la distancia; el disparo normal, la marca y el cohete tienen un uso por turno. La marca se desbloquea en el nivel 2 y el cohete en el nivel 3. El nivel 4 incluye a Zorg.

La documentación de las fases y el enunciado académico están en [`Documentacion/`](Documentacion/). El código fuente, las escenas, los ajustes de importación (`.meta`), los paquetes y `ProjectSettings` forman parte del repositorio.
