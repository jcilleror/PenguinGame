[![English](https://img.shields.io/badge/English-README-blue?style=for-the-badge)](README.md)
[![Español](https://img.shields.io/badge/Espa%C3%B1ol-README-red?style=for-the-badge)](docs/README.es.md)
[![Français](https://img.shields.io/badge/Fran%C3%A7ais-README-pink?style=for-the-badge)](docs/README.fr.md)
[![Deutsch](https://img.shields.io/badge/Deutsch-README-black?style=for-the-badge)](docs/README.de.md)
[![Italiano](https://img.shields.io/badge/Italiano-README-green?style=for-the-badge)](docs/README.it.md)

# Give Me Your Meal

**Repository/project name:** `PenguinGame`.

A networked Unity game project about penguins, with a multiplayer lobby, tournament betting, and minigame scenes for parkour and ice hockey. A hide-and-seek scene is also included in the build scene list; its current gameplay rules are [PENDING: document and verify].

## Project details

| Item | Value |
| --- | --- |
| Unity Editor | `6000.4.8f1` |
| Render pipeline | Universal Render Pipeline (URP), package `17.4.0` |
| Networking | Netcode for GameObjects `2.13.3`; Unity Services Authentication and Multiplayer |
| Input | Input System `1.19.0` |
| Cinemachine | `3.1.7` |

### System requirements

- **Unity Editor:** use the exact project version, `6000.4.8f1`.
- **Operating systems and minimum hardware:** [PENDING: specify supported OS versions, CPU, memory, GPU/API, and storage]. These requirements are not declared in the repository.
- **Online play:** an internet connection and working Unity Gaming Services configuration are required for online room/session features. Verify the service environment, Authentication, and Relay setup for the deployment [PENDING].
- **Build targets:** [PENDING: list tested target platforms]. The project includes Windows build output under `Builds/`, but that alone does not establish the supported or tested platform matrix.

## Features and scenes

- **`Lobby`** — multiplayer room creation and joining through Unity Gaming Services sessions and Relay.
- **`MGparkour`** — a parkour race with moving/knockback obstacles and a finish trigger.
- **`MGiceHockey`** — team ice hockey with a networked score/match flow, puck, goals, and a penguin belly-dash.
- **`MGhideAndSike`** — scene included in Build Settings; gameplay details are [PENDING].
- **Tournament betting** — the shared tournament system supports individual or team bets using fish as the in-game balance.

## Clone, open, and build

1. Clone the repository:

   ```bash
   git clone https://github.com/jcilleror/PenguinGame.git
   ```

2. In Unity Hub, choose **Add** / **Open**, select the cloned project folder, and open it with Unity Editor `6000.4.8f1`. Allow Unity to resolve packages from `Packages/manifest.json` and import the assets.
3. Open **File > Build Profiles** (or the equivalent build window for your Unity installation), select the intended platform, and verify that the enabled scene list contains `Assets/Scenes/Lobby.unity`, `Assets/Scenes/MGparkour.unity`, `Assets/Scenes/MGiceHockey.unity`, and `Assets/Scenes/MGhideAndSike.unity`.
4. Use **Build** or **Build and Run**. Verify the Unity Gaming Services environment, Authentication, and Relay setup before testing online sessions. The tested build target is [PENDING].

To test from the Editor, open `Assets/Scenes/Lobby.unity` and press **Play**. A complete online test also requires the appropriate Unity Services setup and a second connected client.

## Controls

| Action | Keyboard and mouse | Gamepad |
| --- | --- | --- |
| Move | `W`, `A`, `S`, `D` or arrow keys | Left stick |
| Look | Mouse movement | Right stick |
| Jump | `Space` | South face button |
| Slap attack | `E` (also bound to `Enter`) | West face button |
| Ice-hockey belly-dash | Right mouse button by default; an optional keyboard key can be configured | [PENDING: no gamepad dash binding is configured in the script] |

The slap has a cooldown, a forward-facing hit area, and stuns a valid nearby opponent. Parkour obstacles can move or knock players back. In ice hockey, players use the puck and goals to score for their team. The tournament system opens a betting phase between configured rounds; betting and match results affect fish balances.

## Screenshots

These are the image assets currently present in the repository (not animated GIFs):

| Project artwork | Parkour scene | Ice-hockey scene |
| --- | --- | --- |
| ![PenguinGame cover artwork](Assets/images/portada.jpeg) | ![Parkour environment](Assets/images/parkour.png) | ![Ice-hockey stadium](Assets/images/iceHockey.png) |

## Internal code documentation

Implementation details are documented in English XML comments in the existing scripts under [`Assets/Scripts/`](Assets/Scripts/). Useful entry points include [`PlayerController`](Assets/Scripts/PlayerController.cs), [`SceneSpawnManager`](Assets/Scripts/SceneSpawnManager.cs), [`TournamentBettingManager`](Assets/Scripts/scoringSystem/TournamentBettingManager.cs), [`ParkourMatchManager`](Assets/Scripts/parkour/ParkourMatchManager.cs), and [`HockeyScoreManager`](Assets/Scripts/iceHockey/HockeyScoreManager.cs).

- **Asset layout:** scenes live in `Assets/Scenes/`; runtime scripts are grouped under `Assets/Scripts/` (shared scripts plus `Lobby/`, `parkour/`, `iceHockey/`, and `scoringSystem/`). Art is in `Assets/images/`; prefabs, models, materials, animations, audio, textures, and project settings have their own folders under `Assets/`.
- **Scene flow:** `Lobby` creates/joins the online session. The lobby boat can start a configured minigame scene; `TournamentBettingManager` coordinates betting and round progression, while the parkour and hockey match managers run their respective matches. The scene catalog and exact rotation are configured in the Inspector.
- **Key systems:** `NetworkManagerBootstrap` initializes the network manager; spawn/team assignment is handled by `SceneSpawnManager` and `PlayerSpawnHandler`; `PlayerController` and the minigame managers handle networked gameplay; `TournamentBettingManager` tracks fish and bets.
- **Existing conventions:** serialized fields and many scene/UI references are configured in the Inspector, and networking ownership/state checks are implemented in the scripts. There is no separate team-conventions document.

No files were added under `docs/interna/`, so the code comments are the internal implementation reference.

## License

No `LICENSE` file is present. **License: [PENDING — choose and add a license before redistributing this project](https://choosealicense.com/).** Until then, do not assume that the repository is open-source or that redistribution is permitted.
