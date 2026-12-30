using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Coordinates hockey match state, scoring, player setup, announcements, and match progression.
/// </summary>
public class HockeyScoreManager : NetworkBehaviour
{
    /// <summary>Gets the active score manager instance, if one has been initialized.</summary>
    public static HockeyScoreManager Instance { get; private set; }

    /// <summary>Identifies the current phase of a hockey match.</summary>
    public enum MatchState
    {
        /// <summary>The match is waiting for the required number of players.</summary>
        WaitingForPlayers,
        /// <summary>The start or restart countdown is in progress.</summary>
        Countdown,
        /// <summary>The match is actively being played.</summary>
        Playing,
        /// <summary>A goal has been scored and the post-goal sequence is in progress.</summary>
        GoalScored,
        /// <summary>A team has won and the match is over.</summary>
        GameOver
    }

    /// <summary>Identifies the image announcement to display to match clients.</summary>
    public enum AnnouncementType : byte
    {
        /// <summary>Display no announcement.</summary>
        None = 0,
        /// <summary>Display the number three in the countdown.</summary>
        Count3 = 1,
        /// <summary>Display the number two in the countdown.</summary>
        Count2 = 2,
        /// <summary>Display the number one in the countdown.</summary>
        Count1 = 3,
        /// <summary>Display the match-start announcement.</summary>
        Start = 4,
        /// <summary>Display the resume-play announcement.</summary>
        Go = 5,
        /// <summary>Display the announcement for a goal by Team A.</summary>
        GoalTeamA = 6,
        /// <summary>Display the announcement for a goal by Team B.</summary>
        GoalTeamB = 7
    }

    /// <summary>The number of goals required to win the match.</summary>
    [Header("Match Rules")]
    [SerializeField]
    private int goalsToWin = 2;
    /// <summary>The minimum number of connected players required to start the match.</summary>
    [SerializeField]
    private int requiredPlayersToStart = 2;
    /// <summary>The maximum number of players assigned to each team.</summary>
    [SerializeField]
    private int maxPlayersPerTeam = 4;
    /// <summary>The delay, in seconds, before advancing after the match ends.</summary>
    [SerializeField]
    private float postMatchAdvanceDelay = 3.5f;

    /// <summary>The text element displaying the two team scores.</summary>
    [Header("Scoreboard UI (World Space)")]
    [SerializeField]
    private TextMeshProUGUI scoreText;

    /// <summary>The image element used for countdown and goal announcements.</summary>
    [Header("Match HUD (Screen Space Overlay)")]
    [SerializeField]
    private Image centerAnnouncementImage;
    /// <summary>The text element displaying the waiting-for-players status.</summary>
    [SerializeField]
    private TextMeshProUGUI waitingStatusText;
    /// <summary>The panel shown when the match has ended.</summary>
    [SerializeField]
    private GameObject endGamePanel;
    /// <summary>The image displaying the winning team's banner.</summary>
    [SerializeField]
    private Image winnerBannerImage;
    /// <summary>The button used to restart the match, when enabled.</summary>
    [SerializeField]
    private Button restartButton;

    /// <summary>The sprite displayed for the first countdown number.</summary>
    [Header("Announcement Sprites (Assign your PNG Sprites)")]
    [SerializeField]
    private Sprite count3Sprite;
    /// <summary>The sprite displayed for the second countdown number.</summary>
    [SerializeField]
    private Sprite count2Sprite;
    /// <summary>The sprite displayed for the final countdown number.</summary>
    [SerializeField]
    private Sprite count1Sprite;
    /// <summary>The sprite displayed when the match starts.</summary>
    [SerializeField]
    private Sprite startSprite;
    /// <summary>The sprite displayed when play resumes after a goal.</summary>
    [SerializeField]
    private Sprite goSprite;
    /// <summary>The sprite displayed when Team A scores.</summary>
    [SerializeField]
    private Sprite goalTeamASprite;
    /// <summary>The sprite displayed when Team B scores.</summary>
    [SerializeField]
    private Sprite goalTeamBSprite;
    /// <summary>The banner sprite displayed when Team A wins.</summary>
    [SerializeField]
    private Sprite teamAWinsSprite;
    /// <summary>The banner sprite displayed when Team B wins.</summary>
    [SerializeField]
    private Sprite teamBWinsSprite;

    /// <summary>The puck transform repositioned between plays.</summary>
    [Header("Puck Reset Settings")]
    [SerializeField]
    private Transform puckTransform;
    /// <summary>The transform marking the puck's center faceoff position.</summary>
    [SerializeField]
    private Transform centerFaceoffPoint;
    /// <summary>The delay, in seconds, between a goal and the subsequent match sequence.</summary>
    [SerializeField]
    private float goalCelebrationDelay = 1.5f;

    /// <summary>The replicated score for Team A.</summary>
    private NetworkVariable<int> teamAScore = new NetworkVariable<int>(0);
    /// <summary>The replicated score for Team B.</summary>
    private NetworkVariable<int> teamBScore = new NetworkVariable<int>(0);
    /// <summary>The replicated current phase of the match.</summary>
    private NetworkVariable<MatchState> currentMatchState = new NetworkVariable<MatchState>(MatchState.WaitingForPlayers);

    /// <summary>The cached stadium spectators that celebrate goals.</summary>
    private StadiumSpectator[] crowdSpectators;
    /// <summary>Indicates whether a match countdown coroutine is currently running.</summary>
    private bool countdownRunning = false;
    /// <summary>Indicates whether betting has been opened for the current match.</summary>
    private bool bettingOpenedForCurrentMatch = false;
    /// <summary>Indicates whether the current match's rewards have been resolved.</summary>
    private bool rewardsResolvedForCurrentMatch = false;
    /// <summary>Indicates whether the network scene-load completion event has occurred.</summary>
    private bool allClientsFinishedLoadingScene = false;

    /// <summary>Enforces the singleton instance and destroys duplicate manager objects.</summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    /// <summary>Initializes the scoreboard, spectator cache, and initial HUD visibility.</summary>
    private void Start()
    {
        UpdateScoreboard();
        CacheSpectators();

        if (endGamePanel != null) endGamePanel.SetActive(false);
        if (centerAnnouncementImage != null) centerAnnouncementImage.gameObject.SetActive(false);
        if (waitingStatusText != null) waitingStatusText.gameObject.SetActive(false);

        if (restartButton != null)
        {
            restartButton.gameObject.SetActive(false);
        }
    }

    /// <summary>Subscribes to replicated state and network events when this object is spawned.</summary>
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        teamAScore.OnValueChanged += OnScoreChanged;
        teamBScore.OnValueChanged += OnScoreChanged;
        currentMatchState.OnValueChanged += OnMatchStateChanged;

        UpdateScoreboard();
        CacheSpectators();

        if (IsServer)
        {
            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;

            if (NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoadCompleted;
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay += HandleAllPlayersReadyFromBetting;
            }

            StartCoroutine(DelayedInitialCheck());
        }
        else
        {
            ApplyMatchStateUI(currentMatchState.Value);
        }
    }

    /// <summary>Handles completion of a network scene load and checks whether the match can start.</summary>
    /// <param name="sceneName">The name of the scene that finished loading.</param>
    /// <param name="loadSceneMode">The mode used to load the scene.</param>
    /// <param name="clientsCompleted">The client IDs that completed loading the scene.</param>
    /// <param name="clientsTimedOut">The client IDs that timed out while loading the scene.</param>
    private void OnNetworkSceneLoadCompleted(
        string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        if (!IsServer) return;
        allClientsFinishedLoadingScene = true;
        CheckPlayersAndStartMatch();
    }

    /// <summary>Waits briefly for network scene loading, then checks player readiness.</summary>
    /// <returns>An enumerator that performs the delayed readiness check.</returns>
    private IEnumerator DelayedInitialCheck()
    {
        float waited = 0f;
        while (!allClientsFinishedLoadingScene && waited < 0.6f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        allClientsFinishedLoadingScene = true;
        CheckPlayersAndStartMatch();
    }

    /// <summary>Unsubscribes from replicated state and network events when this object is despawned.</summary>
    public override void OnNetworkDespawn()
    {
        teamAScore.OnValueChanged -= OnScoreChanged;
        teamBScore.OnValueChanged -= OnScoreChanged;
        currentMatchState.OnValueChanged -= OnMatchStateChanged;

        if (IsServer)
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
                if (NetworkManager.Singleton.SceneManager != null)
                {
                    NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoadCompleted;
                }
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay -= HandleAllPlayersReadyFromBetting;
            }
        }

        base.OnNetworkDespawn();
    }

    /// <summary>Determines whether the match is currently accepting gameplay.</summary>
    /// <returns><see langword="true"/> when the match state is <see cref="MatchState.Playing"/>; otherwise, <see langword="false"/>.</returns>
    public bool IsMatchPlayable()
    {
        return currentMatchState.Value == MatchState.Playing;
    }

    /// <summary>Checks match readiness after a client connects.</summary>
    /// <param name="clientId">The ID of the newly connected client.</param>
    private void OnClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        CheckPlayersAndStartMatch();
    }

    /// <summary>Starts player setup when enough clients are connected and the scene is ready.</summary>
    private void CheckPlayersAndStartMatch()
    {
        if (!IsServer || countdownRunning || !allClientsFinishedLoadingScene) return;

        int connectedCount = NetworkManager.Singleton.ConnectedClientsIds.Count;
        if (connectedCount >= requiredPlayersToStart && currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            HideWaitingTextClientRpc();

            if (!bettingOpenedForCurrentMatch)
            {
                bettingOpenedForCurrentMatch = true;
                rewardsResolvedForCurrentMatch = false;
                SetAllPlayersMovementLock(false);
                StartCoroutine(WaitForPlayersAndBalanceTeamsRoutine());
            }
        }
        else if (currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            SetAllPlayersMovementLock(false);
            ShowWaitingTextClientRpc($"WAITING FOR PLAYERS ({connectedCount}/{requiredPlayersToStart})...");
        }
    }

    /// <summary>Waits for connected players to spawn, assigns teams, and opens betting or starts the match.</summary>
    /// <returns>An enumerator that performs player setup over multiple frames.</returns>
    private IEnumerator WaitForPlayersAndBalanceTeamsRoutine()
    {
        float timeout = 2.5f;
        float elapsed = 0f;

        while (elapsed < timeout && !AreAllConnectedPlayersSpawned())
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        yield return null;

        List<ulong> teamAClientIds = new List<ulong>();
        List<ulong> teamBClientIds = new List<ulong>();

        if (SceneSpawnManager.Instance != null)
        {
            SceneSpawnManager.Instance.AssignBalancedTeams(maxPlayersPerTeam, out teamAClientIds, out teamBClientIds);
            ResetAllPlayersPosition();
        }

        if (TournamentBettingManager.Instance != null)
        {
            TournamentBettingManager.Instance.RegisterTeamsAndOpenBetting(teamAClientIds, teamBClientIds);
        }
        else
        {
            StartCoroutine(MatchStartCountdownRoutine(true));
        }
    }

    /// <summary>Checks whether every connected client has a spawned player and ready spawn manager.</summary>
    /// <returns><see langword="true"/> if all connected players are spawned; otherwise, <see langword="false"/>.</returns>
    private bool AreAllConnectedPlayersSpawned()
    {
        if (SceneSpawnManager.Instance == null || !SceneSpawnManager.Instance.IsReady)
            return false;

        int connectedCount = NetworkManager.Singleton.ConnectedClientsIds.Count;
        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        if (players.Length < connectedCount)
            return false;

        foreach (PlayerSpawnHandler player in players)
        {
            if (player == null || !player.IsSpawned)
                return false;
        }

        return true;
    }

    /// <summary>Starts the match countdown when the betting manager reports that players are ready.</summary>
    private void HandleAllPlayersReadyFromBetting()
    {
        if (!IsServer || countdownRunning) return;

        if (currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            StartCoroutine(MatchStartCountdownRoutine(true));
        }
    }

    /// <summary>Runs the start or restart countdown and transitions the match to active play.</summary>
    /// <param name="isInitialStart">Whether this countdown starts the match for the first time.</param>
    /// <returns>An enumerator that runs the countdown over multiple frames.</returns>
    private IEnumerator MatchStartCountdownRoutine(bool isInitialStart)
    {
        countdownRunning = true;
        currentMatchState.Value = MatchState.Countdown;

        ResetPuckPosition();
        ResetAllPlayersPosition();
        SetAllPlayersMovementLock(false);

        yield return new WaitForSeconds(0.4f);

        ShowAnnouncementClientRpc(AnnouncementType.Count3);
        yield return new WaitForSeconds(1f);

        ShowAnnouncementClientRpc(AnnouncementType.Count2);
        yield return new WaitForSeconds(1f);

        ShowAnnouncementClientRpc(AnnouncementType.Count1);
        yield return new WaitForSeconds(1f);

        ShowAnnouncementClientRpc(isInitialStart ? AnnouncementType.Start : AnnouncementType.Go);
        currentMatchState.Value = MatchState.Playing;
        SetAllPlayersMovementLock(true);

        yield return new WaitForSeconds(0.85f);
        HideAnnouncementClientRpc();

        countdownRunning = false;
    }

    /// <summary>Caches the stadium spectator components found in the scene.</summary>
    private void CacheSpectators()
    {
        if (crowdSpectators == null || crowdSpectators.Length == 0)
        {
            crowdSpectators = FindObjectsByType<StadiumSpectator>();
        }
    }

    /// <summary>Refreshes the scoreboard and triggers spectator celebrations after a score update.</summary>
    /// <param name="previousValue">The score before the network value changed.</param>
    /// <param name="newValue">The score after the network value changed.</param>
    private void OnScoreChanged(int previousValue, int newValue)
    {
        UpdateScoreboard();
        if (newValue > 0)
        {
            CelebrateAllSpectators();
        }
    }

    /// <summary>Updates the match HUD in response to a replicated match-state change.</summary>
    /// <param name="previousState">The match state before the change.</param>
    /// <param name="newState">The newly replicated match state.</param>
    private void OnMatchStateChanged(MatchState previousState, MatchState newState)
    {
        ApplyMatchStateUI(newState);
    }

    /// <summary>Applies HUD visibility and cursor behavior for the specified match state.</summary>
    /// <param name="state">The match state whose interface should be displayed.</param>
    private void ApplyMatchStateUI(MatchState state)
    {
        if (endGamePanel != null)
        {
            endGamePanel.SetActive(state == MatchState.GameOver);
        }

        if (state == MatchState.GameOver)
        {
            if (winnerBannerImage != null)
            {
                Sprite winSprite = teamAScore.Value >= goalsToWin ? teamAWinsSprite : teamBWinsSprite;
                winnerBannerImage.sprite = winSprite;
                winnerBannerImage.enabled = (winSprite != null);
            }

            if (restartButton != null)
            {
                restartButton.gameObject.SetActive(false);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else if (state == MatchState.Playing)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    /// <summary>Registers a goal for the specified team when the server is in active play.</summary>
    /// <param name="scoredByTeamA"><see langword="true"/> if Team A scored; otherwise, Team B scored.</param>
    public void RegisterGoal(bool scoredByTeamA)
    {
        if (!IsServer) return;
        if (currentMatchState.Value != MatchState.Playing) return;

        currentMatchState.Value = MatchState.GoalScored;

        if (scoredByTeamA)
        {
            teamAScore.Value++;
            ShowAnnouncementClientRpc(AnnouncementType.GoalTeamA);
        }
        else
        {
            teamBScore.Value++;
            ShowAnnouncementClientRpc(AnnouncementType.GoalTeamB);
        }

        StartCoroutine(PostGoalRoutine());
    }

    /// <summary>Displays the goal sequence, resolves a winner if necessary, and resumes play otherwise.</summary>
    /// <returns>An enumerator that runs the post-goal sequence over multiple frames.</returns>
    private IEnumerator PostGoalRoutine()
    {
        yield return new WaitForSeconds(goalCelebrationDelay);
        HideAnnouncementClientRpc();

        if (teamAScore.Value >= goalsToWin || teamBScore.Value >= goalsToWin)
        {
            SetAllPlayersMovementLock(false);
            ResetPuckPosition();

            if (TournamentBettingManager.Instance != null && !rewardsResolvedForCurrentMatch)
            {
                rewardsResolvedForCurrentMatch = true;
                byte winningTeam = (teamAScore.Value >= goalsToWin) ? (byte)1 : (byte)2;
                TournamentBettingManager.Instance.ResolveTeamMinigame(winningTeam);
            }

            currentMatchState.Value = MatchState.GameOver;

            yield return new WaitForSeconds(postMatchAdvanceDelay);

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.AdvanceToNextRound();
            }

            yield break;
        }

        yield return StartCoroutine(MatchStartCountdownRoutine(false));
    }

    /// <summary>Displays the sprite associated with an announcement on each client.</summary>
    /// <param name="type">The announcement whose sprite should be shown.</param>
    [ClientRpc]
    private void ShowAnnouncementClientRpc(AnnouncementType type)
    {
        if (centerAnnouncementImage == null) return;

        Sprite targetSprite = GetSpriteForAnnouncement(type);
        if (targetSprite != null)
        {
            centerAnnouncementImage.sprite = targetSprite;
            centerAnnouncementImage.gameObject.SetActive(true);
        }
        else
        {
            centerAnnouncementImage.gameObject.SetActive(false);
        }
    }

    /// <summary>Gets the configured sprite for an announcement type.</summary>
    /// <param name="type">The announcement type to resolve.</param>
    /// <returns>The configured sprite, or <see langword="null"/> when the type has no sprite.</returns>
    private Sprite GetSpriteForAnnouncement(AnnouncementType type)
    {
        switch (type)
        {
            case AnnouncementType.Count3: return count3Sprite;
            case AnnouncementType.Count2: return count2Sprite;
            case AnnouncementType.Count1: return count1Sprite;
            case AnnouncementType.Start: return startSprite;
            case AnnouncementType.Go: return goSprite;
            case AnnouncementType.GoalTeamA: return goalTeamASprite;
            case AnnouncementType.GoalTeamB: return goalTeamBSprite;
            default: return null;
        }
    }

    /// <summary>Hides the center announcement image on each client.</summary>
    [ClientRpc]
    private void HideAnnouncementClientRpc()
    {
        if (centerAnnouncementImage != null)
        {
            centerAnnouncementImage.gameObject.SetActive(false);
        }
    }

    /// <summary>Displays a waiting status message on each client.</summary>
    /// <param name="message">The message to display.</param>
    [ClientRpc]
    private void ShowWaitingTextClientRpc(string message)
    {
        if (waitingStatusText == null) return;
        waitingStatusText.gameObject.SetActive(true);
        waitingStatusText.text = message;
    }

    /// <summary>Hides the waiting status text on each client.</summary>
    [ClientRpc]
    private void HideWaitingTextClientRpc()
    {
        if (waitingStatusText != null)
        {
            waitingStatusText.gameObject.SetActive(false);
        }
    }

    /// <summary>Refreshes the scoreboard text from the replicated team scores.</summary>
    private void UpdateScoreboard()
    {
        if (scoreText != null)
        {
            scoreText.text = $"{teamAScore.Value}       {teamBScore.Value}";
        }
    }

    /// <summary>Triggers a goal celebration for each cached stadium spectator.</summary>
    private void CelebrateAllSpectators()
    {
        if (crowdSpectators == null || crowdSpectators.Length == 0)
        {
            CacheSpectators();
        }

        if (crowdSpectators != null)
        {
            foreach (StadiumSpectator spectator in crowdSpectators)
            {
                if (spectator != null)
                {
                    spectator.TriggerGoalCelebration();
                }
            }
        }
    }

    /// <summary>Enables or disables movement for every player currently in the scene.</summary>
    /// <param name="canMove"><see langword="true"/> to enable player movement; otherwise, disable it.</param>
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

    /// <summary>Teleports spawned players to their assigned safe positions or resets them to their spawn points.</summary>
    private void ResetAllPlayersPosition()
    {
        if (!IsServer) return;

        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler player in players)
        {
            if (player == null || !player.IsSpawned) continue;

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

    /// <summary>Resets the puck's velocity and moves it to the center faceoff point on the server.</summary>
    private void ResetPuckPosition()
    {
        if (!IsServer || puckTransform == null || centerFaceoffPoint == null) return;

        Rigidbody puckRb = puckTransform.GetComponent<Rigidbody>();
        if (puckRb != null)
        {
            puckRb.linearVelocity = Vector3.zero;
            puckRb.angularVelocity = Vector3.zero;
        }

        Vector3 spawnPos = centerFaceoffPoint.position + Vector3.up * 0.2f;
        Quaternion spawnRot = centerFaceoffPoint.rotation;

        if (puckTransform.TryGetComponent<NetworkTransform>(out var netTransform) && netTransform.CanCommitToTransform)
        {
            netTransform.Teleport(spawnPos, spawnRot, puckTransform.localScale);
        }
        else
        {
            puckTransform.SetPositionAndRotation(spawnPos, spawnRot);
        }

        if (puckRb != null)
        {
            puckRb.linearVelocity = Vector3.zero;
            puckRb.angularVelocity = Vector3.zero;
        }
    }
}