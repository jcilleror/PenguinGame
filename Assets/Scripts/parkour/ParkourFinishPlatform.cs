using Unity.Netcode;
using UnityEngine;

public class ParkourFinishPlatform : MonoBehaviour
{
    private void OnTriggerEnter(Collider other)
    {
        TryClaimVictory(other.transform);
    }

    private void OnCollisionEnter(Collision collision)
    {
        TryClaimVictory(collision.transform);
    }

    private void TryClaimVictory(Transform hitTransform)
    {
        if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsServer) return;
        if (ParkourMatchManager.Instance == null || hitTransform == null) return;

        PlayerSpawnHandler playerHandler = hitTransform.GetComponentInParent<PlayerSpawnHandler>();
        if (playerHandler != null && playerHandler.IsSpawned)
        {
            ParkourMatchManager.Instance.RegisterFirstPlayerToFinish(playerHandler.OwnerClientId);
            return;
        }

        NetworkObject netObj = hitTransform.GetComponentInParent<NetworkObject>();
        if (netObj != null && netObj.IsSpawned && netObj.IsPlayerObject)
        {
            ParkourMatchManager.Instance.RegisterFirstPlayerToFinish(netObj.OwnerClientId);
        }
    }
}