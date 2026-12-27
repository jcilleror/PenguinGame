using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>Allocates scene spawn points to players and balances teams across configured spawn groups.</summary>
public class SceneSpawnManager : MonoBehaviour
{
    /// <summary>Defines whether spawn points are assigned in order or selected randomly.</summary>
    public enum AllocationMode
    {
        /// <summary>Assigns the first available spawn point.</summary>
        Sequential,
        /// <summary>Selects an available spawn point at random.</summary>
        Random
    }

    /// <summary>Gets the active scene spawn manager, if one is present.</summary>
    public static SceneSpawnManager Instance { get; private set; }

    [SerializeField]
    private Transform[] spawnPoints;
    [SerializeField]
    private int[] spawnGroups;
    [SerializeField]
    private Vector3[] spawnRotationOffsets;
    [SerializeField]
    private AllocationMode allocationMode = AllocationMode.Random;
    [SerializeField]
    private float verticalSafetyOffset = 0.25f;

    /// <summary>Gets whether this manager has completed its initial setup.</summary>
    public bool IsReady { get; private set; }

    private NetworkManager subscribedNetworkManager;
    private bool teamsLocked = false;

    /// <summary>Checks for duplicate managers and subscribes to network scene-load events.</summary>
    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError($"More than one SceneSpawnManager exists in scene '{gameObject.scene.name}'.", this);
            enabled = false;
            return;
        }

        Instance = this;
        SubscribeToNetworkSceneEvents();
    }

    /// <summary>Unsubscribes from network scene events and clears the singleton when this manager is destroyed.</summary>
    private void OnDestroy()
    {
        if (subscribedNetworkManager != null && subscribedNetworkManager.SceneManager != null)
        {
            subscribedNetworkManager.SceneManager.OnLoadEventCompleted -= OnNetworkLoadEventCompleted;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>Assigns initial spawns to existing server-side players and marks the manager ready.</summary>
    private void Start()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsServer)
        {
            PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
            bool hasValidSpawnPoint = false;
            if (spawnPoints != null)
            {
                foreach (Transform spawnPoint in spawnPoints)
                {
                    if (spawnPoint != null)
                    {
                        hasValidSpawnPoint = true;
                        break;
                    }
                }
            }

            if (!hasValidSpawnPoint)
            {
                Debug.LogError($"No spawn points are configured in scene '{gameObject.scene.name}'.", this);
            }
            else
            {
                foreach (PlayerSpawnHandler player in players)
                {
                    if (player != null && player.IsSpawned)
                    {
                        player.ClearSpawnAssignment();
                    }
                }

                foreach (PlayerSpawnHandler player in players)
                {
                    if (player != null && player.IsSpawned)
                    {
                        AssignSpawnToPlayer(player);
                    }
                }
            }
        }

        IsReady = true;
    }

    /// <summary>Subscribes to network scene-load completion events when a listening manager is available.</summary>
    private void SubscribeToNetworkSceneEvents()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening || networkManager.SceneManager == null)
        {
            return;
        }

        subscribedNetworkManager = networkManager;
        subscribedNetworkManager.SceneManager.OnLoadEventCompleted += OnNetworkLoadEventCompleted;
    }

    /// <summary>Restores missing player objects and assigns spawns after a network scene load completes.</summary>
    /// <param name="sceneName">The name of the scene that completed loading.</param>
    /// <param name="loadSceneMode">The mode used to load the scene.</param>
    /// <param name="clientsCompleted">Client identifiers that completed loading.</param>
    /// <param name="clientsTimedOut">Client identifiers that timed out while loading.</param>
    private void OnNetworkLoadEventCompleted(
        string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        EnsureConnectedClientsHavePlayerObjects();

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
            foreach (PlayerSpawnHandler player in players)
            {
                if (player != null && player.IsSpawned && !player.HasSpawnAssignment)
                {
                    AssignSpawnToPlayer(player);
                }
            }
        }
    }

    /// <summary>Ensures each connected client has a spawned player object on the server.</summary>
    private void EnsureConnectedClientsHavePlayerObjects()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager == null || !networkManager.IsListening || !networkManager.IsServer)
        {
            return;
        }

        GameObject playerPrefab = networkManager.NetworkConfig.PlayerPrefab;
        if (playerPrefab == null)
        {
            Debug.LogError("Cannot restore missing player objects because NetworkManager has no Player Prefab.", this);
            return;
        }

        NetworkObject playerNetworkPrefab = playerPrefab.GetComponent<NetworkObject>();
        if (playerNetworkPrefab == null)
        {
            Debug.LogError($"Player Prefab '{playerPrefab.name}' has no NetworkObject component.", this);
            return;
        }

        foreach (NetworkClient client in networkManager.ConnectedClientsList)
        {
            if (client.PlayerObject != null && client.PlayerObject.IsSpawned)
            {
                continue;
            }

            NetworkObject spawnedPlayer = networkManager.SpawnManager.InstantiateAndSpawn(
                playerNetworkPrefab,
                client.ClientId,
                destroyWithScene: false,
                isPlayerObject: true);

            if (spawnedPlayer == null || !spawnedPlayer.IsSpawned)
            {
                Debug.LogError($"Failed to restore the player object for connected client {client.ClientId}.", this);
            }
            else
            {
                Debug.LogWarning(
                    $"Connected client {client.ClientId} had no player object after loading '{gameObject.scene.name}'. A replacement was spawned.",
                    this);
            }
        }
    }

    /// <summary>Assigns an available spawn point to a spawned player on the server.</summary>
    /// <param name="player">The player whose spawn assignment is to be set.</param>
    /// <param name="force"><see langword="true"/> to replace an existing assignment; otherwise, preserve it.</param>
    public void AssignSpawnToPlayer(PlayerSpawnHandler player, bool force = false)
    {
        if (player == null || !player.IsSpawned || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
        if (!force && player.HasSpawnAssignment) return;

        List<int> availableIndices = GetAvailableSpawnIndices(player);
        if (availableIndices.Count == 0)
        {
            Debug.LogError($"No spawn points are configured in scene '{gameObject.scene.name}'.", this);
            return;
        }

        int selectedIndex = allocationMode == AllocationMode.Random
            ? availableIndices[Random.Range(0, availableIndices.Count)]
            : availableIndices[0];

        int group = teamsLocked ? -1 : GetSpawnGroup(selectedIndex);
        player.SetSpawnAssignment(selectedIndex, group);
    }

    /// <summary>Randomly divides active players into balanced teams and assigns team or spectator spawns.</summary>
    /// <param name="maxPlayersPerTeam">The maximum number of players to place on either team.</param>
    /// <param name="teamAClientIds">Receives the client identifiers assigned to team A.</param>
    /// <param name="teamBClientIds">Receives the client identifiers assigned to team B.</param>
    public void AssignBalancedTeams(int maxPlayersPerTeam, out List<ulong> teamAClientIds, out List<ulong> teamBClientIds)
    {
        teamAClientIds = new List<ulong>();
        teamBClientIds = new List<ulong>();

        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;

        PlayerSpawnHandler[] allPlayers = FindObjectsByType<PlayerSpawnHandler>();
        List<PlayerSpawnHandler> activePlayers = new List<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler p in allPlayers)
        {
            if (p != null && p.IsSpawned)
            {
                p.ClearSpawnAssignment();
                activePlayers.Add(p);
            }
        }

        if (activePlayers.Count == 0) return;

        for (int i = activePlayers.Count - 1; i > 0; i--)
        {
            int swapIndex = Random.Range(0, i + 1);
            PlayerSpawnHandler temp = activePlayers[i];
            activePlayers[i] = activePlayers[swapIndex];
            activePlayers[swapIndex] = temp;
        }

        GetTeamSpawnGroups(out int teamAGroup, out int teamBGroup);

        List<int> teamASpawns = GetShuffledSpawnIndicesForGroup(teamAGroup);
        List<int> teamBSpawns = GetShuffledSpawnIndicesForGroup(teamBGroup);
        List<int> spectatorSpawns = GetShuffledSpectatorSpawnIndices(teamAGroup, teamBGroup);
        List<int> fallbackSpawns = GetAllValidSpawnIndices();

        if (fallbackSpawns.Count == 0)
        {
            Debug.LogError($"No spawn points are configured in scene '{gameObject.scene.name}'.", this);
            return;
        }

        if (teamASpawns.Count == 0) teamASpawns = new List<int>(fallbackSpawns);
        if (teamBSpawns.Count == 0) teamBSpawns = new List<int>(fallbackSpawns);
        if (spectatorSpawns.Count == 0) spectatorSpawns = new List<int>(fallbackSpawns);

        if (activePlayers.Count == 1)
        {
            PlayerSpawnHandler soloPlayer = activePlayers[0];
            bool assignToTeamA = (Random.value < 0.5f);
            if (assignToTeamA)
            {
                soloPlayer.SetSpawnAssignment(teamASpawns[0], teamAGroup);
                soloPlayer.SetTeamAssignment(1);
                teamAClientIds.Add(soloPlayer.OwnerClientId);
            }
            else
            {
                soloPlayer.SetSpawnAssignment(teamBSpawns[0], teamBGroup);
                soloPlayer.SetTeamAssignment(2);
                teamBClientIds.Add(soloPlayer.OwnerClientId);
            }

            teamsLocked = true;
            return;
        }

        int teamSize = Mathf.Min(maxPlayersPerTeam, activePlayers.Count / 2);

        for (int i = 0; i < teamSize; i++)
        {
            PlayerSpawnHandler playerA = activePlayers[i];
            int spawnIndexA = teamASpawns[i % teamASpawns.Count];
            playerA.SetSpawnAssignment(spawnIndexA, teamAGroup);
            playerA.SetTeamAssignment(1);
            teamAClientIds.Add(playerA.OwnerClientId);
        }

        for (int i = 0; i < teamSize; i++)
        {
            PlayerSpawnHandler playerB = activePlayers[teamSize + i];
            int spawnIndexB = teamBSpawns[i % teamBSpawns.Count];
            playerB.SetSpawnAssignment(spawnIndexB, teamBGroup);
            playerB.SetTeamAssignment(2);
            teamBClientIds.Add(playerB.OwnerClientId);
        }

        int spectatorIndex = 0;
        for (int i = teamSize * 2; i < activePlayers.Count; i++)
        {
            PlayerSpawnHandler specPlayer = activePlayers[i];
            int spawnIndexSpec = spectatorSpawns[spectatorIndex % spectatorSpawns.Count];
            specPlayer.SetSpawnAssignment(spawnIndexSpec, -1);
            specPlayer.SetTeamAssignment(0);
            spectatorIndex++;
        }

        teamsLocked = true;
    }

    /// <summary>Allows subsequent spawn assignments to use configured spawn groups again.</summary>
    public void ResetTeamLock()
    {
        teamsLocked = false;
    }

    /// <summary>Gets the configured spawn point at the specified index.</summary>
    /// <param name="spawnIndex">The index of the spawn point to retrieve.</param>
    /// <returns>The spawn transform at the index, or <see langword="null"/> if the index is invalid or unassigned.</returns>
    public Transform GetSpawnPoint(int spawnIndex)
    {
        if (spawnPoints == null || spawnIndex < 0 || spawnIndex >= spawnPoints.Length)
        {
            return null;
        }

        return spawnPoints[spawnIndex];
    }

    /// <summary>Gets a spawn point's safe position and rotation.</summary>
    /// <param name="spawnIndex">The index of the spawn point to retrieve.</param>
    /// <param name="position">Receives the safe spawn position or a fallback position when no point exists.</param>
    /// <param name="rotation">Receives the spawn rotation or the identity rotation when no point exists.</param>
    /// <returns><see langword="true"/> if the indexed spawn point exists; otherwise, <see langword="false"/>.</returns>
    public bool TryGetSafeSpawnTransform(int spawnIndex, out Vector3 position, out Quaternion rotation)
    {
        Transform spawnPoint = GetSpawnPoint(spawnIndex);
        if (spawnPoint == null)
        {
            position = Vector3.up * verticalSafetyOffset;
            rotation = Quaternion.identity;
            return false;
        }

        position = spawnPoint.position + Vector3.up * verticalSafetyOffset;
        rotation = GetSpawnRotation(spawnIndex);
        return true;
    }

    /// <summary>Gets the configured rotation for a spawn point, including its per-point rotation offset.</summary>
    /// <param name="spawnIndex">The index of the spawn point whose rotation is requested.</param>
    /// <returns>The spawn rotation, or the identity rotation if the spawn point is unavailable.</returns>
    public Quaternion GetSpawnRotation(int spawnIndex)
    {
        Transform spawnPoint = GetSpawnPoint(spawnIndex);
        if (spawnPoint == null) return Quaternion.identity;

        Vector3 offset = spawnRotationOffsets != null && spawnIndex < spawnRotationOffsets.Length
            ? spawnRotationOffsets[spawnIndex]
            : Vector3.zero;

        return spawnPoint.rotation * Quaternion.Euler(offset);
    }

    /// <summary>Collects the indices of all configured, non-null spawn points.</summary>
    /// <returns>A list containing the valid spawn-point indices.</returns>
    private List<int> GetAllValidSpawnIndices()
    {
        List<int> indices = new List<int>();
        if (spawnPoints == null) return indices;

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null)
            {
                indices.Add(i);
            }
        }
        return indices;
    }

    /// <summary>Collects and shuffles valid spawn indices belonging to the requested group.</summary>
    /// <param name="targetGroup">The spawn-group identifier to match.</param>
    /// <returns>A shuffled list of matching spawn-point indices.</returns>
    private List<int> GetShuffledSpawnIndicesForGroup(int targetGroup)
    {
        List<int> result = new List<int>();
        if (spawnPoints == null) return result;

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null && GetSpawnGroup(i) == targetGroup)
            {
                result.Add(i);
            }
        }

        ShuffleIntList(result);
        return result;
    }

    /// <summary>Collects and shuffles valid spawn indices that do not belong to either team group.</summary>
    /// <param name="teamAGroup">The group assigned to team A.</param>
    /// <param name="teamBGroup">The group assigned to team B.</param>
    /// <returns>A shuffled list of spectator spawn-point indices.</returns>
    private List<int> GetShuffledSpectatorSpawnIndices(int teamAGroup, int teamBGroup)
    {
        List<int> result = new List<int>();
        if (spawnPoints == null) return result;

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null)
            {
                int g = GetSpawnGroup(i);
                if (g != teamAGroup && g != teamBGroup)
                {
                    result.Add(i);
                }
            }
        }

        ShuffleIntList(result);
        return result;
    }

    /// <summary>Randomly reorders the elements of an integer list in place.</summary>
    /// <param name="list">The list to shuffle.</param>
    private void ShuffleIntList(List<int> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int swap = Random.Range(0, i + 1);
            int tmp = list[i];
            list[i] = list[swap];
            list[swap] = tmp;
        }
    }

    /// <summary>Finds unoccupied spawn indices for a player, reusing configured points if all are occupied.</summary>
    /// <param name="player">The player for whom available indices are being found.</param>
    /// <returns>A list of available spawn indices, or all valid indices if none are free.</returns>
    private List<int> GetAvailableSpawnIndices(PlayerSpawnHandler player)
    {
        List<int> allIndices = GetAllValidSpawnIndices();
        List<int> availableIndices = new List<int>();
        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();

        foreach (int index in allIndices)
        {
            bool isOccupied = false;
            foreach (PlayerSpawnHandler existingPlayer in players)
            {
                if (existingPlayer != player
                    && existingPlayer.IsSpawned
                    && existingPlayer.HasSpawnAssignment
                    && existingPlayer.AssignedSpawnIndex == index)
                {
                    isOccupied = true;
                    break;
                }
            }

            if (!isOccupied)
            {
                availableIndices.Add(index);
            }
        }

        if (availableIndices.Count > 0) return availableIndices;

        if (allIndices.Count > 0)
        {
            Debug.LogWarning($"All spawn points are occupied in scene '{gameObject.scene.name}'; reusing a point.", this);
        }

        return allIndices;
    }

    /// <summary>Gets the group identifier configured for a spawn index.</summary>
    /// <param name="spawnIndex">The index of the spawn point.</param>
    /// <returns>The configured group identifier, or zero if no group is defined for the index.</returns>
    public int GetSpawnGroup(int spawnIndex)
    {
        return spawnGroups != null && spawnIndex >= 0 && spawnIndex < spawnGroups.Length
            ? spawnGroups[spawnIndex]
            : 0;
    }

    /// <summary>Determines the first two configured non-negative spawn groups for teams A and B.</summary>
    /// <param name="teamAGroup">Receives the first group identifier, or zero when none is configured.</param>
    /// <param name="teamBGroup">Receives the second group identifier, or one when fewer than two exist.</param>
    public void GetTeamSpawnGroups(out int teamAGroup, out int teamBGroup)
    {
        teamAGroup = 0;
        teamBGroup = 1;

        if (spawnGroups == null || spawnGroups.Length == 0) return;

        List<int> distinctGroups = new List<int>();
        for (int i = 0; i < spawnGroups.Length; i++)
        {
            int g = spawnGroups[i];
            if (g >= 0 && !distinctGroups.Contains(g))
            {
                distinctGroups.Add(g);
            }
        }

        distinctGroups.Sort();
        if (distinctGroups.Count >= 1) teamAGroup = distinctGroups[0];
        if (distinctGroups.Count >= 2) teamBGroup = distinctGroups[1];
    }
}