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

    [Header("Minigame Scenes")]
    [SerializeField] private List<string> minigameScenes = new List<string>
    {
        "MGhideAndSike",
        "MGiceHokey",
        "MGparkour"
    };

    // Players currently inside the boat's boarding area.
    private readonly HashSet<GameObject> playersOnBoat = new HashSet<GameObject>();

    // Minigames remaining in the current cycle, preventing repeats until all have been selected.
    private readonly List<string> availableMinigames = new List<string>();

    // Synchronized remaining seconds (-1 when countdown is inactive).
    private readonly NetworkVariable<int> displayedSecondsLeft = new NetworkVariable<int>(
        -1,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    private float currentCountdown;
    private bool isCountingDown;
    private bool isTransitioning;

    private int TotalSeconds => Mathf.Max(1, Mathf.CeilToInt(countdownDuration));

    /// <summary>
    /// Configures the boarding collider and initializes the minigame selection cycle.
    /// </summary>
    private void Awake()
    {
        GetComponent<BoxCollider>().isTrigger = true;
        RefillMinigamePool();
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    /// <summary>
    /// Subscribes to network countdown updates when the object spawns.
    /// </summary>
    public override void OnNetworkSpawn()
    {
        displayedSecondsLeft.OnValueChanged += HandleSecondsChanged;
        RefreshCountdownUI(displayedSecondsLeft.Value);
    }

    /// <summary>
    /// Unsubscribes from network countdown updates when the object despawns.
    /// </summary>
    public override void OnNetworkDespawn()
    {
        displayedSecondsLeft.OnValueChanged -= HandleSecondsChanged;
    }

    /// <summary>
    /// Starts the departure countdown once every active player is aboard and loads a minigame when it expires.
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
                LaunchMinigame(PickNextMinigameNoRepeat());
            }
        }
        else if (isCountingDown)
        {
            ResetCountdown();
        }
    }

    /// <summary>
    /// Adds a player to the boarding set when one of their colliders enters the boat zone.
    /// </summary>
    /// <param name="other">The collider that entered the boarding zone.</param>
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
    /// Removes a player from the boarding set when they leave the boat zone.
    /// </summary>
    /// <param name="other">The collider that left the boarding zone.</param>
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
    /// Resolves a collider to its player object using the player controller or configured tag.
    /// </summary>
    /// <param name="other">The collider detected by the boarding zone.</param>
    /// <returns>The root player object, or <see langword="null"/> when the collider is not a player.</returns>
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
    /// Refills the selection pool with each non-empty configured minigame scene.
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
    /// Selects a random minigame without repeating one until every configured scene has been selected.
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
    /// Cancels the countdown and restores its starting duration when a player leaves the boat.
    /// </summary>
    private void ResetCountdown()
    {
        isCountingDown = false;
        currentCountdown = countdownDuration;
        SetNetworkCountdownValue(-1);
        OnCountdownStateChanged(false);
    }

    /// <summary>
    /// Updates the synchronized countdown value when spawned on the server, or updates local UI offline.
    /// </summary>
    /// <param name="value">Remaining seconds to display, or -1 to hide the countdown.</param>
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
    /// Reacts to changes in the synchronized countdown seconds value.
    /// </summary>
    /// <param name="previousValue">Previous countdown value.</param>
    /// <param name="newValue">Updated countdown value.</param>
    private void HandleSecondsChanged(int previousValue, int newValue)
    {
        RefreshCountdownUI(newValue);
    }

    /// <summary>
    /// Updates the visibility and text of the countdown UI in the format "X de Y".
    /// </summary>
    /// <param name="secondsLeft">Remaining seconds to display, or -1 when hidden.</param>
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
                    ? $"{secondsLeft} de {TotalSeconds} segundos"
                    : $"{secondsLeft} de {TotalSeconds}";
            }
        }
    }

    /// <summary>
    /// Determines whether this instance is allowed to manage the departure flow.
    /// </summary>
    /// <returns>True offline or on the network server; otherwise, false.</returns>
    private bool IsServerOrHost()
    {
        NetworkManager networkManager = NetworkManager.Singleton;
        return networkManager == null || !networkManager.IsListening || networkManager.IsServer;
    }

    /// <summary>
    /// Gets the connected network player count, or counts player controllers when running offline.
    /// </summary>
    /// <returns>The number of players currently active in the session.</returns>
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

        return FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Length;
    }

    /// <summary>
    /// Logs when the departure countdown starts or is cancelled.
    /// </summary>
    /// <param name="active">Whether the countdown is active.</param>
    private void OnCountdownStateChanged(bool active)
    {
        Debug.Log(active
            ? $"All players are aboard. Departing in {countdownDuration:F1} seconds."
            : "Departure countdown cancelled because a player left the boat.");
    }

    /// <summary>
    /// Loads the selected minigame locally or synchronizes the scene transition through Netcode.
    /// </summary>
    /// <param name="sceneName">The configured name of the minigame scene to load.</param>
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
    /// Resolves legacy Inspector values to the actual scene names and verifies that the scene can be loaded.
    /// </summary>
    /// <param name="sceneName">The configured or legacy minigame scene name.</param>
    /// <returns>A loadable scene name, or an empty string when no matching scene is available.</returns>
    private string ResolveMinigameSceneName(string sceneName)
    {
        string resolvedSceneName = sceneName switch
        {
            "HideAndSeek" => "MGhideAndSike",
            "IceHockey" => "MGiceHokey",
            "Parkour" => "MGparkour",
            _ => sceneName
        };

        return Application.CanStreamedLevelBeLoaded(resolvedSceneName)
            ? resolvedSceneName
            : string.Empty;
    }
}