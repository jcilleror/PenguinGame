using UnityEngine;

/// <summary>Moves this platform back and forth between its starting position and a configured offset.</summary>
public class MovingPlatform : MonoBehaviour
{
    /// <summary>The displacement from the starting position to the platform's other endpoint.</summary>
    [Header("Movement Offset from Start Position")]
    public Vector3 moveOffset = new Vector3(5f, 0f, 0f);
    /// <summary>The platform's movement speed along its path.</summary>
    public float speed = 2f;

    private Vector3 startPos;
    private Vector3 endPos;

    /// <summary>Records the platform's starting and ending positions.</summary>
    private void Start()
    {
        startPos = transform.position;
        endPos = startPos + moveOffset;
    }

    /// <summary>Moves the platform along its configured path using a repeating ping-pong progression.</summary>
    private void Update()
    {
        if (moveOffset == Vector3.zero) return;

        float progress = Mathf.PingPong(Time.time * speed / moveOffset.magnitude, 1f);
        transform.position = Vector3.Lerp(startPos, endPos, progress);
    }

    // Parent the player to the platform so they move along with it smoothly
    /// <summary>Parents a tagged player to the platform when its trigger is entered.</summary>
    /// <param name="other">The collider that entered the platform trigger.</param>
    private void OnTriggerEnter(Collider other)
    {
        if (other.CompareTag("Player"))
            other.transform.SetParent(transform);
    }

    /// <summary>Detaches a tagged player from the platform when its trigger is exited.</summary>
    /// <param name="other">The collider that exited the platform trigger.</param>
    private void OnTriggerExit(Collider other)
    {
        if (other.CompareTag("Player"))
            other.transform.SetParent(null);
    }
}