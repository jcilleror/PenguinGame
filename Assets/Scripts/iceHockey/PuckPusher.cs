using UnityEngine;

/// <summary>
/// Applies a horizontal impulse to a puck when a character controller collides with it.
/// </summary>
public class PuckPusher : MonoBehaviour
{
    /// <summary>Gets or sets the impulse strength applied to a contacted puck.</summary>
    [Header("Shot / Push Settings")]
    [Tooltip("Impulse force applied to the puck when the penguin hits it")]
    public float hitForce = 8f;

    /// <summary>Applies an impulse to a puck when the character controller hits it.</summary>
    /// <param name="hit">Collision information supplied by the character controller.</param>
    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        // Check if the collided object has a Rigidbody and the "Puck" tag
        Rigidbody puckRb = hit.collider.attachedRigidbody;
        if (puckRb == null || !hit.gameObject.CompareTag("Puck")) return;

        // Avoid pushing the puck downward into the ice floor
        if (hit.moveDirection.y < -0.3f) return;

        // Calculate a purely horizontal direction based on the penguin's movement
        Vector3 pushDirection = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z).normalized;

        // Apply an instant impulse so the puck shoots and slides across the ice
        puckRb.AddForce(pushDirection * hitForce, ForceMode.Impulse);
    }
}