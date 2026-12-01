using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public class PlayerSpawnHandler : NetworkBehaviour
{
    [SerializeField]
    private MonoBehaviour[] movementScripts;

    private NetworkVariable<int> assignedSpawnIndex =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<int> assignedSpawnGroup =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<int> spawnAssignmentRevision =
        new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private bool handledSpawnAssignment;

    public int AssignedSpawnIndex => assignedSpawnIndex.Value;
    public int AssignedSpawnGroup => assignedSpawnGroup.Value;
    public bool HasSpawnAssignment => AssignedSpawnIndex >= 0;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        handledSpawnAssignment = false;
        spawnAssignmentRevision.OnValueChanged += OnSpawnAssignmentChanged;

        if (IsServer)
        {
            if (SceneSpawnManager.Instance == null)
            {
                Debug.LogError($"No SceneSpawnManager is configured in scene '{gameObject.scene.name}'.", this);
            }
            else if (SceneSpawnManager.Instance.IsReady)
            {
                SceneSpawnManager.Instance.AssignSpawnToPlayer(this);
            }
        }

        if (IsOwner && HasSpawnAssignment && !handledSpawnAssignment)
        {
            TeleportToAssignedSpawn();
        }
    }

    public override void OnNetworkDespawn()
    {
        spawnAssignmentRevision.OnValueChanged -= OnSpawnAssignmentChanged;
        base.OnNetworkDespawn();
    }

    public void SetSpawnAssignment(int spawnIndex, int spawnGroup)
    {
        if (!IsServer) return;

        assignedSpawnGroup.Value = spawnGroup;
        assignedSpawnIndex.Value = spawnIndex;
        spawnAssignmentRevision.Value++;
    }

    public void ClearSpawnAssignment()
    {
        if (!IsServer) return;

        assignedSpawnIndex.Value = -1;
        assignedSpawnGroup.Value = -1;
    }

    private void OnSpawnAssignmentChanged(int previousRevision, int newRevision)
    {
        handledSpawnAssignment = HasSpawnAssignment;
        if (IsOwner && handledSpawnAssignment)
        {
            TeleportToAssignedSpawn();
        }
    }

    public void TeleportToAssignedSpawn()
    {
        if (!IsOwner || !HasSpawnAssignment || SceneSpawnManager.Instance == null) return;

        Transform spawnPoint = SceneSpawnManager.Instance.GetSpawnPoint(AssignedSpawnIndex);
        if (spawnPoint == null) return;

        Teleport(spawnPoint.position, SceneSpawnManager.Instance.GetSpawnRotation(AssignedSpawnIndex));
    }

    [ClientRpc]
    public void ResetToSpawnClientRpc()
    {
        if (IsOwner)
        {
            TeleportToAssignedSpawn();
        }
    }

    [ClientRpc]
    public void SetMovementEnabledClientRpc(bool enabled)
    {
        if (IsOwner)
        {
            SetMovementEnabled(enabled);
        }
    }

    public void SetMovementEnabled(bool enabled)
    {
        if (movementScripts == null) return;

        foreach (MonoBehaviour script in movementScripts)
        {
            if (script != null)
            {
                script.enabled = enabled;
            }
        }
    }

    public void Teleport(Vector3 position, Quaternion rotation)
    {
        CharacterController characterController = GetComponentInChildren<CharacterController>();
        if (characterController != null) characterController.enabled = false;

        Rigidbody rigidbody = GetComponentInChildren<Rigidbody>();
        if (rigidbody != null)
        {
            rigidbody.linearVelocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }

        if (TryGetComponent<NetworkTransform>(out NetworkTransform networkTransform)
            && networkTransform.CanCommitToTransform)
        {
            networkTransform.Teleport(position, rotation, transform.localScale);
        }
        else
        {
            transform.SetPositionAndRotation(position, rotation);
        }

        if (characterController != null) characterController.enabled = true;
    }
}
