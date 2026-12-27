using UnityEngine;

/// <summary>Returns players that enter or collide with this respawn trigger to their assigned or configured start point.</summary>
public class Respawn : MonoBehaviour
{
    /// <summary>The fallback destination used when the player has no network spawn assignment.</summary>
    [Tooltip("Drag the empty GameObject placed above the starting wooden platform here")]
    public Transform startingPoint;

    /// <summary>Handles a collider entering the respawn trigger.</summary>
    /// <param name="other">The collider that entered the trigger.</param>
    private void OnTriggerEnter(Collider other)
    {
        GameObject player = FindPlayerObject(other.transform);
        if (player != null)
        {
            TeleportToStart(player);
        }
    }

    /// <summary>Handles a collision with the respawn object.</summary>
    /// <param name="collision">The collision containing the contacting object.</param>
    private void OnCollisionEnter(Collision collision)
    {
        GameObject player = FindPlayerObject(collision.transform);
        if (player != null)
        {
            TeleportToStart(player);
        }
    }

    /// <summary>Finds the player object associated with a collider transform.</summary>
    /// <param name="colliderTransform">The transform on the colliding object.</param>
    /// <returns>The player object, or <see langword="null"/> if the transform is not part of a player.</returns>
    private GameObject FindPlayerObject(Transform colliderTransform)
    {
        PlayerSpawnHandler spawnHandler = colliderTransform.GetComponentInParent<PlayerSpawnHandler>();
        if (spawnHandler != null)
        {
            return spawnHandler.gameObject;
        }

        Transform current = colliderTransform;
        while (current != null)
        {
            if (current.CompareTag("Player"))
            {
                return current.gameObject;
            }

            current = current.parent;
        }

        return null;
    }

    /// <summary>Teleports a player to its network-assigned spawn or the configured starting point.</summary>
    /// <param name="player">The player object to teleport.</param>
    private void TeleportToStart(GameObject player)
    {
        PlayerSpawnHandler spawnHandler = player.GetComponentInParent<PlayerSpawnHandler>();
        if (spawnHandler != null)
        {
            spawnHandler.TeleportToAssignedSpawn();
            return;
        }

        if (startingPoint == null)
        {
            Debug.LogWarning("Starting Point is not assigned in the Respawn script!");
            return;
        }

        // Temporarily disable CharacterController (if used) to allow direct position override
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;

        player.transform.position = startingPoint.position;
        player.transform.rotation = startingPoint.rotation;

        // Reset physics velocity if the player uses a Rigidbody
        Rigidbody rb = player.GetComponent<Rigidbody>();
        if (rb != null)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }

        if (cc != null) cc.enabled = true;
    }
}