using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum BettingMode : byte
{
    Individual = 0,
    Team = 1
}

[Serializable]
public class MinigameCatalogEntry
{
    public string sceneName;
    public BettingMode bettingMode = BettingMode.Individual;
    public bool waitForTeamAssignment = false;
    public Sprite previewImage;
    [TextArea(2, 4)]
    public string description;
}

public struct PlayerFishData : INetworkSerializable, IEquatable<PlayerFishData>
{
    public ulong ClientId;
    public FixedString32Bytes PlayerName;
    public int FishCount;
    public ulong BetTargetId;
    public int BetAmount;
    public bool IsReady;
    public int LastFishDelta;
    public byte AssignedTeam; // 0 = None / Spectator, 1 = Team A, 2 = Team B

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

public class TournamentBettingManager : NetworkBehaviour
{
    public static TournamentBettingManager Instance { get; private set; }

    public static string LocalPlayerNickname { get; private set; } = string.Empty;
    public static bool IsReturningFromTournament { get; private set; } = false;

    [Header("Tournament Settings")]
    [SerializeField] private int startingFish = 100;
    [SerializeField] private string lobbySceneName = "Lobby";
    [SerializeField] private List<MinigameCatalogEntry> minigames = new List<MinigameCatalogEntry>();

    public NetworkVariable<bool> IsBettingPhaseActive = new NetworkVariable<bool>(false);
    public NetworkVariable<int> ActiveCatalogIndex = new NetworkVariable<int>(0);
    public NetworkVariable<BettingMode> CurrentBettingMode = new NetworkVariable<BettingMode>(BettingMode.Individual);

    public NetworkList<PlayerFishData> PlayersData;

    public event Action OnPlayersDataUpdated;
    public event Action OnAllPlayersReadyToPlay;

    private readonly Dictionary<ulong, string> customNicknamesByClient = new Dictionary<ulong, string>();
    private bool isAdvancingRound = false;
    private bool returningToLobbyAfterTournament = false;
    private string activeBettingSceneName = string.Empty;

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

    public static void ConsumeReturnToLobbyFlag()
    {
        IsReturningFromTournament = false;
    }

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

    private void HandlePlayersListChanged(NetworkListEvent<PlayerFishData> changeEvent)
    {
        OnPlayersDataUpdated?.Invoke();
    }

    private void OnClientConnected(ulong clientId)
    {
        if (!IsServer) return;
        RegisterPlayerIfMissing(clientId);
    }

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

    private string GetFallbackPlayerName(int index)
    {
        char letter = (char)('A' + Mathf.Clamp(index, 0, 25));
        return $"PLAYER {letter}";
    }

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

    [Rpc(SendTo.Everyone)]
    private void NotifyReturningToLobbyRpc()
    {
        IsReturningFromTournament = true;
    }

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