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

    public bool IsReady { get; private set; }

    private NetworkManager subscribedNetworkManager;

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

        player.SetSpawnAssignment(selectedIndex, GetSpawnGroup(selectedIndex));
    }

    public Transform GetSpawnPoint(int spawnIndex)
    {
        if (spawnPoints == null || spawnIndex < 0 || spawnIndex >= spawnPoints.Length)
        {
            return null;
        }

        return spawnPoints[spawnIndex];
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

    private List<int> GetAvailableSpawnIndices(PlayerSpawnHandler player)
    {
        List<int> allIndices = new List<int>();
        if (spawnPoints == null) return allIndices;

        for (int i = 0; i < spawnPoints.Length; i++)
        {
            if (spawnPoints[i] != null)
            {
                allIndices.Add(i);
            }
        }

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

    private int GetSpawnGroup(int spawnIndex)
    {
        return spawnGroups != null && spawnIndex < spawnGroups.Length
            ? spawnGroups[spawnIndex]
            : 0;
    }
}
