using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class HockeyScoreManager : NetworkBehaviour
{
    public static HockeyScoreManager Instance { get; private set; }

    public enum MatchState
    {
        WaitingForPlayers,
        Countdown,
        Playing,
        GoalScored,
        GameOver
    }

    public enum AnnouncementType : byte
    {
        None = 0,
        Count3 = 1,
        Count2 = 2,
        Count1 = 3,
        Start = 4,
        Go = 5,
        GoalTeamA = 6,
        GoalTeamB = 7
    }

    [Header("Match Rules")]
    [SerializeField]
    private int goalsToWin = 2;
    [SerializeField]
    private int requiredPlayersToStart = 2;
    [SerializeField]
    private int maxPlayersPerTeam = 4;
    [SerializeField]
    private float postMatchAdvanceDelay = 3.5f;

    [Header("Scoreboard UI (World Space)")]
    [SerializeField]
    private TextMeshProUGUI scoreText;

    [Header("Match HUD (Screen Space Overlay)")]
    [SerializeField]
    private Image centerAnnouncementImage;
    [SerializeField]
    private TextMeshProUGUI waitingStatusText;
    [SerializeField]
    private GameObject endGamePanel;
    [SerializeField]
    private Image winnerBannerImage;
    [SerializeField]
    private Button restartButton;

    [Header("Announcement Sprites (Assign your PNG Sprites)")]
    [SerializeField]
    private Sprite count3Sprite;
    [SerializeField]
    private Sprite count2Sprite;
    [SerializeField]
    private Sprite count1Sprite;
    [SerializeField]
    private Sprite startSprite;
    [SerializeField]
    private Sprite goSprite;
    [SerializeField]
    private Sprite goalTeamASprite;
    [SerializeField]
    private Sprite goalTeamBSprite;
    [SerializeField]
    private Sprite teamAWinsSprite;
    [SerializeField]
    private Sprite teamBWinsSprite;

    [Header("Puck Reset Settings")]
    [SerializeField]
    private Transform puckTransform;
    [SerializeField]
    private Transform centerFaceoffPoint;
    [SerializeField]
    private float goalCelebrationDelay = 1.5f;

    private NetworkVariable<int> teamAScore = new NetworkVariable<int>(0);
    private NetworkVariable<int> teamBScore = new NetworkVariable<int>(0);
    private NetworkVariable<MatchState> currentMatchState = new NetworkVariable<MatchState>(MatchState.WaitingForPlayers);

    private StadiumSpectator[] crowdSpectators;
    private bool countdownRunning = false;
    private bool bettingOpenedForCurrentMatch = false;
    private bool rewardsResolvedForCurrentMatch = false;
    private bool allClientsFinishedLoadingScene = false;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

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

    public bool IsMatchPlayable()
    {
        return currentMatchState.Value == MatchState.Playing;
    }

    private void OnClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        CheckPlayersAndStartMatch();
    }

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

    private void HandleAllPlayersReadyFromBetting()
    {
        if (!IsServer || countdownRunning) return;

        if (currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            StartCoroutine(MatchStartCountdownRoutine(true));
        }
    }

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

    private void CacheSpectators()
    {
        if (crowdSpectators == null || crowdSpectators.Length == 0)
        {
            crowdSpectators = FindObjectsByType<StadiumSpectator>();
        }
    }

    private void OnScoreChanged(int previousValue, int newValue)
    {
        UpdateScoreboard();
        if (newValue > 0)
        {
            CelebrateAllSpectators();
        }
    }

    private void OnMatchStateChanged(MatchState previousState, MatchState newState)
    {
        ApplyMatchStateUI(newState);
    }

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

    [ClientRpc]
    private void HideAnnouncementClientRpc()
    {
        if (centerAnnouncementImage != null)
        {
            centerAnnouncementImage.gameObject.SetActive(false);
        }
    }

    [ClientRpc]
    private void ShowWaitingTextClientRpc(string message)
    {
        if (waitingStatusText == null) return;
        waitingStatusText.gameObject.SetActive(true);
        waitingStatusText.text = message;
    }

    [ClientRpc]
    private void HideWaitingTextClientRpc()
    {
        if (waitingStatusText != null)
        {
            waitingStatusText.gameObject.SetActive(false);
        }
    }

    private void UpdateScoreboard()
    {
        if (scoreText != null)
        {
            scoreText.text = $"{teamAScore.Value}       {teamBScore.Value}";
        }
    }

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

    private void SetAllPlayersMovementLock(bool canMove)
    {
        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler player in players)
        {
            if (player != null)
            {
                player.SetMovementEnabledClientRpc(canMove);
            }
        }
    }

    private void ResetAllPlayersPosition()
    {
        if (!IsServer) return;

        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        List<ulong> clientIds = new List<ulong>();
        List<Vector3> positions = new List<Vector3>();
        List<Quaternion> rotations = new List<Quaternion>();

        foreach (PlayerSpawnHandler player in players)
        {
            if (player == null || !player.IsSpawned) continue;

            if (SceneSpawnManager.Instance != null &&
                player.HasSpawnAssignment &&
                SceneSpawnManager.Instance.TryGetSafeSpawnTransform(player.AssignedSpawnIndex, out Vector3 safePos, out Quaternion safeRot))
            {
                clientIds.Add(player.OwnerClientId);
                positions.Add(safePos);
                rotations.Add(safeRot);
            }

            player.ResetToSpawnClientRpc();
        }

        if (clientIds.Count > 0)
        {
            TeleportPlayersDirectClientRpc(clientIds.ToArray(), positions.ToArray(), rotations.ToArray());
        }
    }

    [ClientRpc]
    private void TeleportPlayersDirectClientRpc(ulong[] clientIds, Vector3[] positions, Quaternion[] rotations)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null) return;

        ulong localId = NetworkManager.Singleton.LocalClientId;
        NetworkObject localPlayerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
        if (localPlayerObj == null) return;

        for (int i = 0; i < clientIds.Length; i++)
        {
            if (clientIds[i] != localId) continue;

            CharacterController cc = localPlayerObj.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            Rigidbody rb = localPlayerObj.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            localPlayerObj.transform.SetPositionAndRotation(positions[i], rotations[i]);

            if (cc != null) cc.enabled = true;
            break;
        }
    }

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