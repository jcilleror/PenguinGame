[![English](https://img.shields.io/badge/English-README-blue?style=for-the-badge)](../README.md)
[![Español](https://img.shields.io/badge/Espa%C3%B1ol-README-red?style=for-the-badge)](README.es.md)
[![Français](https://img.shields.io/badge/Fran%C3%A7ais-README-blue?style=for-the-badge)](README.fr.md)
[![Deutsch](https://img.shields.io/badge/Deutsch-README-black?style=for-the-badge)](README.de.md)
[![Italiano](https://img.shields.io/badge/Italiano-README-green?style=for-the-badge)](README.it.md)

# Give Me Your Meal

**Repository-/Projektname:** `PenguinGame`.

Ein vernetztes Unity-Spielprojekt rund um Pinguine mit Multiplayer-Lobby, Turnierwetten sowie Parkour- und Eishockey-Minispiel-Szenen. In der Build-Szenenliste ist außerdem eine Versteckspiel-Szene enthalten; deren aktuelle Spielregeln sind [AUSSTEHEND: dokumentieren und überprüfen].

## Projektdetails

| Eintrag | Wert |
| --- | --- |
| Unity Editor | `6000.4.8f1` |
| Render Pipeline | Universal Render Pipeline (URP), Paket `17.4.0` |
| Networking | Netcode for GameObjects `2.13.3`; Unity Services Authentication und Multiplayer |
| Input | Input System `1.19.0` |
| Cinemachine | `3.1.7` |

### Systemanforderungen

- **Unity Editor:** exakt die Projektversion `6000.4.8f1` verwenden.
- **Betriebssysteme und Mindesthardware:** [AUSSTEHEND: unterstützte Betriebssystemversionen, CPU, Arbeitsspeicher, GPU/API und Speicherbedarf angeben]. Das Repository enthält diese Angaben nicht.
- **Online-Spiel:** Für Online-Räume und -Sessions sind eine Internetverbindung und eine funktionierende Unity-Gaming-Services-Konfiguration erforderlich. Die Überprüfung der Service-Umgebung sowie von Authentication und Relay für das Deployment steht noch aus [AUSSTEHEND].
- **Build-Ziele:** [AUSSTEHEND: getestete Plattformen aufführen]. Im Verzeichnis `Builds/` liegen Windows-Builds; daraus lässt sich jedoch keine unterstützte oder getestete Plattformmatrix ableiten.

## Funktionen und Szenen

- **`Lobby`** — Multiplayer-Räume über Unity-Gaming-Services-Sessions und Relay erstellen und ihnen beitreten.
- **`MGparkour`** — Parkour-Rennen mit beweglichen/rückstoßenden Hindernissen und einem Ziellinien-Trigger.
- **`MGiceHockey`** — vernetzter Team-Eishockey-Spielablauf mit Punktestand, Puck, Toren und einem Pinguin-Belly-Dash.
- **`MGhideAndSike`** — in Build Settings enthaltene Szene; Gameplay-Details sind [AUSSTEHEND].
- **Turnierwetten** — das gemeinsame Turniersystem unterstützt Einzel- und Teamwetten mit Fischen als Spielwährung.

## Klonen, öffnen und bauen

1. Repository klonen:

   ```bash
   git clone https://github.com/jcilleror/PenguinGame.git
   ```

2. In Unity Hub **Add** / **Open** wählen, den geklonten Projektordner auswählen und mit Unity Editor `6000.4.8f1` öffnen. Unity die Pakete aus `Packages/manifest.json` auflösen und die Assets importieren lassen.
3. **File > Build Profiles** (oder das entsprechende Build-Fenster der installierten Unity-Version) öffnen, die gewünschte Plattform wählen und prüfen, dass die aktivierten Szenen `Assets/Scenes/Lobby.unity`, `Assets/Scenes/MGparkour.unity`, `Assets/Scenes/MGiceHockey.unity` und `Assets/Scenes/MGhideAndSike.unity` enthalten.
4. **Build** oder **Build and Run** wählen. Die Unity-Gaming-Services-Umgebung sowie Authentication und Relay vor dem Testen von Online-Sessions überprüfen. Die getestete Build-Plattform ist [AUSSTEHEND].

Für einen Editor-Test `Assets/Scenes/Lobby.unity` öffnen und **Play** drücken. Ein vollständiger Online-Test benötigt außerdem die passende Unity-Services-Konfiguration und einen zweiten verbundenen Client.

## Steuerung

| Aktion | Tastatur und Maus | Gamepad |
| --- | --- | --- |
| Bewegen | `W`, `A`, `S`, `D` oder Pfeiltasten | Linker Stick |
| Umschauen | Mausbewegung | Rechter Stick |
| Springen | `Space` | Südliche Aktionstaste |
| Flossenschlag (Slap) | `E` (auch auf `Enter` gelegt) | Westliche Aktionstaste |
| Eishockey-Belly-Dash | Standardmäßig rechte Maustaste; eine optionale Taste kann konfiguriert werden | [AUSSTEHEND: Im Script ist keine Gamepad-Dash-Belegung konfiguriert] |

Der Slap hat eine Abklingzeit, einen nach vorn gerichteten Trefferbereich und betäubt einen gültigen Gegner in der Nähe. Parkour-Hindernisse können sich bewegen oder Spieler zurückstoßen. Beim Eishockey spielen die Spieler mit dem Puck und erzielen Tore für ihr Team. Das Turniersystem öffnet zwischen den konfigurierten Runden eine Wettphase; Wetten und Spielergebnisse verändern den Fischbestand.

## Screenshots

Dies sind die aktuell im Repository vorhandenen Bilddateien (keine animierten GIFs):

| Projektgrafik | Parkour-Szene | Eishockey-Szene |
| --- | --- | --- |
| ![PenguinGame-Titelgrafik](../Assets/images/portada.jpeg) | ![Parkour-Umgebung](../Assets/images/parkour.png) | ![Eishockeystadion](../Assets/images/iceHockey.png) |

## Interne Codedokumentation

Implementierungsdetails sind auf Englisch in XML-Kommentaren der vorhandenen Scripts unter [`Assets/Scripts/`](../Assets/Scripts/) dokumentiert. Nützliche Einstiegspunkte: [`PlayerController`](../Assets/Scripts/PlayerController.cs), [`SceneSpawnManager`](../Assets/Scripts/SceneSpawnManager.cs), [`TournamentBettingManager`](../Assets/Scripts/scoringSystem/TournamentBettingManager.cs), [`ParkourMatchManager`](../Assets/Scripts/parkour/ParkourMatchManager.cs) und [`HockeyScoreManager`](../Assets/Scripts/iceHockey/HockeyScoreManager.cs).

- **Assets-Struktur:** Szenen liegen unter `Assets/Scenes/`; Laufzeit-Scripts sind unter `Assets/Scripts/` gruppiert (gemeinsame Scripts sowie `Lobby/`, `parkour/`, `iceHockey/`, `scoringSystem/`). Grafiken liegen unter `Assets/images/`; Prefabs, Modelle, Materialien, Animationen, Audio, Texturen und Projekteinstellungen befinden sich in eigenen Unterordnern von `Assets/`.
- **Szenenablauf:** `Lobby` erstellt die Online-Session oder tritt ihr bei. Das Lobby-Boot kann eine konfigurierte Minispiel-Szene starten; `TournamentBettingManager` koordiniert Wetten und Rundenfortschritt, während die Parkour- und Hockey-Matchmanager ihre jeweiligen Spiele ausführen. Katalog und genaue Reihenfolge werden im Inspector konfiguriert.
- **Zentrale Systeme:** `NetworkManagerBootstrap` initialisiert den Network Manager; `SceneSpawnManager` und `PlayerSpawnHandler` weisen Spawnpunkte und Teams zu; `PlayerController` und die Minispielmanager steuern das vernetzte Gameplay; `TournamentBettingManager` verwaltet Fischbestände und Wetten.
- **Bestehende Konventionen:** Serialisierte Felder und viele Szenen-/UI-Referenzen werden im Inspector konfiguriert; Prüfungen von Netzwerkautorität und -zustand sind in den Scripts implementiert. Ein separates Dokument zu Teamkonventionen gibt es nicht.

Unter `docs/interna/` wurden keine Dateien angelegt; die Codekommentare dienen als interne Implementierungsreferenz.

## Lizenz

Das Repository enthält keine `LICENSE`-Datei. **Lizenz: [AUSSTEHEND — vor einer Weitergabe eine Lizenz auswählen und hinzufügen](https://choosealicense.com/).** Bis dahin darf weder von einer Open-Source-Lizenz noch von einer erlaubten Weitergabe ausgegangen werden.
