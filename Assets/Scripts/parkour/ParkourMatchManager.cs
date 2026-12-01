using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class ParkourMatchManager : NetworkBehaviour
{
    public static ParkourMatchManager Instance { get; private set; }

    public enum RaceState
    {
        WaitingForBetting,
        Countdown,
        Racing,
        Finished
    }

    [Header("Parkour Round Settings")]
    [SerializeField] private float postMatchAdvanceDelay = 3.5f;
    [SerializeField] private bool useStartCountdown = true;

    [Header("Optional HUD References (Auto-created if left empty)")]
    [SerializeField] private TextMeshProUGUI statusBannerText;

    private NetworkVariable<RaceState> currentRaceState = new NetworkVariable<RaceState>(RaceState.WaitingForBetting);

    private bool raceStarted = false;
    private bool winnerDeclared = false;
    private bool allClientsFinishedLoadingScene = false;
    private Canvas fallbackCanvas;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        EnsureBannerUI();
    }

    private void EnsureBannerUI()
    {
        if (statusBannerText != null)
        {
            statusBannerText.gameObject.SetActive(false);
            return;
        }

        GameObject canvasObj = new GameObject("ParkourStatusCanvas");
        canvasObj.transform.SetParent(transform);

        fallbackCanvas = canvasObj.AddComponent<Canvas>();
        fallbackCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        fallbackCanvas.sortingOrder = 500;

        CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        GameObject textObj = new GameObject("ParkourBannerText");
        textObj.transform.SetParent(canvasObj.transform, false);

        RectTransform rect = textObj.AddComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.1f, 0.72f);
        rect.anchorMax = new Vector2(0.9f, 0.90f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        statusBannerText = textObj.AddComponent<TextMeshProUGUI>();
        statusBannerText.alignment = TextAlignmentOptions.Center;
        statusBannerText.fontSize = 64;
        statusBannerText.fontStyle = FontStyles.Bold;
        statusBannerText.color = Color.white;
        statusBannerText.outlineWidth = 0.25f;
        statusBannerText.outlineColor = new Color(0.05f, 0.12f, 0.25f, 1f);
        statusBannerText.raycastTarget = false;
        statusBannerText.gameObject.SetActive(false);
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        currentRaceState.OnValueChanged += OnRaceStateChanged;

        if (IsServer)
        {
            if (NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted += OnNetworkSceneLoadCompleted;
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay += HandleAllPlayersReadyFromBetting;
            }

            StartCoroutine(InitializeParkourRoundRoutine());
        }
        else
        {
            ApplyCursorState(currentRaceState.Value);
        }
    }

    public override void OnNetworkDespawn()
    {
        currentRaceState.OnValueChanged -= OnRaceStateChanged;

        if (IsServer)
        {
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.SceneManager != null)
            {
                NetworkManager.Singleton.SceneManager.OnLoadEventCompleted -= OnNetworkSceneLoadCompleted;
            }

            if (TournamentBettingManager.Instance != null)
            {
                TournamentBettingManager.Instance.OnAllPlayersReadyToPlay -= HandleAllPlayersReadyFromBetting;
            }
        }

        base.OnNetworkDespawn();
    }

    private void OnNetworkSceneLoadCompleted(
        string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted,
        List<ulong> clientsTimedOut)
    {
        if (!IsServer) return;
        allClientsFinishedLoadingScene = true;
    }

    private IEnumerator InitializeParkourRoundRoutine()
    {
        float waited = 0f;
        while (!allClientsFinishedLoadingScene && waited < 0.6f)
        {
            waited += Time.deltaTime;
            yield return null;
        }

        allClientsFinishedLoadingScene = true;
        yield return null;

        ResetAllPlayersPosition();
        SetAllPlayersMovementLock(false);

        if (TournamentBettingManager.Instance == null)
        {
            StartRaceSequence();
        }
        else if (!TournamentBettingManager.Instance.IsBettingPhaseActive.Value &&
                 TournamentBettingManager.Instance.PlayersData.Count > 0)
        {
            bool allReady = true;
            for (int i = 0; i < TournamentBettingManager.Instance.PlayersData.Count; i++)
            {
                if (!TournamentBettingManager.Instance.PlayersData[i].IsReady)
                {
                    allReady = false;
                    break;
                }
            }

            if (allReady)
            {
                StartRaceSequence();
            }
        }
    }

    private void HandleAllPlayersReadyFromBetting()
    {
        if (!IsServer || raceStarted) return;
        StartRaceSequence();
    }

    private void StartRaceSequence()
    {
        if (!IsServer || raceStarted) return;
        raceStarted = true;
        StartCoroutine(ParkourStartCountdownRoutine());
    }

    private IEnumerator ParkourStartCountdownRoutine()
    {
        currentRaceState.Value = RaceState.Countdown;
        ResetAllPlayersPosition();
        SetAllPlayersMovementLock(false);

        if (useStartCountdown)
        {
            yield return new WaitForSeconds(0.35f);
            ShowBannerClientRpc("3");
            yield return new WaitForSeconds(1f);
            ShowBannerClientRpc("2");
            yield return new WaitForSeconds(1f);
            ShowBannerClientRpc("1");
            yield return new WaitForSeconds(1f);
        }

        ShowBannerClientRpc("GO!");
        currentRaceState.Value = RaceState.Racing;
        SetAllPlayersMovementLock(true);

        yield return new WaitForSeconds(0.9f);
        if (!winnerDeclared)
        {
            HideBannerClientRpc();
        }
    }

    public void RegisterFirstPlayerToFinish(ulong winnerClientId)
    {
        if (!IsServer || winnerDeclared) return;
        if (currentRaceState.Value != RaceState.Racing) return;

        winnerDeclared = true;
        currentRaceState.Value = RaceState.Finished;

        SetAllPlayersMovementLock(false);

        string winnerName = $"PLAYER {winnerClientId}";
        if (TournamentBettingManager.Instance != null)
        {
            if (TournamentBettingManager.Instance.TryGetPlayerData(winnerClientId, out PlayerFishData data) &&
                !string.IsNullOrWhiteSpace(data.PlayerName.ToString()))
            {
                winnerName = data.PlayerName.ToString();
            }

            TournamentBettingManager.Instance.ResolveIndividualMinigame(winnerClientId);
        }

        ShowBannerClientRpc($"{winnerName.ToUpperInvariant()} FINISHED FIRST!");
        StartCoroutine(PostParkourAdvanceRoutine());
    }

    private IEnumerator PostParkourAdvanceRoutine()
    {
        yield return new WaitForSeconds(postMatchAdvanceDelay);
        HideBannerClientRpc();

        if (TournamentBettingManager.Instance != null)
        {
            TournamentBettingManager.Instance.AdvanceToNextRound();
        }
    }

    private void OnRaceStateChanged(RaceState previousState, RaceState newState)
    {
        ApplyCursorState(newState);
    }

    private void ApplyCursorState(RaceState state)
    {
        if (state == RaceState.Racing)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else if (state == RaceState.Finished)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    [ClientRpc]
    private void ShowBannerClientRpc(string message)
    {
        if (statusBannerText == null) return;
        statusBannerText.text = message;
        statusBannerText.gameObject.SetActive(true);
    }

    [ClientRpc]
    private void HideBannerClientRpc()
    {
        if (statusBannerText != null)
        {
            statusBannerText.gameObject.SetActive(false);
        }
    }

    private void SetAllPlayersMovementLock(bool canMove)
    {
        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        foreach (PlayerSpawnHandler player in players)
        {
            if (player != null)
            {
                player.SetMovementEnabledClientRpc(canMove);
            }
        }
    }

    private void ResetAllPlayersPosition()
    {
        if (!IsServer) return;

        PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
        List<ulong> clientIds = new List<ulong>();
        List<Vector3> positions = new List<Vector3>();
        List<Quaternion> rotations = new List<Quaternion>();

        foreach (PlayerSpawnHandler player in players)
        {
            if (player == null || !player.IsSpawned) continue;

            if (SceneSpawnManager.Instance != null && !player.HasSpawnAssignment)
            {
                SceneSpawnManager.Instance.AssignSpawnToPlayer(player);
            }

            if (SceneSpawnManager.Instance != null &&
                player.HasSpawnAssignment &&
                SceneSpawnManager.Instance.TryGetSafeSpawnTransform(player.AssignedSpawnIndex, out Vector3 safePos, out Quaternion safeRot))
            {
                clientIds.Add(player.OwnerClientId);
                positions.Add(safePos);
                rotations.Add(safeRot);
            }

            player.ResetToSpawnClientRpc();
        }

        if (clientIds.Count > 0)
        {
            TeleportPlayersDirectClientRpc(clientIds.ToArray(), positions.ToArray(), rotations.ToArray());
        }
    }

    [ClientRpc]
    private void TeleportPlayersDirectClientRpc(ulong[] clientIds, Vector3[] positions, Quaternion[] rotations)
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null) return;

        ulong localId = NetworkManager.Singleton.LocalClientId;
        NetworkObject localPlayerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
        if (localPlayerObj == null) return;

        for (int i = 0; i < clientIds.Length; i++)
        {
            if (clientIds[i] != localId) continue;

            CharacterController cc = localPlayerObj.GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;

            Rigidbody rb = localPlayerObj.GetComponent<Rigidbody>();
            if (rb != null)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }

            localPlayerObj.transform.SetPositionAndRotation(positions[i], rotations[i]);

            if (cc != null) cc.enabled = true;
            break;
        }
    }
}