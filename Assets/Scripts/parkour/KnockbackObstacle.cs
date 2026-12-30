using System.Collections;
using UnityEngine;

/// <summary>Moves back and forth and knocks colliding player characters away from the obstacle.</summary>
[RequireComponent(typeof(Collider))]
public class KnockbackObstacle : MonoBehaviour
{
    /// <summary>The displacement from the obstacle's starting position to its other endpoint.</summary>
    [Header("Movement Settings")]
    public Vector3 moveOffset = new Vector3(0f, 0f, -2.5f);
    /// <summary>The obstacle's movement speed along its path.</summary>
    public float speed = 1.5f;

    /// <summary>The horizontal force applied when a player is hit.</summary>
    [Header("Knockback Settings")]
    public float knockbackForce = 8f;
    /// <summary>The upward component of the knockback applied to a player.</summary>
    public float upwardLift = 3f;
    /// <summary>The duration for which knockback movement is applied.</summary>
    public float knockbackDuration = 0.25f;

    private Vector3 startPos;
    private Vector3 endPos;
    private Collider obstacleCollider;
    private bool isKnockingBack = false;

    /// <summary>Records the obstacle's movement endpoints and caches its collider.</summary>
    private void Start()
    {
        startPos = transform.position;
        endPos = startPos + moveOffset;
        obstacleCollider = GetComponent<Collider>();
    }

    /// <summary>Moves the obstacle along its configured path using a repeating ping-pong progression.</summary>
    private void Update()
    {
        if (moveOffset == Vector3.zero) return;

        float progress = Mathf.PingPong(Time.time * speed / moveOffset.magnitude, 1f);
        transform.position = Vector3.Lerp(startPos, endPos, progress);
    }

    /// <summary>Starts a knockback coroutine when a tagged player enters the obstacle trigger.</summary>
    /// <param name="other">The collider that entered the trigger.</param>
    private void OnTriggerEnter(Collider other)
    {
        if (!isKnockingBack && other.CompareTag("Player"))
        {
            CharacterController cc = other.GetComponent<CharacterController>();
            if (cc != null)
            {
                // Calculate horizontal push direction from the center of the ball to the center of the player
                Vector3 pushDir = other.bounds.center - obstacleCollider.bounds.center;
                pushDir.y = 0f;

                if (pushDir == Vector3.zero)
                    pushDir = -other.transform.forward;
                else
                    pushDir.Normalize();

                StartCoroutine(ApplyKnockback(cc, pushDir));
            }
        }
    }

    /// <summary>Applies directional and upward movement to a character controller for the configured duration.</summary>
    /// <param name="cc">The character controller to move.</param>
    /// <param name="direction">The normalized horizontal direction in which to push the character.</param>
    /// <returns>An enumerator that yields throughout the knockback duration.</returns>
    private IEnumerator ApplyKnockback(CharacterController cc, Vector3 direction)
    {
        isKnockingBack = true;
        float elapsed = 0f;

        while (elapsed < knockbackDuration)
        {
            // Check cc.enabled in case the player hits the respawn floor mid-knockback
            if (cc != null && cc.enabled)
            {
                Vector3 pushVelocity = (direction * knockbackForce) + (Vector3.up * upwardLift);
                cc.Move(pushVelocity * Time.deltaTime);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        isKnockingBack = false;
    }

    /// <summary>Draws the obstacle's movement path and endpoint when selected in the editor.</summary>
    private void OnDrawGizmosSelected()
    {
        Vector3 start = Application.isPlaying ? startPos : transform.position;
        Vector3 end = start + moveOffset;

        Gizmos.color = Color.red;
        Gizmos.DrawLine(start, end);
        Gizmos.DrawWireSphere(end, 0.3f);
    }
}