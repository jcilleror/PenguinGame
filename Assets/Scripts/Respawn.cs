using UnityEngine;

public class Respawn : MonoBehaviour
{
    [Tooltip("Drag the empty GameObject placed above the starting wooden platform here")]
    public Transform startingPoint;

    private void OnTriggerEnter(Collider other)
    {
        GameObject player = FindPlayerObject(other.transform);
        if (player != null)
        {
            TeleportToStart(player);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        GameObject player = FindPlayerObject(collision.transform);
        if (player != null)
        {
            TeleportToStart(player);
        }
    }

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