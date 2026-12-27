[![English](https://img.shields.io/badge/English-README-blue?style=for-the-badge)](../README.md)
[![Español](https://img.shields.io/badge/Espa%C3%B1ol-README-red?style=for-the-badge)](README.es.md)
[![Français](https://img.shields.io/badge/Fran%C3%A7ais-README-blue?style=for-the-badge)](README.fr.md)
[![Deutsch](https://img.shields.io/badge/Deutsch-README-black?style=for-the-badge)](README.de.md)
[![Italiano](https://img.shields.io/badge/Italiano-README-green?style=for-the-badge)](README.it.md)

# Give Me Your Meal

**Nom du dépôt/projet :** `PenguinGame`.

Projet Unity multijoueur mettant en scène des pingouins, avec un lobby, des paris de tournoi et des scènes de mini-jeux de parkour et de hockey sur glace. Une scène de cache-cache figure également dans la liste des scènes de build ; ses règles de jeu actuelles sont [À CONFIRMER : documenter et vérifier].

## Informations sur le projet

| Élément | Valeur |
| --- | --- |
| Unity Editor | `6000.4.8f1` |
| Render pipeline | Universal Render Pipeline (URP), package `17.4.0` |
| Networking | Netcode for GameObjects `2.13.3` ; Unity Services Authentication et Multiplayer |
| Input | Input System `1.19.0` |
| Cinemachine | `3.1.7` |

### Configuration système requise

- **Unity Editor :** utiliser exactement la version `6000.4.8f1`.
- **Systèmes d’exploitation et matériel minimum :** [À CONFIRMER : préciser les versions d’OS prises en charge, le CPU, la mémoire, le GPU/API et l’espace disque]. Le dépôt ne spécifie pas ces exigences.
- **Jeu en ligne :** les fonctions de création/jonction de salles et de sessions nécessitent une connexion Internet et une configuration Unity Gaming Services fonctionnelle. La vérification de l’environnement de services et de la configuration Authentication/Relay pour le déploiement est [À CONFIRMER].
- **Cibles de build :** [À CONFIRMER : lister les plateformes testées]. Des builds Windows existent dans `Builds/`, mais cela ne suffit pas à établir la matrice des plateformes prises en charge ou testées.

## Fonctionnalités et scènes

- **`Lobby`** — création et jonction de salles multijoueur avec les sessions Unity Gaming Services et Relay.
- **`MGparkour`** — course de parkour avec obstacles mobiles/à impact et trigger d’arrivée.
- **`MGiceHockey`** — hockey sur glace en équipes, avec déroulement de match et score réseau, palet, buts et belly-dash du pingouin.
- **`MGhideAndSike`** — scène présente dans les Build Settings ; les détails du gameplay sont [À CONFIRMER].
- **Paris de tournoi** — le système partagé prend en charge les paris individuels ou par équipe, avec des poissons comme monnaie du jeu.

## Cloner, ouvrir et compiler

1. Cloner le dépôt :

   ```bash
   git clone https://github.com/jcilleror/PenguinGame.git
   ```

2. Dans Unity Hub, choisir **Add** / **Open**, sélectionner le dossier cloné et l’ouvrir avec Unity Editor `6000.4.8f1`. Laisser Unity résoudre les packages de `Packages/manifest.json` et importer les ressources.
3. Ouvrir **File > Build Profiles** (ou la fenêtre de build équivalente de votre installation Unity), choisir la plateforme souhaitée et vérifier que la liste des scènes activées contient `Assets/Scenes/Lobby.unity`, `Assets/Scenes/MGparkour.unity`, `Assets/Scenes/MGiceHockey.unity` et `Assets/Scenes/MGhideAndSike.unity`.
4. Lancer **Build** ou **Build and Run**. Vérifier l’environnement Unity Gaming Services et la configuration Authentication/Relay avant de tester les sessions en ligne. La plateforme de build testée est [À CONFIRMER].

Pour tester dans l’Editor, ouvrir `Assets/Scenes/Lobby.unity` puis appuyer sur **Play**. Un test en ligne complet nécessite également une configuration Unity Services adaptée et un deuxième client connecté.

## Commandes

| Action | Clavier et souris | Manette |
| --- | --- | --- |
| Déplacement | `W`, `A`, `S`, `D` ou flèches | Stick gauche |
| Regard | Mouvement de la souris | Stick droit |
| Saut | `Space` | Bouton de façade sud |
| Coup de nageoire (slap) | `E` (également associé à `Enter`) | Bouton de façade ouest |
| Belly-dash de hockey | Bouton droit de la souris par défaut ; une touche clavier facultative peut être configurée | [À CONFIRMER : le script ne définit aucune association de dash pour la manette] |

Le slap possède un temps de recharge, une zone d’impact frontale et étourdit un adversaire valide à proximité. Les obstacles du parkour peuvent se déplacer ou repousser les joueurs. Au hockey, les joueurs manient le palet et marquent pour leur équipe. Le système de tournoi ouvre une phase de paris entre les manches configurées ; les paris et résultats modifient le solde de poissons.

## Captures d’écran

Voici les fichiers image actuellement présents dans le dépôt (il ne s’agit pas de GIF animés) :

| Illustration du projet | Scène de parkour | Scène de hockey sur glace |
| --- | --- | --- |
| ![Illustration de couverture de PenguinGame](../Assets/images/portada.jpeg) | ![Environnement de parkour](../Assets/images/parkour.png) | ![Stade de hockey sur glace](../Assets/images/iceHockey.png) |

## Documentation interne du code

Les détails d’implémentation sont documentés en anglais avec des commentaires XML dans les scripts existants de [`Assets/Scripts/`](../Assets/Scripts/). Points d’entrée utiles : [`PlayerController`](../Assets/Scripts/PlayerController.cs), [`SceneSpawnManager`](../Assets/Scripts/SceneSpawnManager.cs), [`TournamentBettingManager`](../Assets/Scripts/scoringSystem/TournamentBettingManager.cs), [`ParkourMatchManager`](../Assets/Scripts/parkour/ParkourMatchManager.cs) et [`HockeyScoreManager`](../Assets/Scripts/iceHockey/HockeyScoreManager.cs).

- **Organisation des Assets :** les scènes se trouvent dans `Assets/Scenes/` ; les scripts d’exécution sont regroupés dans `Assets/Scripts/` (scripts partagés et dossiers `Lobby/`, `parkour/`, `iceHockey/`, `scoringSystem/`). Les images sont dans `Assets/images/` ; les prefabs, modèles, matériaux, animations, sons, textures et paramètres du projet disposent de leurs propres dossiers sous `Assets/`.
- **Flux des scènes :** `Lobby` crée ou rejoint la session en ligne. Le bateau du lobby peut lancer une scène de mini-jeu configurée ; `TournamentBettingManager` orchestre les paris et la progression des manches, tandis que les gestionnaires de parkour et de hockey exécutent leurs matchs respectifs. Le catalogue et l’ordre exact sont configurés dans l’Inspector.
- **Systèmes clés :** `NetworkManagerBootstrap` initialise le gestionnaire réseau ; `SceneSpawnManager` et `PlayerSpawnHandler` attribuent les apparitions et les équipes ; `PlayerController` et les gestionnaires de mini-jeux pilotent le gameplay réseau ; `TournamentBettingManager` suit les poissons et les paris.
- **Conventions existantes :** les champs sérialisés et de nombreuses références de scène/UI sont configurés dans l’Inspector ; les contrôles d’autorité et d’état réseau sont implémentés dans les scripts. Il n’existe pas de document distinct sur les conventions de l’équipe.

Aucun fichier n’a été ajouté dans `docs/interna/` : les commentaires du code constituent la référence interne d’implémentation.

## Licence

Aucun fichier `LICENSE` n’est présent dans le dépôt. **Licence : [À CONFIRMER — choisir et ajouter une licence avant toute redistribution du projet](https://choosealicense.com/).** D’ici là, ne pas supposer que le dépôt est open source ou que sa redistribution est autorisée.
