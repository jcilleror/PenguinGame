using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;

public class HockeyPlayerSpawn : NetworkBehaviour
{
    [Header("Movement Scripts to Freeze During Countdown / Game Over")]
    [SerializeField]
    private MonoBehaviour[] movementScriptsToFreeze;

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();

        if (IsOwner && HockeyScoreManager.Instance != null)
        {
            TeleportToAssignedSpawn();
            SetMovementEnabled(HockeyScoreManager.Instance.IsMatchPlayable());
        }
    }

    public void TeleportToAssignedSpawn()
    {
        if (HockeyScoreManager.Instance == null) return;

        Transform spawnPoint = HockeyScoreManager.Instance.GetSpawnPointForClient(OwnerClientId);
        if (spawnPoint != null)
        {
            bool isTeamA = (OwnerClientId % 2 == 0);

            Quaternion targetRotation = isTeamA
                ? spawnPoint.rotation * Quaternion.Euler(0f, 180f, 0f)
                : spawnPoint.rotation;

            TeleportTo(spawnPoint.position, targetRotation);
        }
    }

    [ClientRpc]
    public void ResetToSpawnClientRpc()
    {
        if (!IsOwner) return;
        TeleportToAssignedSpawn();
    }

    [ClientRpc]
    public void SetMovementLockClientRpc(bool canMove)
    {
        if (!IsOwner) return;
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