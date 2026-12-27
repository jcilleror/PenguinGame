using System.Collections.Generic;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(BoxCollider))]
/// <summary>Starts the tournament or a fallback minigame when all active players board the boat.</summary>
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

    /// <summary>
    /// Gets the displayed countdown duration rounded up to at least one second.
    /// </summary>
    /// <value>The configured departure countdown duration rounded up to a positive whole number.</value>
    private int TotalSeconds => Mathf.Max(1, Mathf.CeilToInt(countdownDuration));

    /// <summary>
    /// Configures the boat trigger, initializes the fallback minigame pool, and refreshes its UI.
    /// </summary>
    private void Awake()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        RefillMinigamePool();
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    /// <summary>
    /// Subscribes to replicated countdown changes and initializes the countdown display.
    /// </summary>
    public override void OnNetworkSpawn()
    {
        displayedSecondsLeft.OnValueChanged += HandleSecondsChanged;
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    /// <summary>
    /// Removes the replicated countdown listener when this network object despawns.
    /// </summary>
    public override void OnNetworkDespawn()
    {
        displayedSecondsLeft.OnValueChanged -= HandleSecondsChanged;
    }

    /// <summary>
    /// Tracks player readiness, advances the departure countdown, and starts the next tournament or minigame.
    /// </summary>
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

    /// <summary>
    /// Adds a player entering the boat trigger to the set of players aboard.
    /// </summary>
    /// <param name="other">The collider that entered the boat trigger.</param>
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

    /// <summary>
    /// Removes a player leaving the boat trigger from the set of players aboard.
    /// </summary>
    /// <param name="other">The collider that exited the boat trigger.</param>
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

    /// <summary>
    /// Finds the player root associated with a collider using its player component or configured tag.
    /// </summary>
    /// <param name="other">The collider whose owning player should be found.</param>
    /// <returns>The player root object, or <see langword="null"/> if no player is found.</returns>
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

    /// <summary>
    /// Rebuilds the fallback minigame pool from the configured, non-empty scene names.
    /// </summary>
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

    /// <summary>
    /// Selects and removes a random fallback minigame scene so it is not repeated until the pool is refilled.
    /// </summary>
    /// <returns>The selected scene name, or an empty string when no scenes are configured.</returns>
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

    /// <summary>
    /// Cancels the active departure countdown and hides its replicated display.
    /// </summary>
    private void ResetCountdown()
    {
        isCountingDown = false;
        currentCountdown = countdownDuration;
        SetNetworkCountdownValue(-1);
        OnCountdownStateChanged(false);
    }

    /// <summary>
    /// Sets the replicated countdown value on the server or refreshes the local UI otherwise.
    /// </summary>
    /// <param name="value">The seconds to display, or a non-positive value to hide the countdown.</param>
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

    /// <summary>
    /// Refreshes the countdown UI after its networked value changes.
    /// </summary>
    /// <param name="previousValue">The previously replicated countdown value.</param>
    /// <param name="newValue">The newly replicated countdown value.</param>
    private void HandleSecondsChanged(int previousValue, int newValue)
    {
        RefreshCountdownUI(newValue);
    }

    /// <summary>
    /// Shows or hides the countdown UI and updates its text for the supplied remaining time.
    /// </summary>
    /// <param name="secondsLeft">The remaining countdown seconds, or a non-positive value to hide it.</param>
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

    /// <summary>
    /// Determines whether this instance may control authoritative departure state.
    /// </summary>
    /// <returns><see langword="true"/> when offline or when this instance is the network server.</returns>
    private bool IsServerOrHost()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        return networkManager == null || !networkManager.IsListening || networkManager.IsServer;
    }

    /// <summary>
    /// Counts active players and removes stale network player references from the boat set.
    /// </summary>
    /// <returns>The number of connected network clients or, offline, discovered player controllers.</returns>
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

    /// <summary>
    /// Logs whether the departure countdown began or was cancelled.
    /// </summary>
    /// <param name="active">Whether the countdown has become active.</param>
    private void OnCountdownStateChanged(bool active)
    {
        Debug.Log(active
            ? $"All players are aboard. Departing in {countdownDuration:F1} seconds."
            : "Departure countdown cancelled because a player left the boat.");
    }

    /// <summary>
    /// Loads a fallback minigame locally or through Netcode scene management.
    /// </summary>
    /// <param name="sceneName">The configured fallback minigame scene name.</param>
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

    /// <summary>
    /// Maps known catalog aliases to build scene names and verifies that the resolved scene can load.
    /// </summary>
    /// <param name="sceneName">The catalog scene name or scene alias to resolve.</param>
    /// <returns>The loadable scene name, or an empty string if the scene is unavailable.</returns>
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