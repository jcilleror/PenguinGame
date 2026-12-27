using UnityEngine;

/// <summary>
/// Limits the speed of the hockey puck's rigidbody.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class HockeyPuck : MonoBehaviour
{
    /// <summary>Gets or sets the maximum allowed puck speed.</summary>
    [Header("Puck Physics Limits")]
    public float maxSpeed = 16f;

    /// <summary>The rigidbody whose velocity is limited.</summary>
    private Rigidbody rb;

    /// <summary>Retrieves the required rigidbody component.</summary>
    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    /// <summary>Clamps the puck's velocity to its configured maximum speed.</summary>
    private void FixedUpdate()
    {
        // Clamp maximum velocity so the puck never tunnels through rink walls
        if (rb.linearVelocity.magnitude > maxSpeed)
        {
            rb.linearVelocity = rb.linearVelocity.normalized * maxSpeed;
        }
    }
}