using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>Coordinates the parkour round state, start countdown, finish result, and post-match progression.</summary>
public class ParkourMatchManager : NetworkBehaviour
{
    /// <summary>Gets the active parkour match manager, if one exists.</summary>
    public static ParkourMatchManager Instance { get; private set; }

    /// <summary>Defines the sequential phases of a parkour race.</summary>
    public enum RaceState
    {
        /// <summary>The round is waiting for the betting phase to finish.</summary>
        WaitingForBetting,
        /// <summary>The race start countdown is in progress.</summary>
        Countdown,
        /// <summary>Players are actively racing.</summary>
        Racing,
        /// <summary>A player has finished and the round result is being processed.</summary>
        Finished
    }

    [Header("Parkour Round Settings")]
    [SerializeField] private float postMatchAdvanceDelay = 3.5f;
    [SerializeField] private bool useStartCountdown = true;

    [Header("Optional HUD References (Auto-created if left empty)")]
    [SerializeField] private TextMeshProUGUI statusBannerText;

    private NetworkVariable<RaceState> currentRaceState = new NetworkVariable<RaceState>(RaceState.WaitingForBetting);

    private bool raceStarted = false;
    private bool winnerDeclared = false;
    private bool allClientsFinishedLoadingScene = false;
    private Canvas fallbackCanvas;

    /// <summary>Enforces the singleton instance and ensures a status banner is available.</summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        EnsureBannerUI();
    }

    /// <summary>Uses the assigned status text or creates a fallback screen-space banner.</summary>
    private void EnsureBannerUI()
    {
        if (statusBannerText != null)
        {
            statusBannerText.gameObject.SetActive(false);
            return;
        }

        GameObject canvasObj = new GameObject("ParkourStatusCanvas");
        canvasObj.transform.SetParent(transform);

        fallbackCanvas = canvasObj.AddComponent<Canvas>();
        fallbackCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        fallbackCanvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject textObj = new GameObject("ParkourBannerText");
        textObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rect = textObj.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.1f, 0.72f);
        rect.anchorMax = new Vector2(0.9f, 0.90f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        statusBannerText = textObj.AddComponent<TextMeshProUGUI>();
        statusBannerText.alignment = TextAlignmentOptions.Center;
        statusBannerText.fontSize = 64;
        statusBannerText.fontStyle = FontStyles.Bold;
        statusBannerText.color = Color.white;
        statusBannerText.outlineWidth = 0.25f;
        statusBannerText.outlineColor = new Color(0.05f, 0.12f, 0.25f, 1f);
        statusBannerText.raycastTarget = false;
        statusBannerText.gameObject.SetActive(false);
    }

    /// <summary>Subscribes to replicated race-state and server round events when the network object spawns.</summary>
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        currentRaceState.OnValueChanged += OnRaceStateChanged;

        if (IsServer)
        {
            if (NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoadCompleted;
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay += HandleAllPlayersReadyFromBetting;
            }

            StartCoroutine(InitializeParkourRoundRoutine());
        }
        else
        {
            ApplyCursorState(currentRaceState.Value);
        }
    }

    /// <summary>Removes race-state, scene-load, and betting event subscriptions when the object despawns.</summary>
    public override void OnNetworkDespawn()
    {
        currentRaceState.OnValueChanged -= OnRaceStateChanged;

        if (IsServer)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoadCompleted;
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay -= HandleAllPlayersReadyFromBetting;
            }
        }

        base.OnNetworkDespawn();
    }

    /// <summary>Records that the server has received completion of the network scene-load event.</summary>
    /// <param name="sceneName">The name of the scene that completed loading.</param>
    /// <param name="loadSceneMode">The mode used to load the scene.</param>
    /// <param name="clientsCompleted">Client identifiers that completed loading.</param>
    /// <param name="clientsTimedOut">Client identifiers that timed out while loading.</param>
    private void OnNetworkSceneLoadCompleted(
        string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        if (!IsServer) return;
        allClientsFinishedLoadingScene = true;
    }

    /// <summary>Waits briefly for scene loading, resets players, and starts the race when players are ready.</summary>
    /// <returns>An enumerator that yields while initialization waits for scene loading.</returns>
    private IEnumerator InitializeParkourRoundRoutine()
    {
        float waited = 0f;
        while (!allClientsFinishedLoadingScene && waited < 0.6f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        allClientsFinishedLoadingScene = true;
        yield return null;

        ResetAllPlayersPosition();
        SetAllPlayersMovementLock(false);

        if (TournamentBettingManager.Instance == null)
        {
            StartRaceSequence();
        }
        else if (!TournamentBettingManager.Instance.IsBettingPhaseActive.Value &&
                 TournamentBettingManager.Instance.PlayersData.Count > 0)
        {
            bool allReady = true;
            for (int i = 0; i < TournamentBettingManager.Instance.PlayersData.Count; i++)
            {
                if (!TournamentBettingManager.Instance.PlayersData[i].IsReady)
                {
                    allReady = false;
                    break;
                }
            }

            if (allReady)
            {
                StartRaceSequence();
            }
        }
    }

    /// <summary>Starts the race sequence when the betting manager reports all players ready.</summary>
    private void HandleAllPlayersReadyFromBetting()
    {
        if (!IsServer || raceStarted) return;
        StartRaceSequence();
    }

    /// <summary>Guards against duplicate starts and launches the parkour countdown on the server.</summary>
    private void StartRaceSequence()
    {
        if (!IsServer || raceStarted) return;
        raceStarted = true;
        StartCoroutine(ParkourStartCountdownRoutine());
    }

    /// <summary>Displays the optional start countdown, transitions into racing, and unlocks player movement.</summary>
    /// <returns>An enumerator that yields during countdown and banner timing.</returns>
    private IEnumerator ParkourStartCountdownRoutine()
    {
        currentRaceState.Value = RaceState.Countdown;
        ResetAllPlayersPosition();
        SetAllPlayersMovementLock(false);

        if (useStartCountdown)
        {
            yield return new WaitForSeconds(0.35f);
            ShowBannerClientRpc("3");
            yield return new WaitForSeconds(1f);
            ShowBannerClientRpc("2");
            yield return new WaitForSeconds(1f);
            ShowBannerClientRpc("1");
            yield return new WaitForSeconds(1f);
        }

        ShowBannerClientRpc("GO!");
        currentRaceState.Value = RaceState.Racing;
        SetAllPlayersMovementLock(true);

        yield return new WaitForSeconds(0.9f);
        if (!winnerDeclared)
        {
            HideBannerClientRpc();
        }
    }

    /// <summary>Declares the first finisher as the winner and schedules progression to the next round.</summary>
    /// <param name="winnerClientId">The network client identifier of the player who finished first.</param>
    public void RegisterFirstPlayerToFinish(ulong winnerClientId)
    {
        if (!IsServer || winnerDeclared) return;
        if (currentRaceState.Value != RaceState.Racing) return;

        winnerDeclared = true;
        currentRaceState.Value = RaceState.Finished;

        SetAllPlayersMovementLock(false);

        string winnerName = $"PLAYER {winnerClientId}";
        if (TournamentBettingManager.Instance != null)
        {
            if (TournamentBettingManager.Instance.TryGetPlayerData(winnerClientId, out PlayerFishData data) &&
                !string.IsNullOrWhiteSpace(data.PlayerName.ToString()))
            {
                winnerName = data.PlayerName.ToString();
            }

            TournamentBettingManager.Instance.ResolveIndividualMinigame(winnerClientId);
        }

        ShowBannerClientRpc($"{winnerName.ToUpperInvariant()} FINISHED FIRST!");
        StartCoroutine(PostParkourAdvanceRoutine());
    }

    /// <summary>Waits for the result display duration, hides the banner, and advances the tournament round.</summary>
    /// <returns>An enumerator that yields until the post-match delay has elapsed.</returns>
    private IEnumerator PostParkourAdvanceRoutine()
    {
        yield return new WaitForSeconds(postMatchAdvanceDelay);
        HideBannerClientRpc();

        if (TournamentBettingManager.Instance != null)
        {
            TournamentBettingManager.Instance.AdvanceToNextRound();
        }
    }

    /// <summary>Updates local cursor behavior when the replicated race state changes.</summary>
    /// <param name="previousState">The race state before the change.</param>
    /// <param name="newState">The new race state.</param>
    private void OnRaceStateChanged(RaceState previousState, RaceState newState)
    {
        ApplyCursorState(newState);
    }

    /// <summary>Locks the cursor during racing and makes it visible after a race finishes.</summary>
    /// <param name="state">The race state used to determine cursor behavior.</param>
    private void ApplyCursorState(RaceState state)
    {
        if (state == RaceState.Racing)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else if (state == RaceState.Finished)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    /// <summary>Displays the supplied status message on each client.</summary>
    /// <param name="message">The text to display in the status banner.</param>
    [ClientRpc]
    private void ShowBannerClientRpc(string message)
    {
        if (statusBannerText == null) return;
        statusBannerText.text = message;
        statusBannerText.gameObject.SetActive(true);
    }

    /// <summary>Hides the status banner on each client.</summary>
    [ClientRpc]
    private void HideBannerClientRpc()
    {
        if (statusBannerText != null)
        {
            statusBannerText.gameObject.SetActive(false);
        }
    }

    /// <summary>Enables or disables movement for every player spawn handler found in the scene.</summary>
    /// <param name="canMove"><see langword="true"/> to allow movement; otherwise, <see langword="false"/>.</param>
    private void SetAllPlayersMovementLock(bool canMove)
    {
        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler player in players)
        {
            if (player != null)
            {
                player.SetMovementEnabled(canMove);
            }
        }
    }

    /// <summary>Ensures spawned players have spawn assignments and returns them to safe assigned positions.</summary>
    private void ResetAllPlayersPosition()
    {
        if (!IsServer) return;

        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler player in players)
        {
            if (player == null || !player.IsSpawned) continue;

            if (SceneSpawnManager.Instance != null && !player.HasSpawnAssignment)
            {
                SceneSpawnManager.Instance.AssignSpawnToPlayer(player);
            }

            if (SceneSpawnManager.Instance != null &&
                player.HasSpawnAssignment &&
                SceneSpawnManager.Instance.TryGetSafeSpawnTransform(player.AssignedSpawnIndex, out Vector3 safePos, out Quaternion safeRot))
            {
                player.Teleport(safePos, safeRot);
            }
            else
            {
                player.ResetToSpawn();
            }
        }
    }
}