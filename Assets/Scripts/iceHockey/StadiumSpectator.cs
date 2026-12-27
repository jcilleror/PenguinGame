using System.Collections;
using UnityEngine;

/// <summary>
/// Animates a stadium spectator with idle cheering and goal celebrations.
/// </summary>
public class StadiumSpectator : MonoBehaviour
{
    /// <summary>Gets or sets the vertical height of the spectator's idle hop.</summary>
    [Header("Idle Cheering (Continuous)")]
    [Tooltip("Height of the small cheering hop")]
    public float hopHeight = 0.15f;
    /// <summary>Gets or sets the speed of the spectator's idle cheering rhythm.</summary>
    [Tooltip("Speed of the cheering rhythm")]
    public float cheerSpeed = 4f;
    /// <summary>Gets or sets the maximum angle of the spectator's idle wobble.</summary>
    [Tooltip("Side-to-side wobble angle")]
    public float wobbleAngle = 10f;

    /// <summary>Gets or sets the jump height used during a goal celebration.</summary>
    [Header("Goal Celebration Burst")]
    [Tooltip("Higher jump height when a goal is scored")]
    public float celebrationJumpHeight = 0.30f;
    /// <summary>Gets or sets the rhythm speed used during a goal celebration.</summary>
    [Tooltip("Jump speed during goal celebration")]
    public float celebrationSpeed = 8f;
    /// <summary>Gets or sets the duration, in seconds, of a goal celebration.</summary>
    public float celebrationDuration = 2.0f;

    /// <summary>Gets or sets the optional transform this spectator tracks.</summary>
    [Header("Optional Target (Track the puck)")]
    public Transform lookAtTarget;
    /// <summary>Gets or sets whether the spectator turns horizontally toward its target.</summary>
    public bool trackTargetHorizontally = true;

    /// <summary>The spectator's captured starting local position.</summary>
    private Vector3 baseLocalPosition;
    /// <summary>The spectator's captured starting local rotation.</summary>
    private Quaternion baseLocalRotation;
    /// <summary>A randomized phase used to vary the spectator's animation.</summary>
    private float randomPhaseOffset;
    /// <summary>A randomized multiplier used to vary the spectator's animation speed.</summary>
    private float individualSpeedMultiplier;
    /// <summary>Indicates whether the spectator is currently celebrating a goal.</summary>
    private bool isCelebrating = false;

    /// <summary>Captures the initial transform and randomizes this spectator's animation timing.</summary>
    private void Start()
    {
        baseLocalPosition = transform.localPosition;
        baseLocalRotation = transform.localRotation;

        // Randomize phase and speed so spectators don't move like synchronized robots
        randomPhaseOffset = Random.Range(0f, Mathf.PI * 2f);
        individualSpeedMultiplier = Random.Range(0.85f, 1.2f);
    }

    /// <summary>Tracks the optional target and updates the idle cheering animation.</summary>
    private void Update()
    {
        if (trackTargetHorizontally && lookAtTarget != null)
        {
            Vector3 direction = lookAtTarget.position - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.01f)
            {
                Quaternion targetRot = Quaternion.LookRotation(direction);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * 3f);
                baseLocalRotation = transform.localRotation;
            }
        }

        if (isCelebrating) return;

        float time = (Time.time * cheerSpeed * individualSpeedMultiplier) + randomPhaseOffset;

        // Continuous happy hop
        float yOffset = Mathf.Abs(Mathf.Sin(time)) * hopHeight;
        transform.localPosition = baseLocalPosition + Vector3.up * yOffset;

        // Side-to-side wobble
        float zTilt = Mathf.Sin(time) * wobbleAngle;
        transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, 0f, zTilt);
    }

    /// <summary>Starts a goal celebration if this spectator is active and not already celebrating.</summary>
    public void TriggerGoalCelebration()
    {
        if (!isCelebrating && gameObject.activeInHierarchy)
        {
            StartCoroutine(CelebrateRoutine());
        }
    }

    /// <summary>Animates the spectator's goal celebration and restores its starting transform afterward.</summary>
    /// <returns>An enumerator that runs the celebration over multiple frames.</returns>
    private IEnumerator CelebrateRoutine()
    {
        isCelebrating = true;
        float elapsed = 0f;

        while (elapsed < celebrationDuration)
        {
            float time = (elapsed * celebrationSpeed * individualSpeedMultiplier) + randomPhaseOffset;

            // Higher celebratory jumps without spinning
            float jumpCycle = Mathf.Abs(Mathf.Sin(time));
            transform.localPosition = baseLocalPosition + Vector3.up * (jumpCycle * celebrationJumpHeight);

            // Slightly more energetic side-to-side wobble
            float zTilt = Mathf.Sin(time) * (wobbleAngle * 1.4f);
            transform.localRotation = baseLocalRotation * Quaternion.Euler(0f, 0f, zTilt);

            elapsed += Time.deltaTime;
            yield return null;
        }

        transform.localPosition = baseLocalPosition;
        transform.localRotation = baseLocalRotation;
        isCelebrating = false;
    }
}