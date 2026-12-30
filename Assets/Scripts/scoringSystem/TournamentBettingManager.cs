using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Specifies whether players place tournament bets on individual participants or on teams.
/// </summary>
public enum BettingMode : byte
{
    /// <summary>Each player bets on an individual tournament participant.</summary>
    Individual = 0,
    /// <summary>Players bet on one of the competing teams.</summary>
    Team = 1
}

/// <summary>Defines the scene and betting presentation settings for one tournament minigame.</summary>
[Serializable]
public class MinigameCatalogEntry
{
    /// <summary>Gets or sets the scene name used for this minigame.</summary>
    public string sceneName;
    /// <summary>Gets or sets whether players bet individually or as teams in this minigame.</summary>
    public BettingMode bettingMode = BettingMode.Individual;
    /// <summary>Gets or sets whether team assignment must complete before betting opens.</summary>
    public bool waitForTeamAssignment = false;
    /// <summary>Gets or sets the preview image displayed for this minigame.</summary>
    public Sprite previewImage;
    /// <summary>Gets or sets the description displayed for this minigame.</summary>
    [TextArea(2, 4)]
    public string description;
}

/// <summary>Stores a player's replicated tournament betting state.</summary>
public struct PlayerFishData : INetworkSerializable, IEquatable<PlayerFishData>
{
    /// <summary>Gets or sets the network client identifier for this player.</summary>
    public ulong ClientId;
    /// <summary>Gets or sets the player's replicated display name.</summary>
    public FixedString32Bytes PlayerName;
    /// <summary>Gets or sets the player's current fish balance.</summary>
    public int FishCount;
    /// <summary>Gets or sets the player or team selected as the betting target.</summary>
    public ulong BetTargetId;
    /// <summary>Gets or sets the amount of fish wagered for the current round.</summary>
    public int BetAmount;
    /// <summary>Gets or sets whether the player has submitted a bet and is ready.</summary>
    public bool IsReady;
    /// <summary>Gets or sets the fish balance change from the most recently resolved round.</summary>
    public int LastFishDelta;
    /// <summary>Gets or sets the player's team assignment (zero for spectator or unassigned).</summary>
    public byte AssignedTeam; // 0 = None / Spectator, 1 = Team A, 2 = Team B

    /// <summary>Serializes this player's betting state for Netcode replication.</summary>
    /// <typeparam name="T">The serializer reader or writer type used by Netcode.</typeparam>
    /// <param name="serializer">The serializer that reads or writes every field of this structure.</param>
    public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
    {
        serializer.SerializeValue(ref ClientId);
        serializer.SerializeValue(ref PlayerName);
        serializer.SerializeValue(ref FishCount);
        serializer.SerializeValue(ref BetTargetId);
        serializer.SerializeValue(ref BetAmount);
        serializer.SerializeValue(ref IsReady);
        serializer.SerializeValue(ref LastFishDelta);
        serializer.SerializeValue(ref AssignedTeam);
    }

    /// <summary>Determines whether another player state has the same values as this state.</summary>
    /// <param name="other">The player state to compare with this instance.</param>
    /// <returns><see langword="true"/> if every stored field is equal; otherwise, <see langword="false"/>.</returns>
    public bool Equals(PlayerFishData other)
    {
        return ClientId == other.ClientId &&
               PlayerName.Equals(other.PlayerName) &&
               FishCount == other.FishCount &&
               BetTargetId == other.BetTargetId &&
               BetAmount == other.BetAmount &&
               IsReady == other.IsReady &&
               LastFishDelta == other.LastFishDelta &&
               AssignedTeam == other.AssignedTeam;
    }
}

/// <summary>Maintains replicated player fish balances, betting phases, and tournament progression.</summary>
public class TournamentBettingManager : NetworkBehaviour
{
    /// <summary>Gets the active tournament betting manager instance, if one exists.</summary>
    public static TournamentBettingManager Instance { get; private set; }

    /// <summary>Gets the nickname selected by the local player.</summary>
    public static string LocalPlayerNickname { get; private set; } = string.Empty;
    /// <summary>Gets whether the local client is returning to the lobby from a tournament.</summary>
    public static bool IsReturningFromTournament { get; private set; } = false;

    [Header("Tournament Settings")]
    [SerializeField] private int startingFish = 100;
    [SerializeField] private string lobbySceneName = "Lobby";
    [SerializeField] private List<MinigameCatalogEntry> minigames = new List<MinigameCatalogEntry>();

    /// <summary>Gets whether the current scene is accepting bets.</summary>
    public NetworkVariable<bool> IsBettingPhaseActive = new NetworkVariable<bool>(false);
    /// <summary>Gets the index of the active minigame in the configured catalog.</summary>
    public NetworkVariable<int> ActiveCatalogIndex = new NetworkVariable<int>(0);
    /// <summary>Gets the betting mode for the active minigame.</summary>
    public NetworkVariable<BettingMode> CurrentBettingMode = new NetworkVariable<BettingMode>(BettingMode.Individual);

    /// <summary>Gets the replicated collection of tournament player states.</summary>
    public NetworkList<PlayerFishData> PlayersData;

    /// <summary>Raised when the replicated player data collection changes.</summary>
    public event Action OnPlayersDataUpdated;
    /// <summary>Raised on the server when every registered player is ready to play.</summary>
    public event Action OnAllPlayersReadyToPlay;

    private readonly Dictionary<ulong, string> customNicknamesByClient = new Dictionary<ulong, string>();
    private bool isAdvancingRound = false;
    private bool returningToLobbyAfterTournament = false;
    private string activeBettingSceneName = string.Empty;

    /// <summary>Enforces the singleton instance and initializes persistent player data.</summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (transform.parent != null)
        {
            transform.SetParent(null);
        }
        DontDestroyOnLoad(gameObject);

        PlayersData = new NetworkList<PlayerFishData>();
    }

    /// <summary>Clears the local flag indicating a return from the tournament.</summary>
    public static void ConsumeReturnToLobbyFlag()
    {
        IsReturningFromTournament = false;
    }

    /// <summary>Stores the local player's trimmed nickname and submits it to the server when networked.</summary>
    /// <param name="nickname">The desired display name; blank input clears the stored nickname.</param>
    public static void SetLocalNickname(string nickname)
    {
        if (string.IsNullOrWhiteSpace(nickname))
        {
            LocalPlayerNickname = string.Empty;
            return;
        }

        string trimmed = nickname.Trim();
        if (trimmed.Length > 24)
        {
            trimmed = trimmed.Substring(0, 24);
        }

        LocalPlayerNickname = trimmed;

        if (Instance != null && Instance.IsSpawned)
        {
            Instance.SubmitPlayerNameRpc(LocalPlayerNickname);
        }
    }

    /// <summary>Registers network callbacks, initializes server player records, and submits the local nickname.</summary>
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        PlayersData.OnListChanged += HandlePlayersListChanged;

        if (IsServer)
        {
            isAdvancingRound = false;
            returningToLobbyAfterTournament = false;
            activeBettingSceneName = string.Empty;

            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;

            if (NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoadCompleted;
            }

            foreach (ulong clientId in NetworkManager.Singleton.ConnectedClientsIds)
            {
                RegisterPlayerIfMissing(clientId);
            }

            EvaluateSceneForBetting(SceneManager.GetActiveScene().name);
        }

        string nicknameToSend = !string.IsNullOrWhiteSpace(LocalPlayerNickname)
            ? LocalPlayerNickname
            : LobbyUIFlowController.SavedPlayerName;

        if (!string.IsNullOrWhiteSpace(nicknameToSend))
        {
            SubmitPlayerNameRpc(nicknameToSend);
        }
    }

    /// <summary>Removes network callbacks and player-list listeners when this network object despawns.</summary>
    public override void OnNetworkDespawn()
    {
        PlayersData.OnListChanged -= HandlePlayersListChanged;

        if (IsServer && NetworkManager.Singleton != null)
        {
            NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;

            if (NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoadCompleted;
            }
        }

        base.OnNetworkDespawn();
    }

    /// <summary>Forwards a replicated player-list change to listeners of the manager's update event.</summary>
    /// <param name="changeEvent">Details describing the change to the network player list.</param>
    private void HandlePlayersListChanged(NetworkListEvent<PlayerFishData> changeEvent)
    {
        OnPlayersDataUpdated?.Invoke();
    }

    /// <summary>Registers a newly connected client when this manager is running on the server.</summary>
    /// <param name="clientId">The network identifier of the connected client.</param>
    private void OnClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        RegisterPlayerIfMissing(clientId);
    }

    /// <summary>Removes a disconnected client's nickname and player record, then reevaluates betting readiness.</summary>
    /// <param name="clientId">The network identifier of the disconnected client.</param>
    private void OnClientDisconnected(ulong clientId)
    {
        if (!IsServer) return;

        customNicknamesByClient.Remove(clientId);

        for (int i = PlayersData.Count - 1; i >= 0; i--)
        {
            if (PlayersData[i].ClientId == clientId)
            {
                PlayersData.RemoveAt(i);
            }
        }

        if (IsBettingPhaseActive.Value)
        {
            CheckIfAllReady();
        }
    }

    /// <summary>Adds a player record for the client unless one has already been registered.</summary>
    /// <param name="clientId">The network identifier of the client to register.</param>
    private void RegisterPlayerIfMissing(ulong clientId)
    {
        if (!IsServer) return;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            if (PlayersData[i].ClientId == clientId)
            {
                return;
            }
        }

        string resolvedName = customNicknamesByClient.TryGetValue(clientId, out string savedNick) && !string.IsNullOrWhiteSpace(savedNick)
            ? savedNick
            : GetFallbackPlayerName(PlayersData.Count);

        PlayerFishData newData = new PlayerFishData
        {
            ClientId = clientId,
            PlayerName = resolvedName,
            FishCount = startingFish,
            BetTargetId = clientId,
            BetAmount = 0,
            IsReady = false,
            LastFishDelta = 0,
            AssignedTeam = 0
        };

        PlayersData.Add(newData);
    }

    /// <summary>Creates a fallback player name using the supplied player index.</summary>
    /// <param name="index">The zero-based player index used to select a letter.</param>
    /// <returns>A fallback name in the form <c>PLAYER A</c> through <c>PLAYER Z</c>.</returns>
    private string GetFallbackPlayerName(int index)
    {
        char letter = (char)('A' + Mathf.Clamp(index, 0, 25));
        return $"PLAYER {letter}";
    }

    /// <summary>Handles completed network scene loads and initializes the lobby or scene betting phase.</summary>
    /// <param name="sceneName">The name of the scene that finished loading.</param>
    /// <param name="loadSceneMode">The mode used to load the scene.</param>
    /// <param name="clientsCompleted">Identifiers of clients that completed the scene load.</param>
    /// <param name="clientsTimedOut">Identifiers of clients that timed out during the scene load.</param>
    private void OnNetworkSceneLoadCompleted(
        string sceneName,
        LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        if (!IsServer) return;

        isAdvancingRound = false;

        if (returningToLobbyAfterTournament &&
            string.Equals(sceneName, lobbySceneName, StringComparison.OrdinalIgnoreCase))
        {
            returningToLobbyAfterTournament = false;
            activeBettingSceneName = string.Empty;
            IsBettingPhaseActive.Value = false;
            ActiveCatalogIndex.Value = 0;
            ResetAllPlayersForNewTournament();
            return;
        }

        EvaluateSceneForBetting(sceneName);
    }

    /// <summary>Resets tournament player state and loads the first configured minigame on the server.</summary>
    public void StartTournament()
    {
        if (!IsServer || minigames == null || minigames.Count == 0) return;

        IsReturningFromTournament = false;
        isAdvancingRound = false;
        returningToLobbyAfterTournament = false;
        activeBettingSceneName = string.Empty;
        ResetAllPlayersForNewTournament();

        string firstScene = minigames[0].sceneName;
        if (!string.IsNullOrWhiteSpace(firstScene) && NetworkManager.Singleton.SceneManager != null)
        {
            ActiveCatalogIndex.Value = 0;
            NetworkManager.Singleton.SceneManager.LoadScene(firstScene, LoadSceneMode.Single);
        }
    }

    /// <summary>Loads the next valid tournament minigame, or returns all clients to the lobby when finished.</summary>
    public void AdvanceToNextRound()
    {
        if (!IsServer || isAdvancingRound) return;
        isAdvancingRound = true;

        activeBettingSceneName = string.Empty;
        IsBettingPhaseActive.Value = false;

        int nextIndex = ActiveCatalogIndex.Value + 1;
        while (minigames != null && nextIndex < minigames.Count &&
               (minigames[nextIndex] == null || string.IsNullOrWhiteSpace(minigames[nextIndex].sceneName)))
        {
            nextIndex++;
        }

        if (minigames != null && nextIndex < minigames.Count)
        {
            string nextSceneName = minigames[nextIndex].sceneName.Trim();
            ActiveCatalogIndex.Value = nextIndex;

            if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.LoadScene(nextSceneName, LoadSceneMode.Single);
            }
        }
        else
        {
            returningToLobbyAfterTournament = true;
            IsReturningFromTournament = true;
            NotifyReturningToLobbyRpc();

            if (!string.IsNullOrWhiteSpace(lobbySceneName) &&
                NetworkManager.Singleton != null &&
                NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.LoadScene(lobbySceneName.Trim(), LoadSceneMode.Single);
            }
        }
    }

    /// <summary>Sets the local return-to-lobby flag on each connected client.</summary>
    [Rpc(SendTo.Everyone)]
    private void NotifyReturningToLobbyRpc()
    {
        IsReturningFromTournament = true;
    }

    /// <summary>Restores every registered player to their starting balance and initial tournament state.</summary>
    private void ResetAllPlayersForNewTournament()
    {
        if (!IsServer) return;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            PlayerFishData data = PlayersData[i];
            data.FishCount = startingFish;
            data.BetAmount = 0;
            data.IsReady = false;
            data.LastFishDelta = 0;
            data.AssignedTeam = 0;
            data.BetTargetId = data.ClientId;
            PlayersData[i] = data;
        }
    }

    /// <summary>Activates or clears betting state according to whether the supplied scene is in the catalog.</summary>
    /// <param name="sceneName">The loaded scene name to evaluate against the configured minigames.</param>
    public void EvaluateSceneForBetting(string sceneName)
    {
        if (!IsServer) return;

        string cleanSceneName = sceneName != null ? sceneName.Trim() : string.Empty;

        if (IsBettingPhaseActive.Value &&
            string.Equals(activeBettingSceneName, cleanSceneName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        int foundIndex = -1;
        for (int i = 0; i < minigames.Count; i++)
        {
            if (minigames[i] != null &&
                string.Equals(minigames[i].sceneName?.Trim(), cleanSceneName, StringComparison.OrdinalIgnoreCase))
            {
                foundIndex = i;
                break;
            }
        }

        if (foundIndex < 0)
        {
            activeBettingSceneName = string.Empty;
            IsBettingPhaseActive.Value = false;
            return;
        }

        IsReturningFromTournament = false;

        MinigameCatalogEntry entry = minigames[foundIndex];
        ActiveCatalogIndex.Value = foundIndex;
        CurrentBettingMode.Value = entry.bettingMode;

        ResetPlayersBettingState(entry.bettingMode);

        if (!entry.waitForTeamAssignment)
        {
            activeBettingSceneName = cleanSceneName;
            IsBettingPhaseActive.Value = true;
        }
        else
        {
            activeBettingSceneName = string.Empty;
            IsBettingPhaseActive.Value = false;
        }
    }

    /// <summary>Clears player readiness and bets and prepares targets for the specified betting mode.</summary>
    /// <param name="mode">The betting mode that determines each player's initial target.</param>
    private void ResetPlayersBettingState(BettingMode mode)
    {
        if (!IsServer) return;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            PlayerFishData data = PlayersData[i];
            data.IsReady = false;
            data.BetAmount = 0;
            data.AssignedTeam = 0;
            data.BetTargetId = (mode == BettingMode.Team) ? 1UL : data.ClientId;
            PlayersData[i] = data;
        }
    }

    /// <summary>Assigns players to the supplied teams and opens the team betting phase on the server.</summary>
    /// <param name="teamAClientIds">Client identifiers assigned to Team A; may be <see langword="null"/>.</param>
    /// <param name="teamBClientIds">Client identifiers assigned to Team B; may be <see langword="null"/>.</param>
    public void RegisterTeamsAndOpenBetting(IList<ulong> teamAClientIds, IList<ulong> teamBClientIds)
    {
        if (!IsServer) return;

        string currentScene = SceneManager.GetActiveScene().name;
        for (int i = 0; i < minigames.Count; i++)
        {
            if (minigames[i] != null &&
                string.Equals(minigames[i].sceneName?.Trim(), currentScene, StringComparison.OrdinalIgnoreCase))
            {
                ActiveCatalogIndex.Value = i;
                break;
            }
        }

        CurrentBettingMode.Value = BettingMode.Team;

        HashSet<ulong> teamASet = teamAClientIds != null ? new HashSet<ulong>(teamAClientIds) : new HashSet<ulong>();
        HashSet<ulong> teamBSet = teamBClientIds != null ? new HashSet<ulong>(teamBClientIds) : new HashSet<ulong>();

        for (int i = 0; i < PlayersData.Count; i++)
        {
            PlayerFishData data = PlayersData[i];
            data.IsReady = false;
            data.BetAmount = 0;

            if (teamASet.Contains(data.ClientId))
            {
                data.AssignedTeam = 1;
                data.BetTargetId = 1UL;
            }
            else if (teamBSet.Contains(data.ClientId))
            {
                data.AssignedTeam = 2;
                data.BetTargetId = 2UL;
            }
            else
            {
                data.AssignedTeam = 0;
                data.BetTargetId = 1UL;
            }

            PlayersData[i] = data;
        }

        activeBettingSceneName = currentScene;
        IsBettingPhaseActive.Value = true;
    }

    /// <summary>Receives, sanitizes, and stores a player's custom display name on the server.</summary>
    /// <param name="customName">The display name submitted by the player.</param>
    /// <param name="rpcParams">Netcode metadata identifying the sending client.</param>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SubmitPlayerNameRpc(string customName, RpcParams rpcParams = default)
    {
        if (string.IsNullOrWhiteSpace(customName)) return;

        string sanitized = customName.Trim();
        if (sanitized.Length > 24)
        {
            sanitized = sanitized.Substring(0, 24);
        }

        ulong senderId = rpcParams.Receive.SenderClientId;
        customNicknamesByClient[senderId] = sanitized;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            if (PlayersData[i].ClientId == senderId)
            {
                PlayerFishData data = PlayersData[i];
                data.PlayerName = sanitized;
                PlayersData[i] = data;
                break;
            }
        }
    }

    /// <summary>Records the sender's bet and marks them ready, enforcing current betting target rules.</summary>
    /// <param name="targetId">The requested target, used when team spectators may choose a team.</param>
    /// <param name="betAmount">The requested wager, clamped to the sender's fish balance.</param>
    /// <param name="rpcParams">Netcode metadata identifying the sending client.</param>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SubmitBetAndReadyRpc(ulong targetId, int betAmount, RpcParams rpcParams = default)
    {
        if (!IsBettingPhaseActive.Value) return;

        ulong senderId = rpcParams.Receive.SenderClientId;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            if (PlayersData[i].ClientId == senderId)
            {
                PlayerFishData data = PlayersData[i];
                if (data.IsReady) return;

                if (CurrentBettingMode.Value == BettingMode.Team)
                {
                    if (data.AssignedTeam == 1)
                    {
                        data.BetTargetId = 1UL;
                    }
                    else if (data.AssignedTeam == 2)
                    {
                        data.BetTargetId = 2UL;
                    }
                    else
                    {
                        data.BetTargetId = (targetId == 2UL) ? 2UL : 1UL;
                    }
                }
                else
                {
                    data.BetTargetId = senderId;
                }

                data.BetAmount = Mathf.Clamp(betAmount, 0, data.FishCount);
                data.IsReady = true;
                PlayersData[i] = data;
                break;
            }
        }

        CheckIfAllReady();
    }

    /// <summary>Closes betting and notifies listeners once all registered players have submitted their bets.</summary>
    private void CheckIfAllReady()
    {
        if (!IsServer || PlayersData.Count == 0) return;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            if (!PlayersData[i].IsReady)
            {
                return;
            }
        }

        activeBettingSceneName = string.Empty;
        IsBettingPhaseActive.Value = false;
        OnAllPlayersReadyToPlay?.Invoke();
    }

    /// <summary>Applies individual-minigame winnings or losses to all player balances on the server.</summary>
    /// <param name="winnerClientId">The network identifier of the winning player.</param>
    public void ResolveIndividualMinigame(ulong winnerClientId)
    {
        if (!IsServer) return;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            PlayerFishData data = PlayersData[i];
            int delta = (data.BetTargetId == winnerClientId) ? data.BetAmount : -data.BetAmount;

            data.FishCount = Mathf.Max(0, data.FishCount + delta);
            data.LastFishDelta = delta;
            data.BetAmount = 0;
            data.IsReady = false;
            PlayersData[i] = data;
        }
    }

    /// <summary>Applies team-minigame winnings or losses to all player balances on the server.</summary>
    /// <param name="winningTeam">The identifier of the team that won.</param>
    public void ResolveTeamMinigame(byte winningTeam)
    {
        if (!IsServer) return;

        ulong winningTeamId = winningTeam;

        for (int i = 0; i < PlayersData.Count; i++)
        {
            PlayerFishData data = PlayersData[i];
            int delta = (data.BetTargetId == winningTeamId) ? data.BetAmount : -data.BetAmount;

            data.FishCount = Mathf.Max(0, data.FishCount + delta);
            data.LastFishDelta = delta;
            data.BetAmount = 0;
            data.IsReady = false;
            PlayersData[i] = data;
        }
    }

    /// <summary>Finds the replicated state for a client identifier.</summary>
    /// <param name="clientId">The client whose player data should be retrieved.</param>
    /// <param name="data">Receives the matching player state, or the default value when no record exists.</param>
    /// <returns><see langword="true"/> if a matching player record was found; otherwise, <see langword="false"/>.</returns>
    public bool TryGetPlayerData(ulong clientId, out PlayerFishData data)
    {
        if (PlayersData != null)
        {
            for (int i = 0; i < PlayersData.Count; i++)
            {
                if (PlayersData[i].ClientId == clientId)
                {
                    data = PlayersData[i];
                    return true;
                }
            }
        }

        data = default;
        return false;
    }

    /// <summary>Gets the catalog entry selected by the active minigame index.</summary>
    /// <returns>The active minigame entry, or <see langword="null"/> if the index is invalid.</returns>
    public MinigameCatalogEntry GetCurrentMinigameInfo()
    {
        int idx = ActiveCatalogIndex.Value;
        if (minigames != null && idx >= 0 && idx < minigames.Count)
        {
            return minigames[idx];
        }
        return null;
    }
}