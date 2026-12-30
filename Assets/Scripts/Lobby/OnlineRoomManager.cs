using System;
using System.Threading.Tasks;
using TMPro;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Creates, joins, manages, and leaves online multiplayer rooms.</summary>
public class OnlineRoomManager : MonoBehaviour
{
    [Header("Room Settings")]
    [SerializeField] private int maxPlayers = 8;
    [SerializeField] private string defaultRoomName = "PenguinRoom";

    [Header("UI References (Optional)")]
    [SerializeField] private Button createRoomButton;
    [SerializeField] private Button joinRoomButton;
    [SerializeField] private TMP_InputField joinCodeInputField;
    [SerializeField] private TMP_Text roomCodeText;
    [SerializeField] private TMP_Text statusText;

    private static ISession currentSession;
    private ISession subscribedSession;
    private bool isInitialized;
    private bool isBusy;

    /// <summary>
    /// Registers the room creation and joining button handlers when this component awakens.
    /// </summary>
    private void Awake()
    {
        if (createRoomButton != null)
        {
            createRoomButton.onClick.AddListener(OnCreateRoomClicked);
        }

        if (joinRoomButton != null)
        {
            joinRoomButton.onClick.AddListener(OnJoinRoomClicked);
        }
    }

    /// <summary>
    /// Initializes online services on startup and subscribes to an existing session, if present.
    /// </summary>
    private async void Start()
    {
        await InitializeServicesAsync();
        if (currentSession != null)
        {
            SubscribeToSessionEvents(currentSession);
        }
    }

    /// <summary>
    /// Removes button listeners and session event subscriptions when this component is destroyed.
    /// </summary>
    private void OnDestroy()
    {
        if (createRoomButton != null)
        {
            createRoomButton.onClick.RemoveListener(OnCreateRoomClicked);
        }

        if (joinRoomButton != null)
        {
            joinRoomButton.onClick.RemoveListener(OnJoinRoomClicked);
        }

        UnsubscribeFromSessionEvents(subscribedSession);
    }

    /// <summary>
    /// Initializes Unity Gaming Services and signs in anonymously so the player can create or join sessions.
    /// </summary>
    /// <returns>A task that completes after service initialization and anonymous sign-in have finished.</returns>
    public async Task InitializeServicesAsync()
    {
        if (isInitialized)
        {
            return;
        }

        try
        {
            SetStatus("Initializing services...");

            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                await UnityServices.InitializeAsync();
            }

            if (!AuthenticationService.Instance.IsSignedIn)
            {
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
            }

            isInitialized = true;
            SetStatus("Ready");
        }
        catch (Exception ex)
        {
            SetStatus("Auth/Services error: " + ex.Message);
            Debug.LogError($"[OnlineRoomManager] Failed to initialize services: {ex}");
        }
    }

    /// <summary>
    /// Creates a room in response to the configured UI button being clicked.
    /// </summary>
    public async void OnCreateRoomClicked()
    {
        await CreateRoomAsync();
    }

    /// <summary>
    /// Reads the configured join-code input and joins the corresponding room.
    /// </summary>
    public async void OnJoinRoomClicked()
    {
        string code = joinCodeInputField != null ? joinCodeInputField.text.Trim() : string.Empty;
        await JoinRoomByCodeAsync(code);
    }

    /// <summary>
    /// Creates a new multiplayer session with Relay networking enabled and displays the join code.
    /// </summary>
    /// <returns>A task that completes after room creation has succeeded or failed.</returns>
    public async Task CreateRoomAsync()
    {
        if (isBusy)
        {
            return;
        }

        isBusy = true;
        SetInteractable(false);

        try
        {
            await InitializeServicesAsync();
            if (!isInitialized)
            {
                return;
            }

            await LeaveCurrentSessionAsync();

            SetStatus("Creating room...");

            var options = new SessionOptions
            {
                Name = defaultRoomName,
                MaxPlayers = maxPlayers
            }.WithRelayNetwork();

            currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            SubscribeToSessionEvents(currentSession);

            string joinCode = currentSession.Code;
            if (roomCodeText != null)
            {
                roomCodeText.text = $"Code: {joinCode}";
            }

            SetStatus($"Room created ({currentSession.Players.Count}/{maxPlayers})");
            Debug.Log($"[OnlineRoomManager] Session created. ID: {currentSession.Id}, Code: {joinCode}");
        }
        catch (Exception ex)
        {
            SetStatus("Create failed: " + ex.Message);
            Debug.LogError($"[OnlineRoomManager] Error creating room: {ex}");
        }
        finally
        {
            isBusy = false;
            SetInteractable(true);
        }
    }

    /// <summary>
    /// Joins an existing multiplayer session using its room/join code.
    /// </summary>
    /// <param name="joinCode">The room code used to locate the multiplayer session.</param>
    /// <returns>A task that completes after the join attempt has succeeded or failed.</returns>
    public async Task JoinRoomByCodeAsync(string joinCode)
    {
        if (isBusy)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(joinCode))
        {
            SetStatus("Enter a room code first.");
            return;
        }

        isBusy = true;
        SetInteractable(false);

        try
        {
            await InitializeServicesAsync();
            if (!isInitialized)
            {
                return;
            }

            await LeaveCurrentSessionAsync();

            SetStatus("Joining room...");

            string normalizedCode = joinCode.Trim().ToUpperInvariant();
            currentSession = await MultiplayerService.Instance.JoinSessionByCodeAsync(normalizedCode);
            SubscribeToSessionEvents(currentSession);

            if (roomCodeText != null)
            {
                roomCodeText.text = $"Code: {currentSession.Code}";
            }

            SetStatus($"Joined room ({currentSession.Players.Count}/{currentSession.MaxPlayers})");
            Debug.Log($"[OnlineRoomManager] Joined session. ID: {currentSession.Id}, Code: {currentSession.Code}");
        }
        catch (Exception ex)
        {
            SetStatus("Join failed: " + ex.Message);
            Debug.LogError($"[OnlineRoomManager] Error joining room '{joinCode}': {ex}");
        }
        finally
        {
            isBusy = false;
            SetInteractable(true);
        }
    }

    /// <summary>
    /// Leaves the active session cleanly if one exists.
    /// </summary>
    /// <returns>A task that completes after the active session has been left, if present.</returns>
    public async Task LeaveCurrentSessionAsync()
    {
        if (currentSession == null)
        {
            return;
        }

        ISession sessionToLeave = currentSession;
        currentSession = null;

        UnsubscribeFromSessionEvents(sessionToLeave);

        try
        {
            await sessionToLeave.LeaveAsync();
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[OnlineRoomManager] Error leaving session: {ex.Message}");
        }
    }

    /// <summary>
    /// Attaches this manager's handlers to the specified session events.
    /// </summary>
    /// <param name="session">The session whose player and removal events should be observed.</param>
    private void SubscribeToSessionEvents(ISession session)
    {
        if (session == null || subscribedSession == session)
        {
            return;
        }

        if (subscribedSession != null)
        {
            UnsubscribeFromSessionEvents(subscribedSession);
        }

        session.PlayerJoined += HandlePlayerJoined;
        session.PlayerHasLeft += HandlePlayerLeft;
        session.RemovedFromSession += HandleRemovedFromSession;
        subscribedSession = session;
    }

    /// <summary>
    /// Detaches this manager's handlers from the specified session events.
    /// </summary>
    /// <param name="session">The session from which event handlers should be removed.</param>
    private void UnsubscribeFromSessionEvents(ISession session)
    {
        if (session == null)
        {
            return;
        }

        session.PlayerJoined -= HandlePlayerJoined;
        session.PlayerHasLeft -= HandlePlayerLeft;
        session.RemovedFromSession -= HandleRemovedFromSession;

        if (subscribedSession == session)
        {
            subscribedSession = null;
        }
    }

    /// <summary>
    /// Updates the room status when a player joins the current session.
    /// </summary>
    /// <param name="playerId">The identifier of the player who joined.</param>
    private void HandlePlayerJoined(string playerId)
    {
        if (currentSession != null)
        {
            SetStatus($"Player joined ({currentSession.Players.Count}/{currentSession.MaxPlayers})");
        }
    }

    /// <summary>
    /// Updates the room status when a player leaves the current session.
    /// </summary>
    /// <param name="playerId">The identifier of the player who left.</param>
    private void HandlePlayerLeft(string playerId)
    {
        if (currentSession != null)
        {
            SetStatus($"Player left ({currentSession.Players.Count}/{currentSession.MaxPlayers})");
        }
    }

    /// <summary>
    /// Clears the current session reference and displays a disconnection status.
    /// </summary>
    private void HandleRemovedFromSession()
    {
        currentSession = null;
        SetStatus("Disconnected from room.");
    }

    /// <summary>
    /// Enables or disables the room creation, joining, and join-code controls.
    /// </summary>
    /// <param name="interactable">Whether the controls should accept user input.</param>
    private void SetInteractable(bool interactable)
    {
        if (createRoomButton != null)
        {
            createRoomButton.interactable = interactable;
        }

        if (joinRoomButton != null)
        {
            joinRoomButton.interactable = interactable;
        }

        if (joinCodeInputField != null)
        {
            joinCodeInputField.interactable = interactable;
        }
    }

    /// <summary>
    /// Displays a status message in the optional status text field.
    /// </summary>
    /// <param name="message">The status message to display.</param>
    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    /// <summary>
    /// Creates a multiplayer room using the supplied name, player limit, and privacy setting.
    /// </summary>
    /// <param name="roomName">The desired room name, or an empty value to use the configured default.</param>
    /// <param name="roomMaxPlayers">The requested maximum number of players, clamped to the supported range.</param>
    /// <param name="isPrivate">Whether the created room should be private.</param>
    /// <returns>A task that completes after room creation has succeeded or failed.</returns>
    public async Task CreateRoomAsync(string roomName, int roomMaxPlayers, bool isPrivate)
    {
        if (isBusy)
        {
            return;
        }

        isBusy = true;
        SetInteractable(false);

        try
        {
            await InitializeServicesAsync();
            if (!isInitialized)
            {
                return;
            }

            await LeaveCurrentSessionAsync();

            SetStatus("Creating room...");

            string finalName = string.IsNullOrWhiteSpace(roomName) ? defaultRoomName : roomName.Trim();
            int finalMaxPlayers = Mathf.Clamp(roomMaxPlayers > 0 ? roomMaxPlayers : maxPlayers, 2, 8);

            var options = new SessionOptions
            {
                Name = finalName,
                MaxPlayers = finalMaxPlayers,
                IsPrivate = isPrivate
            }.WithRelayNetwork();

            currentSession = await MultiplayerService.Instance.CreateSessionAsync(options);
            SubscribeToSessionEvents(currentSession);

            string joinCode = currentSession.Code;
            if (roomCodeText != null)
            {
                roomCodeText.text = $"Code: {joinCode}";
            }

            SetStatus($"Room created ({currentSession.Players.Count}/{finalMaxPlayers})");
            Debug.Log($"[OnlineRoomManager] Session '{finalName}' created (Private={isPrivate}). ID: {currentSession.Id}, Code: {joinCode}");
        }
        catch (Exception ex)
        {
            SetStatus("Create failed: " + ex.Message);
            Debug.LogError($"[OnlineRoomManager] Error creating room: {ex}");
        }
        finally
        {
            isBusy = false;
            SetInteractable(true);
        }
    }
} 