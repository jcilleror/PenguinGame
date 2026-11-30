using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public class HockeyPlayerSpawn : NetworkBehaviour
{
    public enum PlayerTeamRole : byte
    {
        Spectator = 0,
        TeamA = 1,
        TeamB = 2
    }

    [Header("Movement Scripts to Freeze During Countdown / Game Over / Spectator")]
    [SerializeField]
    private MonoBehaviour[] movementScriptsToFreeze;

    [Header("Visuals & Camera to Toggle in Spectator Mode")]
    [Tooltip("Root visual model (e.g., ClayerPlaceHolder) to hide when spectating")]
    [SerializeField]
    private GameObject visualModelRoot;
    [Tooltip("Player's own camera to disable when spectating")]
    [SerializeField]
    private Camera playerCamera;

    private NetworkVariable<PlayerTeamRole> assignedRole = new NetworkVariable<PlayerTeamRole>(PlayerTeamRole.Spectator);
    private NetworkVariable<int> assignedSlotIndex = new NetworkVariable<int>(0);

    public PlayerTeamRole CurrentRole => assignedRole.Value;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        assignedRole.OnValueChanged += OnRoleChanged;
        assignedSlotIndex.OnValueChanged += OnSlotChanged;

        if (visualModelRoot == null)
        {
            Transform visual = transform.Find("ClayerPlaceHolder");
            if (visual != null) visualModelRoot = visual.gameObject;
        }

        if (playerCamera == null && IsOwner)
        {
            playerCamera = GetComponentInChildren<Camera>(true);
        }

        ApplyRoleVisualsAndSpawn();
    }

    public override void OnNetworkDespawn()
    {
        assignedRole.OnValueChanged -= OnRoleChanged;
        assignedSlotIndex.OnValueChanged -= OnSlotChanged;
        base.OnNetworkDespawn();
    }

    /// <summary>
    /// Called on the Server by HockeyScoreManager during random team assignment.
    /// </summary>
    public void ServerAssignRole(PlayerTeamRole role, int slotIndex)
    {
        if (!IsServer) return;
        assignedRole.Value = role;
        assignedSlotIndex.Value = slotIndex;
        ApplyAssignedRoleClientRpc(role, slotIndex);
    }

    [ClientRpc]
    private void ApplyAssignedRoleClientRpc(PlayerTeamRole role, int slotIndex)
    {
        ApplyRoleVisualsAndSpawn(role, slotIndex);
    }

    private void OnRoleChanged(PlayerTeamRole previousValue, PlayerTeamRole newValue)
    {
        ApplyRoleVisualsAndSpawn();
    }

    private void OnSlotChanged(int previousValue, int newValue)
    {
        ApplyRoleVisualsAndSpawn();
    }

    public void ApplyRoleVisualsAndSpawn()
    {
        ApplyRoleVisualsAndSpawn(assignedRole.Value, assignedSlotIndex.Value);
    }

    private void ApplyRoleVisualsAndSpawn(PlayerTeamRole role, int slotIndex)
    {
        bool isSpectator = (role == PlayerTeamRole.Spectator);

        // Hide penguin mesh & disable colliders on ALL clients for spectators
        if (visualModelRoot != null)
        {
            visualModelRoot.SetActive(!isSpectator);
        }

        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            col.enabled = !isSpectator;
        }

        if (!IsOwner) return;

        // Toggle local player camera vs stadium SpectatorCamera
        if (playerCamera != null)
        {
            playerCamera.gameObject.SetActive(!isSpectator);
        }

        if (HockeyScoreManager.Instance != null)
        {
            HockeyScoreManager.Instance.SetSpectatorCameraActive(isSpectator);
        }

        if (isSpectator)
        {
            SetMovementEnabled(false);
            // Park spectator root safely out of the rink
            TeleportTo(new Vector3(0f, -20f, 0f), Quaternion.identity);
        }
        else
        {
            TeleportToAssignedSpawn(role, slotIndex);
            bool canMove = HockeyScoreManager.Instance != null && HockeyScoreManager.Instance.IsMatchPlayable();
            SetMovementEnabled(canMove);
        }
    }

    public void TeleportToAssignedSpawn()
    {
        TeleportToAssignedSpawn(assignedRole.Value, assignedSlotIndex.Value);
    }

    private void TeleportToAssignedSpawn(PlayerTeamRole role, int slotIndex)
    {
        if (role == PlayerTeamRole.Spectator || HockeyScoreManager.Instance == null) return;

        Transform spawnPoint = HockeyScoreManager.Instance.GetSpawnPointForRole(role, slotIndex);
        if (spawnPoint != null)
        {
            // Keep 180 degree Y flip for Team A so they face the center rink
            Quaternion targetRotation = (role == PlayerTeamRole.TeamA)
                ? spawnPoint.rotation * Quaternion.Euler(0f, 180f, 0f)
                : spawnPoint.rotation;

            TeleportTo(spawnPoint.position, targetRotation);
        }
    }

    [ClientRpc]
    public void ResetToSpawnClientRpc()
    {
        if (!IsOwner) return;
        if (assignedRole.Value == PlayerTeamRole.Spectator) return;
        TeleportToAssignedSpawn();
    }

    [ClientRpc]
    public void SetMovementLockClientRpc(bool canMove)
    {
        if (!IsOwner) return;

        // Spectators remain locked even during Playing state
        if (assignedRole.Value == PlayerTeamRole.Spectator)
        {
            SetMovementEnabled(false);
            return;
        }

        SetMovementEnabled(canMove);
    }

    public void SetMovementEnabled(bool canMove)
    {
        if (movementScriptsToFreeze != null)
        {
            foreach (MonoBehaviour script in movementScriptsToFreeze)
            {
                if (script != null)
                {
                    script.enabled = canMove;
                }
            }
        }

        PenguinBellyDash dash = GetComponentInChildren<PenguinBellyDash>();
        if (dash != null)
        {
            dash.enabled = canMove;
        }
    }

    private void TeleportTo(Vector3 targetPosition, Quaternion targetRotation)
    {
        CharacterController cc = GetComponentInChildren<CharacterController>();
        if (cc != null) cc.enabled = false;

        Rigidbody rb = GetComponentInChildren<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (TryGetComponent<NetworkTransform>(out var netTransform) && netTransform.CanCommitToTransform)
        {
            netTransform.Teleport(targetPosition, targetRotation, transform.localScale);
        }
        else
        {
            transform.SetPositionAndRotation(targetPosition, targetRotation);
        }

        if (cc != null) cc.enabled = true;
    }
}