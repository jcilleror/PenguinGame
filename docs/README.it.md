[![English](https://img.shields.io/badge/English-README-blue?style=for-the-badge)](../README.md)
[![Español](https://img.shields.io/badge/Espa%C3%B1ol-README-red?style=for-the-badge)](README.es.md)
[![Français](https://img.shields.io/badge/Fran%C3%A7ais-README-blue?style=for-the-badge)](README.fr.md)
[![Deutsch](https://img.shields.io/badge/Deutsch-README-black?style=for-the-badge)](README.de.md)
[![Italiano](https://img.shields.io/badge/Italiano-README-green?style=for-the-badge)](README.it.md)

# Give Me Your Meal

**Nome del repository/progetto:** `PenguinGame`.

Un progetto di gioco Unity in rete con pinguini, una lobby multigiocatore, scommesse sui tornei e scene di minigiochi di parkour e hockey su ghiaccio. Nell’elenco delle scene di build è presente anche una scena di nascondino; le relative regole di gioco attuali sono [DA DEFINIRE: documentare e verificare].

## Dettagli del progetto

| Elemento | Valore |
| --- | --- |
| Unity Editor | `6000.4.8f1` |
| Render pipeline | Universal Render Pipeline (URP), pacchetto `17.4.0` |
| Networking | Netcode for GameObjects `2.13.3`; Unity Services Authentication e Multiplayer |
| Input | Input System `1.19.0` |
| Cinemachine | `3.1.7` |

### Requisiti di sistema

- **Unity Editor:** usare esattamente la versione del progetto, `6000.4.8f1`.
- **Sistemi operativi e hardware minimo:** [DA DEFINIRE: specificare versioni del sistema operativo supportate, CPU, memoria, GPU/API e spazio di archiviazione]. Il repository non dichiara questi requisiti.
- **Gioco online:** le funzioni online di stanze/sessioni richiedono una connessione Internet e una configurazione funzionante di Unity Gaming Services. La verifica dell’ambiente dei servizi e della configurazione Authentication/Relay per il deployment è [DA DEFINIRE].
- **Piattaforme di build:** [DA DEFINIRE: indicare le piattaforme testate]. In `Builds/` sono presenti build Windows, ma questo non determina da solo la matrice delle piattaforme supportate o testate.

## Funzionalità e scene

- **`Lobby`** — creazione e accesso a stanze multigiocatore tramite sessioni Unity Gaming Services e Relay.
- **`MGparkour`** — gara di parkour con ostacoli mobili/a impatto e un trigger di arrivo.
- **`MGiceHockey`** — hockey su ghiaccio a squadre con flusso partita e punteggio in rete, puck, porte e belly-dash del pinguino.
- **`MGhideAndSike`** — scena inclusa in Build Settings; i dettagli del gameplay sono [DA DEFINIRE].
- **Scommesse sui tornei** — il sistema condiviso supporta scommesse individuali o di squadra, usando pesci come saldo di gioco.

## Clonare, aprire e compilare

1. Clonare il repository:

   ```bash
   git clone https://github.com/jcilleror/PenguinGame.git
   ```

2. In Unity Hub, scegliere **Add** / **Open**, selezionare la cartella clonata e aprirla con Unity Editor `6000.4.8f1`. Attendere che Unity risolva i pacchetti da `Packages/manifest.json` e importi gli asset.
3. Aprire **File > Build Profiles** (o la finestra di build equivalente nella propria installazione di Unity), selezionare la piattaforma desiderata e verificare che l’elenco delle scene abilitate includa `Assets/Scenes/Lobby.unity`, `Assets/Scenes/MGparkour.unity`, `Assets/Scenes/MGiceHockey.unity` e `Assets/Scenes/MGhideAndSike.unity`.
4. Selezionare **Build** o **Build and Run**. Verificare l’ambiente Unity Gaming Services e la configurazione Authentication/Relay prima di testare le sessioni online. La piattaforma di build testata è [DA DEFINIRE].

Per provare il gioco nell’Editor, aprire `Assets/Scenes/Lobby.unity` e premere **Play**. Un test online completo richiede anche la configurazione appropriata di Unity Services e un secondo client connesso.

## Comandi

| Azione | Tastiera e mouse | Gamepad |
| --- | --- | --- |
| Movimento | `W`, `A`, `S`, `D` o tasti freccia | Stick sinistro |
| Visuale | Movimento del mouse | Stick destro |
| Salto | `Space` | Pulsante frontale sud |
| Colpo d’ala (slap) | `E` (associato anche a `Enter`) | Pulsante frontale ovest |
| Belly-dash nell’hockey | Tasto destro del mouse per impostazione predefinita; è possibile configurare un tasto opzionale | [DA DEFINIRE: lo script non configura un’associazione dash per gamepad] |

Lo slap ha un tempo di ricarica, un’area d’impatto frontale e stordisce un avversario valido nelle vicinanze. Gli ostacoli del parkour possono muoversi o respingere i giocatori. Nell’hockey, i giocatori usano il puck e segnano per la propria squadra. Il sistema del torneo apre una fase di scommesse tra i turni configurati; scommesse e risultati modificano il saldo dei pesci.

## Immagini

Questi sono i file immagine attualmente presenti nel repository (non sono GIF animate):

| Grafica del progetto | Scena di parkour | Scena di hockey su ghiaccio |
| --- | --- | --- |
| ![Grafica di copertina di PenguinGame](../Assets/images/portada.jpeg) | ![Ambiente di parkour](../Assets/images/parkour.png) | ![Stadio di hockey su ghiaccio](../Assets/images/iceHockey.png) |

## Documentazione interna del codice

I dettagli d’implementazione sono documentati in inglese con commenti XML negli script esistenti in [`Assets/Scripts/`](../Assets/Scripts/). Punti di partenza utili: [`PlayerController`](../Assets/Scripts/PlayerController.cs), [`SceneSpawnManager`](../Assets/Scripts/SceneSpawnManager.cs), [`TournamentBettingManager`](../Assets/Scripts/scoringSystem/TournamentBettingManager.cs), [`ParkourMatchManager`](../Assets/Scripts/parkour/ParkourMatchManager.cs) e [`HockeyScoreManager`](../Assets/Scripts/iceHockey/HockeyScoreManager.cs).

- **Struttura di Assets:** le scene si trovano in `Assets/Scenes/`; gli script di runtime sono organizzati in `Assets/Scripts/` (script condivisi e cartelle `Lobby/`, `parkour/`, `iceHockey/`, `scoringSystem/`). Le immagini sono in `Assets/images/`; prefab, modelli, materiali, animazioni, audio, texture e impostazioni del progetto hanno cartelle dedicate sotto `Assets/`.
- **Flusso delle scene:** `Lobby` crea o raggiunge la sessione online. La barca nella lobby può avviare una scena di minigioco configurata; `TournamentBettingManager` coordina le scommesse e l’avanzamento dei turni, mentre i manager di parkour e hockey gestiscono le rispettive partite. Il catalogo e la rotazione esatta si configurano nell’Inspector.
- **Sistemi principali:** `NetworkManagerBootstrap` inizializza il Network Manager; `SceneSpawnManager` e `PlayerSpawnHandler` assegnano punti di spawn e squadre; `PlayerController` e i manager dei minigiochi gestiscono il gameplay in rete; `TournamentBettingManager` tiene traccia di pesci e scommesse.
- **Convenzioni esistenti:** i campi serializzati e molti riferimenti a scene/UI vengono configurati nell’Inspector; i controlli di autorità e stato della rete sono implementati negli script. Non esiste un documento separato sulle convenzioni del team.

Non sono stati aggiunti file in `docs/interna/`: i commenti nel codice costituiscono il riferimento interno per l’implementazione.

## Licenza

Nel repository non è presente un file `LICENSE`. **Licenza: [DA DEFINIRE — scegliere e aggiungere una licenza prima di ridistribuire il progetto](https://choosealicense.com/).** Fino ad allora, non presumere che il repository sia open source o che la ridistribuzione sia consentita.
