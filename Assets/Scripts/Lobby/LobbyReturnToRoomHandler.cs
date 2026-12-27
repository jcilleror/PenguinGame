using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>Restores lobby panels and the local player's controls when returning to a room.</summary>
public class LobbyReturnToRoomHandler : MonoBehaviour
{
    [Header("Panels to Hide on Return")]
    [SerializeField] private List<GameObject> panelsToHide = new List<GameObject>();

    [Header("Active Lobby Room Panel to Show (Leave None for 3D Island Lobby)")]
    [SerializeField] private GameObject activeLobbyRoomPanel;

    [Header("Host-Only Controls Inside Room (Optional)")]
    [SerializeField] private GameObject startMatchButtonObject;

    /// <summary>
    /// Restores the lobby view and local player controls when returning from a tournament.
    /// </summary>
    /// <returns>A coroutine that waits for room initialization before completing restoration.</returns>
    private IEnumerator Start()
    {
        bool hasActiveSession = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
        if (!TournamentBettingManager.IsReturningFromTournament && !hasActiveSession)
        {
            yield break;
        }

        // Keep auth/lobby panels hidden during async initialization and restore camera & movement
        float elapsed = 0f;
        while (elapsed < 1.2f)
        {
            RestoreJoinedRoomView();
            RestoreLocalPlayerCameraAndMovement();
            elapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
        {
            PlayerSpawnHandler[] players = FindObjectsByType<PlayerSpawnHandler>();
            foreach (PlayerSpawnHandler player in players)
            {
                if (player != null && player.IsSpawned)
                {
                    if (SceneSpawnManager.Instance != null && !player.HasSpawnAssignment)
                    {
                        SceneSpawnManager.Instance.AssignSpawnToPlayer(player);
                    }

                    player.ResetToSpawn();
                    player.SetMovementEnabled(true);
                }
            }
        }

        yield return new WaitForSeconds(0.2f);
        RestoreJoinedRoomView();
        RestoreLocalPlayerCameraAndMovement();

        TournamentBettingManager.ConsumeReturnToLobbyFlag();
    }

    /// <summary>
    /// Hides non-room panels, displays the active room panel, and applies host-only control visibility.
    /// </summary>
    private void RestoreJoinedRoomView()
    {
        for (int i = 0; i < panelsToHide.Count; i++)
        {
            if (panelsToHide[i] != null && panelsToHide[i] != activeLobbyRoomPanel)
            {
                panelsToHide[i].SetActive(false);
            }
        }

        if (activeLobbyRoomPanel != null)
        {
            activeLobbyRoomPanel.SetActive(true);
        }

        if (startMatchButtonObject != null && NetworkManager.Singleton != null)
        {
            startMatchButtonObject.SetActive(NetworkManager.Singleton.IsServer);
        }
    }

    /// <summary>
    /// Re-enables the local player's camera, audio listener, movement components, and cursor lock.
    /// </summary>
    private void RestoreLocalPlayerCameraAndMovement()
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null)
        {
            return;
        }

        NetworkObject localPlayerObj = NetworkManager.Singleton.LocalClient.PlayerObject;
        if (localPlayerObj == null)
        {
            return;
        }

        Camera[] playerCameras = localPlayerObj.GetComponentsInChildren<Camera>(true);
        for (int i = 0; i < playerCameras.Length; i++)
        {
            if (playerCameras[i] != null)
            {
                if (!playerCameras[i].gameObject.activeSelf)
                {
                    playerCameras[i].gameObject.SetActive(true);
                }
                playerCameras[i].enabled = true;
            }
        }

        AudioListener[] playerListeners = localPlayerObj.GetComponentsInChildren<AudioListener>(true);
        for (int i = 0; i < playerListeners.Length; i++)
        {
            if (playerListeners[i] != null)
            {
                playerListeners[i].enabled = true;
            }
        }

        CharacterController cc = localPlayerObj.GetComponent<CharacterController>();
        if (cc != null && !cc.enabled)
        {
            cc.enabled = true;
        }

        MonoBehaviour[] allBehaviours = localPlayerObj.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < allBehaviours.Length; i++)
        {
            if (allBehaviours[i] != null && !allBehaviours[i].enabled)
            {
                allBehaviours[i].enabled = true;
            }
        }

        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }
}