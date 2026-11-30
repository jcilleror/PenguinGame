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

    [Header("Spectator Camera")]
    [SerializeField]
    private GameObject spectatorCameraObject;

    [Header("Scoreboard UI")]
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

    [Header("Announcement Sprites")]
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

    [Header("Team Spawn Points")]
    [SerializeField]
    private Transform[] teamASpawns;
    [SerializeField]
    private Transform[] teamBSpawns;

    private NetworkVariable<int> teamAScore = new NetworkVariable<int>(0);
    private NetworkVariable<int> teamBScore = new NetworkVariable<int>(0);
    private NetworkVariable<MatchState> currentMatchState = new NetworkVariable<MatchState>(MatchState.WaitingForPlayers);

    private StadiumSpectator[] crowdSpectators;
    private bool countdownRunning = false;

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
        if (spectatorCameraObject != null) spectatorCameraObject.SetActive(false);

        if (restartButton != null)
        {
            restartButton.onClick.AddListener(OnRestartButtonClicked);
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
            StartCoroutine(DelayedInitialCheck());
        }
        else
        {
            ApplyMatchStateUI(currentMatchState.Value);
        }
    }

    private IEnumerator DelayedInitialCheck()
    {
        yield return null;
        CheckPlayersAndStartMatch();
    }

    public override void OnNetworkDespawn()
    {
        teamAScore.OnValueChanged -= OnScoreChanged;
        teamBScore.OnValueChanged -= OnScoreChanged;
        currentMatchState.OnValueChanged -= OnMatchStateChanged;

        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
        }

        base.OnNetworkDespawn();
    }

    public bool IsMatchPlayable()
    {
        return currentMatchState.Value == MatchState.Playing;
    }

    public void SetSpectatorCameraActive(bool active)
    {
        if (spectatorCameraObject != null)
        {
            spectatorCameraObject.SetActive(active);
        }
    }

    private void OnClientConnected(ulong clientId)
    {
        if (!IsServer) return;

        // If a match is already running and a new player joins mid-game, make them Spectator
        if (currentMatchState.Value != MatchState.WaitingForPlayers)
        {
            StartCoroutine(AssignLateJoinerAsSpectator(clientId));
            return;
        }

        CheckPlayersAndStartMatch();
    }

    private IEnumerator AssignLateJoinerAsSpectator(ulong clientId)
    {
        yield return null;
        if (NetworkManager.Singleton.ConnectedClients.TryGetValue(clientId, out var client) && client.PlayerObject != null)
        {
            HockeyPlayerSpawn playerSpawn = client.PlayerObject.GetComponent<HockeyPlayerSpawn>();
            if (playerSpawn != null)
            {
                playerSpawn.ServerAssignRole(HockeyPlayerSpawn.PlayerTeamRole.Spectator, 0);
            }
        }
    }

    private void CheckPlayersAndStartMatch()
    {
        if (!IsServer || countdownRunning) return;

        int connectedCount = NetworkManager.Singleton.ConnectedClientsIds.Count;
        if (connectedCount >= requiredPlayersToStart && currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            HideWaitingTextClientRpc();
            AssignRandomTeams();
            StartCoroutine(MatchStartCountdownRoutine(true));
        }
        else if (currentMatchState.Value == MatchState.WaitingForPlayers)
        {
            ShowWaitingTextClientRpc($"WAITING FOR PLAYERS ({connectedCount}/{requiredPlayersToStart})...");
        }
    }

    /// <summary>
    /// Randomly shuffles all connected players into Team A and Team B (up to 4v4).
    /// Any odd player out (or players beyond 8) becomes a Spectator with an external camera.
    /// </summary>
    public void AssignRandomTeams()
    {
        if (!IsServer) return;

        HockeyPlayerSpawn[] allPlayers = FindObjectsByType<HockeyPlayerSpawn>(FindObjectsSortMode.None);
        List<HockeyPlayerSpawn> shuffledPlayers = new List<HockeyPlayerSpawn>(allPlayers);

        // Fisher-Yates random shuffle
        for (int i = shuffledPlayers.Count - 1; i > 0; i--)
        {
            int randomIndex = Random.Range(0, i + 1);
            HockeyPlayerSpawn temp = shuffledPlayers[i];
            shuffledPlayers[i] = shuffledPlayers[randomIndex];
            shuffledPlayers[randomIndex] = temp;
        }

        int totalPlayers = shuffledPlayers.Count;

        // Allow solo testing if requiredPlayersToStart == 1 and only 1 player is connected
        if (totalPlayers == 1 && requiredPlayersToStart == 1)
        {
            shuffledPlayers[0].ServerAssignRole(HockeyPlayerSpawn.PlayerTeamRole.TeamA, 0);
            return;
        }

        // Balanced teams: floor(totalPlayers / 2), capped at maxPlayersPerTeam (4)
        int playersPerTeam = Mathf.Min(totalPlayers / 2, maxPlayersPerTeam);

        for (int i = 0; i < totalPlayers; i++)
        {
            if (i < playersPerTeam)
            {
                // Team A (slots 0..3)
                shuffledPlayers[i].ServerAssignRole(HockeyPlayerSpawn.PlayerTeamRole.TeamA, i);
            }
            else if (i < playersPerTeam * 2)
            {
                // Team B (slots 0..3)
                shuffledPlayers[i].ServerAssignRole(HockeyPlayerSpawn.PlayerTeamRole.TeamB, i - playersPerTeam);
            }
            else
            {
                // Odd player out or >8 players -> Spectator mode
                shuffledPlayers[i].ServerAssignRole(HockeyPlayerSpawn.PlayerTeamRole.Spectator, 0);
            }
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

    public Transform GetSpawnPointForRole(HockeyPlayerSpawn.PlayerTeamRole role, int slotIndex)
    {
        Transform[] selectedTeamSpawns = (role == HockeyPlayerSpawn.PlayerTeamRole.TeamA) ? teamASpawns : teamBSpawns;
        if (selectedTeamSpawns == null || selectedTeamSpawns.Length == 0) return null;

        int safeIndex = Mathf.Clamp(slotIndex, 0, selectedTeamSpawns.Length - 1);
        return selectedTeamSpawns[safeIndex];
    }

    private void CacheSpectators()
    {
        if (crowdSpectators == null || crowdSpectators.Length == 0)
        {
            crowdSpectators = FindObjectsByType<StadiumSpectator>(FindObjectsSortMode.None);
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
                restartButton.gameObject.SetActive(IsServer);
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
            currentMatchState.Value = MatchState.GameOver;
            yield break;
        }

        yield return StartCoroutine(MatchStartCountdownRoutine(false));
    }

    private void OnRestartButtonClicked()
    {
        if (!IsServer) return;
        RestartMatch();
    }

    public void RestartMatch()
    {
        if (!IsServer) return;

        StopAllCoroutines();
        countdownRunning = false;

        teamAScore.Value = 0;
        teamBScore.Value = 0;

        // Re-shuffle teams randomly for the rematch
        AssignRandomTeams();
        StartCoroutine(MatchStartCountdownRoutine(true));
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
        HockeyPlayerSpawn[] players = FindObjectsByType<HockeyPlayerSpawn>(FindObjectsSortMode.None);
        foreach (HockeyPlayerSpawn player in players)
        {
            if (player != null)
            {
                player.SetMovementLockClientRpc(canMove);
            }
        }
    }

    private void ResetAllPlayersPosition()
    {
        HockeyPlayerSpawn[] players = FindObjectsByType<HockeyPlayerSpawn>(FindObjectsSortMode.None);
        foreach (HockeyPlayerSpawn player in players)
        {
            if (player != null)
            {
                player.ResetToSpawnClientRpc();
            }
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