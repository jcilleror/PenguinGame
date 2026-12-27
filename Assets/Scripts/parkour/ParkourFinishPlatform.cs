using Unity.Netcode;
using UnityEngine;

/// <summary>Registers a player as the race winner when it enters or collides with the finish platform.</summary>
public class ParkourFinishPlatform : MonoBehaviour
{
    /// <summary>Checks a collider entering the finish trigger for a player who can claim victory.</summary>
    /// <param name="other">The collider that entered the trigger.</param>
    private void OnTriggerEnter(Collider other)
    {
        TryClaimVictory(other.transform);
    }

    /// <summary>Checks a collision with the finish platform for a player who can claim victory.</summary>
    /// <param name="collision">The collision containing the contacting object.</param>
    private void OnCollisionEnter(Collision collision)
    {
        TryClaimVictory(collision.transform);
    }

    /// <summary>Resolves a player from the contacted transform and registers its client as the first finisher.</summary>
    /// <param name="hitTransform">The transform of the object that reached the finish platform.</param>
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