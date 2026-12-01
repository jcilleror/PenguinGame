using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class SceneSpawnManager : MonoBehaviour
{
    public enum AllocationMode
    {
        Sequential,
        Random
    }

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

    public bool IsReady { get; private set; }

    private NetworkManager subscribedNetworkManager;
    private bool teamsLocked = false;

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

    public void ResetTeamLock()
    {
        teamsLocked = false;
    }

    public Transform GetSpawnPoint(int spawnIndex)
    {
        if (spawnPoints == null || spawnIndex < 0 || spawnIndex >= spawnPoints.Length)
        {
            return null;
        }

        return spawnPoints[spawnIndex];
    }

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

    public Quaternion GetSpawnRotation(int spawnIndex)
    {
        Transform spawnPoint = GetSpawnPoint(spawnIndex);
        if (spawnPoint == null) return Quaternion.identity;

        Vector3 offset = spawnRotationOffsets != null && spawnIndex < spawnRotationOffsets.Length
            ? spawnRotationOffsets[spawnIndex]
            : Vector3.zero;

        return spawnPoint.rotation * Quaternion.Euler(offset);
    }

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

    public int GetSpawnGroup(int spawnIndex)
    {
        return spawnGroups != null && spawnIndex >= 0 && spawnIndex < spawnGroups.Length
            ? spawnGroups[spawnIndex]
            : 0;
    }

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