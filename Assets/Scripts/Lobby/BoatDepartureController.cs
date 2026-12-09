using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(BoxCollider))]
public class BoatDepartureController : NetworkBehaviour
{
    [Header("Departure Settings")]
    [SerializeField] private float countdownDuration = 10f;
    [SerializeField] private int minPlayersToStart = 2;
    [SerializeField] private string playerTag = "Player";

    [Header("Countdown UI")]
    [SerializeField] private GameObject countdownContainer;
    [SerializeField] private TMP_Text countdownText;
    [SerializeField] private bool includeSecondsWord = false;

    [Header("Fallback Minigame Scenes (Used only if TournamentBettingManager is absent)")]
    [SerializeField] private List<string> minigameScenes = new List<string>
    {
        "MGparkour",
        "MGIceHokey"
    };

    private readonly HashSet<GameObject> playersOnBoat = new HashSet<GameObject>();
    private readonly List<string> availableMinigames = new List<string>();

    private readonly NetworkVariable<int> displayedSecondsLeft = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private float currentCountdown;
    private bool isCountingDown;
    private bool isTransitioning;

    private int TotalSeconds => Mathf.Max(1, Mathf.CeilToInt(countdownDuration));

    private void Awake()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        RefillMinigamePool();
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    public override void OnNetworkSpawn()
    {
        displayedSecondsLeft.OnValueChanged += HandleSecondsChanged;
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    public override void OnNetworkDespawn()
    {
        displayedSecondsLeft.OnValueChanged -= HandleSecondsChanged;
    }

    private void Update()
    {
        if (!IsServerOrHost() || isTransitioning)
        {
            return;
        }

        int activePlayers = GetActivePlayerCount();
        bool allPlayersReady = activePlayers >= Mathf.Max(1, minPlayersToStart)
            && playersOnBoat.Count >= activePlayers;

        if (allPlayersReady)
        {
            if (!isCountingDown)
            {
                isCountingDown = true;
                currentCountdown = countdownDuration;
                SetNetworkCountdownValue(TotalSeconds);
                OnCountdownStateChanged(true);
            }

            currentCountdown -= Time.deltaTime;
            int secondsLeft = Mathf.CeilToInt(Mathf.Max(0f, currentCountdown));

            if (secondsLeft != displayedSecondsLeft.Value && currentCountdown > 0f)
            {
                SetNetworkCountdownValue(Mathf.Max(1, secondsLeft));
            }

            if (currentCountdown <= 0f)
            {
                isCountingDown = false;
                isTransitioning = true;
                SetNetworkCountdownValue(-1);

                if (TournamentBettingManager.Instance != null &&
                    NetworkManager.Singleton != null &&
                    NetworkManager.Singleton.IsListening)
                {
                    TournamentBettingManager.Instance.StartTournament();
                }
                else
                {
                    LaunchMinigame(PickNextMinigameNoRepeat());
                }
            }
        }
        else if (isCountingDown)
        {
            ResetCountdown();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!IsServerOrHost() || isTransitioning)
        {
            return;
        }

        GameObject playerRoot = GetPlayerRoot(other);
        if (playerRoot != null)
        {
            playersOnBoat.Add(playerRoot);
        }
    }

    private void OnTriggerExit(Collider other)
    {
        if (!IsServerOrHost() || isTransitioning)
        {
            return;
        }

        GameObject playerRoot = GetPlayerRoot(other);
        if (playerRoot != null)
        {
            playersOnBoat.Remove(playerRoot);
        }
    }

    private GameObject GetPlayerRoot(Collider other)
    {
        PlayerController playerController = other.GetComponentInParent<PlayerController>();
        if (playerController != null)
        {
            return playerController.gameObject;
        }

        Transform currentTransform = other.transform;
        while (currentTransform != null)
        {
            if (currentTransform.CompareTag(playerTag))
            {
                return currentTransform.gameObject;
            }

            currentTransform = currentTransform.parent;
        }

        return null;
    }

    private void RefillMinigamePool()
    {
        availableMinigames.Clear();

        foreach (string sceneName in minigameScenes)
        {
            if (!string.IsNullOrWhiteSpace(sceneName))
            {
                availableMinigames.Add(sceneName);
            }
        }
    }

    private string PickNextMinigameNoRepeat()
    {
        if (availableMinigames.Count == 0)
        {
            RefillMinigamePool();
        }

        if (availableMinigames.Count == 0)
        {
            Debug.LogWarning("No minigame scenes are configured on BoatDepartureController.");
            return string.Empty;
        }

        int randomIndex = Random.Range(0, availableMinigames.Count);
        string chosenScene = availableMinigames[randomIndex];
        availableMinigames.RemoveAt(randomIndex);

        return chosenScene;
    }

    private void ResetCountdown()
    {
        isCountingDown = false;
        currentCountdown = countdownDuration;
        SetNetworkCountdownValue(-1);
        OnCountdownStateChanged(false);
    }

    private void SetNetworkCountdownValue(int value)
    {
        if (IsSpawned && IsServer)
        {
            displayedSecondsLeft.Value = value;
        }
        else
        {
            RefreshCountdownUI(value);
        }
    }

    private void HandleSecondsChanged(int previousValue, int newValue)
    {
        RefreshCountdownUI(newValue);
    }

    private void RefreshCountdownUI(int secondsLeft)
    {
        bool show = secondsLeft > 0;

        if (countdownContainer != null)
        {
            countdownContainer.SetActive(show);
        }

        if (countdownText != null)
        {
            countdownText.gameObject.SetActive(show);
            if (show)
            {
                countdownText.text = includeSecondsWord
                    ? $"{secondsLeft} of {TotalSeconds} seconds"
                    : $"{secondsLeft} of {TotalSeconds}";
            }
        }
    }

    private bool IsServerOrHost()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        return networkManager == null || !networkManager.IsListening || networkManager.IsServer;
    }

    private int GetActivePlayerCount()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsListening)
        {
            playersOnBoat.RemoveWhere(player =>
            {
                if (player == null)
                {
                    return true;
                }

                NetworkObject networkObject = player.GetComponent<NetworkObject>();
                return networkObject == null
                    || !networkObject.IsSpawned
                    || !networkManager.ConnectedClients.ContainsKey(networkObject.OwnerClientId);
            });

            return networkManager.ConnectedClients.Count;
        }

        return FindObjectsByType<PlayerController>().Length;
    }

    private void OnCountdownStateChanged(bool active)
    {
        Debug.Log(active
            ? $"All players are aboard. Departing in {countdownDuration:F1} seconds."
            : "Departure countdown cancelled because a player left the boat.");
    }

    private void LaunchMinigame(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            isTransitioning = false;
            return;
        }

        string loadableSceneName = ResolveMinigameSceneName(sceneName);
        if (string.IsNullOrEmpty(loadableSceneName))
        {
            Debug.LogError($"Cannot load minigame scene '{sceneName}'. Add its scene to the Build Settings scene list.");
            isTransitioning = false;
            return;
        }

        NetworkManager networkManager = NetworkManager.Singleton;
        if (networkManager != null && networkManager.IsListening)
        {
            if (!networkManager.NetworkConfig.EnableSceneManagement)
            {
                Debug.LogError("Cannot load the minigame for all players because Netcode scene management is disabled.");
                isTransitioning = false;
                return;
            }

            SceneEventProgressStatus status = networkManager.SceneManager.LoadScene(loadableSceneName, LoadSceneMode.Single);
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogError($"Failed to start the network scene transition to '{loadableSceneName}'. Status: {status}.");
                isTransitioning = false;
            }

            return;
        }

        SceneManager.LoadScene(loadableSceneName);
    }

    private string ResolveMinigameSceneName(string sceneName)
    {
        string resolvedSceneName = sceneName switch
        {
            "HideAndSeek" => "MGhideAndSike",
            "IceHockey" => "MGIceHokey",
            "Parkour" => "MGparkour",
            _ => sceneName
        };

        return Application.CanStreamedLevelBeLoaded(resolvedSceneName)
            ? resolvedSceneName
            : string.Empty;
    }
}