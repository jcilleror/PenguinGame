[![English](https://img.shields.io/badge/English-README-blue?style=for-the-badge)](../README.md)
[![Español](https://img.shields.io/badge/Espa%C3%B1ol-README-red?style=for-the-badge)](README.es.md)
[![Français](https://img.shields.io/badge/Fran%C3%A7ais-README-blue?style=for-the-badge)](README.fr.md)
[![Deutsch](https://img.shields.io/badge/Deutsch-README-black?style=for-the-badge)](README.de.md)
[![Italiano](https://img.shields.io/badge/Italiano-README-green?style=for-the-badge)](README.it.md)

# Give Me Your Meal

**Nombre del repositorio/proyecto:** `PenguinGame`.

Proyecto de Unity multijugador en red protagonizado por pingüinos, con lobby, apuestas de torneo y minijuegos de parkour y hockey sobre hielo. La lista de escenas de compilación también incluye una escena de escondite; sus reglas actuales están [PENDIENTES: documentar y verificar].

## Detalles del proyecto

| Elemento | Valor |
| --- | --- |
| Unity Editor | `6000.4.8f1` |
| Render pipeline | Universal Render Pipeline (URP), paquete `17.4.0` |
| Networking | Netcode for GameObjects `2.13.3`; Unity Services Authentication y Multiplayer |
| Input | Input System `1.19.0` |
| Cinemachine | `3.1.7` |

### Requisitos del sistema

- **Unity Editor:** usa exactamente la versión `6000.4.8f1`.
- **Sistemas operativos y hardware mínimo:** [PENDIENTE: indicar versiones compatibles de SO, CPU, memoria, GPU/API y almacenamiento]. El repositorio no especifica estos requisitos.
- **Juego en línea:** las funciones de salas/sesiones en línea requieren conexión a Internet y una configuración válida de Unity Gaming Services. La verificación del entorno de servicios y de Authentication/Relay para el despliegue está [PENDIENTE].
- **Plataformas de compilación:** [PENDIENTE: enumerar plataformas probadas]. Hay compilaciones de Windows en `Builds/`, pero eso no basta para determinar la matriz de plataformas compatibles o probadas.

## Funciones y escenas

- **`Lobby`** — creación y unión a salas multijugador mediante sesiones de Unity Gaming Services y Relay.
- **`MGparkour`** — carrera de parkour con obstáculos móviles/de impacto y un trigger de meta.
- **`MGiceHockey`** — hockey sobre hielo por equipos con flujo de partido y marcador en red, puck, porterías y belly-dash de pingüino.
- **`MGhideAndSike`** — escena incluida en Build Settings; los detalles de juego están [PENDIENTES].
- **Apuestas de torneo** — el sistema compartido permite apuestas individuales o por equipos usando peces como saldo del juego.

## Clonar, abrir y compilar

1. Clona el repositorio:

   ```bash
   git clone https://github.com/jcilleror/PenguinGame.git
   ```

2. En Unity Hub, selecciona **Add** / **Open**, elige la carpeta clonada y ábrela con Unity Editor `6000.4.8f1`. Espera a que Unity resuelva los paquetes de `Packages/manifest.json` e importe los recursos.
3. Abre **File > Build Profiles** (o la ventana de compilación equivalente en tu instalación de Unity), selecciona la plataforma deseada y comprueba que la lista de escenas activas contiene `Assets/Scenes/Lobby.unity`, `Assets/Scenes/MGparkour.unity`, `Assets/Scenes/MGiceHockey.unity` y `Assets/Scenes/MGhideAndSike.unity`.
4. Usa **Build** o **Build and Run**. Verifica el entorno de Unity Gaming Services y la configuración de Authentication/Relay antes de probar las sesiones en línea. La plataforma de compilación probada está [PENDIENTE].

Para probar desde el Editor, abre `Assets/Scenes/Lobby.unity` y pulsa **Play**. Una prueba completa en línea también requiere la configuración adecuada de Unity Services y un segundo cliente conectado.

## Controles

| Acción | Teclado y ratón | Gamepad |
| --- | --- | --- |
| Moverse | `W`, `A`, `S`, `D` o flechas | Stick izquierdo |
| Mirar | Movimiento del ratón | Stick derecho |
| Saltar | `Space` | Botón frontal sur |
| Golpe de aleta (slap) | `E` (también asignado a `Enter`) | Botón frontal oeste |
| Belly-dash de hockey | Botón derecho del ratón de forma predeterminada; se puede configurar una tecla opcional | [PENDIENTE: el script no configura una asignación de dash para gamepad] |

El slap tiene enfriamiento, un área de impacto frontal y aturde a un oponente válido que esté cerca. Los obstáculos de parkour pueden moverse o empujar a los jugadores. En hockey, los jugadores manejan el puck y marcan goles para su equipo. El sistema de torneo abre una fase de apuestas entre las rondas configuradas; las apuestas y los resultados afectan al saldo de peces.

## Capturas

Estos son los recursos de imagen presentes actualmente en el repositorio (no hay GIF animados):

| Ilustración del proyecto | Escena de parkour | Escena de hockey sobre hielo |
| --- | --- | --- |
| ![Ilustración de portada de PenguinGame](../Assets/images/portada.jpeg) | ![Entorno de parkour](../Assets/images/parkour.png) | ![Estadio de hockey sobre hielo](../Assets/images/iceHockey.png) |

## Documentación interna del código

Los detalles de implementación están documentados en inglés mediante comentarios XML en los scripts existentes de [`Assets/Scripts/`](../Assets/Scripts/). Puntos de entrada útiles: [`PlayerController`](../Assets/Scripts/PlayerController.cs), [`SceneSpawnManager`](../Assets/Scripts/SceneSpawnManager.cs), [`TournamentBettingManager`](../Assets/Scripts/scoringSystem/TournamentBettingManager.cs), [`ParkourMatchManager`](../Assets/Scripts/parkour/ParkourMatchManager.cs) y [`HockeyScoreManager`](../Assets/Scripts/iceHockey/HockeyScoreManager.cs).

- **Estructura de Assets:** las escenas están en `Assets/Scenes/`; los scripts de ejecución se agrupan en `Assets/Scripts/` (scripts compartidos y `Lobby/`, `parkour/`, `iceHockey/`, `scoringSystem/`). El arte está en `Assets/images/`; prefabs, modelos, materiales, animaciones, audio, texturas y ajustes del proyecto tienen sus propias carpetas bajo `Assets/`.
- **Flujo de escenas:** `Lobby` crea o une la sesión en línea. El barco del lobby puede iniciar una escena de minijuego configurada; `TournamentBettingManager` coordina las apuestas y el avance de ronda, mientras los gestores de parkour y hockey ejecutan sus respectivos partidos. El catálogo y la rotación exacta se configuran en el Inspector.
- **Sistemas clave:** `NetworkManagerBootstrap` inicializa el gestor de red; `SceneSpawnManager` y `PlayerSpawnHandler` asignan apariciones/equipos; `PlayerController` y los gestores de minijuego controlan el gameplay en red; `TournamentBettingManager` registra peces y apuestas.
- **Convenciones existentes:** los campos serializados y muchas referencias de escena/UI se configuran en el Inspector; las comprobaciones de autoridad y estado de red están implementadas en los scripts. No hay un documento separado de convenciones del equipo.

No se han añadido archivos a `docs/interna/`; los comentarios del código son la referencia interna de implementación.

## Licencia

El repositorio no contiene un archivo `LICENSE`. **Licencia: [PENDIENTE — elegir y añadir una licencia antes de redistribuir el proyecto](https://choosealicense.com/).** Hasta entonces, no se debe asumir que el repositorio sea de código abierto ni que se permita su redistribución.
