using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>
/// Lets the owning penguin perform a short belly-slide dash during hockey matches.
/// </summary>
public class PenguinBellyDash : NetworkBehaviour
{
    /// <summary>Gets or sets whether dashing is restricted to a hockey map.</summary>
    [Header("Map Restriction")]
    [Tooltip("If true, the dash only works when HockeyScoreManager is present or the scene name matches")]
    public bool restrictToHockeyMap = true;
    /// <summary>Gets or sets the case-insensitive scene-name keyword used to identify a hockey map.</summary>
    [Tooltip("Fallback scene name keyword if HockeyScoreManager is not found")]
    public string hockeySceneKeyword = "Hokey";

    /// <summary>Gets or sets whether the right mouse button can trigger a dash.</summary>
    [Header("Dash Settings")]
    [Tooltip("Trigger the belly slide dash with Right Mouse Button")]
    public bool useRightMouseButton = true;
    /// <summary>Gets or sets the optional keyboard key that triggers a dash.</summary>
    [Tooltip("Optional keyboard key to also trigger the dash (set to None to disable)")]
    public Key dashKey = Key.None;
    /// <summary>Gets or sets the forward speed used during the dash.</summary>
    [Tooltip("Forward impulse speed during the belly slide")]
    public float dashSpeed = 9f;
    /// <summary>Gets or sets the duration, in seconds, of the dash.</summary>
    [Tooltip("How long the belly slide lasts in seconds")]
    public float dashDuration = 0.45f;
    /// <summary>Gets or sets the cooldown, in seconds, between dashes.</summary>
    [Tooltip("Cooldown time in seconds before dashing again")]
    public float dashCooldown = 1.5f;

    /// <summary>Gets or sets the penguin mesh transform animated during a dash.</summary>
    [Header("Belly Tilt Visuals (Assign ClayerPlaceHolder)")]
    [Tooltip("Child object containing the 3D penguin mesh (ClayerPlaceHolder)")]
    public Transform visualModel;
    /// <summary>Gets or sets the forward pitch angle applied to the mesh while dashing.</summary>
    [Tooltip("Forward pitch angle in degrees (85 = flat on belly)")]
    public float bellyPitchAngle = 85f;
    /// <summary>Gets or sets the vertical mesh offset applied while dashing.</summary>
    [Tooltip("Vertical offset while sliding (keep >= 0 so the mesh stays above ice Y = 0.235)")]
    public float bellyHeightOffset = 0.12f;
    /// <summary>Gets or sets the interpolation speed for dash mesh animations.</summary>
    [Tooltip("How fast the penguin tilts onto its belly and stands back up")]
    public float tiltSmoothSpeed = 18f;

    /// <summary>The character controller used to move the penguin during a dash.</summary>
    private CharacterController characterController;
    /// <summary>The optional non-kinematic rigidbody used for dash movement.</summary>
    private Rigidbody rb;
    /// <summary>The optional slap-attack component used to prevent dashing while stunned.</summary>
    private PenguinSlapAttack slapAttack;

    /// <summary>Indicates whether this penguin is currently dashing.</summary>
    private bool isDashing = false;
    /// <summary>The earliest time at which another dash may begin.</summary>
    private float nextDashTime = 0f;
    /// <summary>The horizontal direction currently used for the dash.</summary>
    private Vector3 activeDashDirection;

    /// <summary>The visual model's captured starting local rotation.</summary>
    private Quaternion defaultVisualLocalRot;
    /// <summary>The visual model's captured starting local position.</summary>
    private Vector3 defaultVisualLocalPos;

    /// <summary>Replicates the dash state so clients can animate the penguin consistently.</summary>
    private NetworkVariable<bool> netIsDashing = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Owner
    );

    /// <summary>Finds movement components and captures the visual model's default pose.</summary>
    private void Awake()
    {
        // Search on self or child in case the prefab has a nested player object
        characterController = GetComponentInChildren<CharacterController>();
        rb = GetComponentInChildren<Rigidbody>();
        slapAttack = GetComponent<PenguinSlapAttack>();

        if (visualModel != null)
        {
            defaultVisualLocalRot = visualModel.localRotation;
            defaultVisualLocalPos = visualModel.localPosition;
        }
    }

    /// <summary>Updates dash visuals and checks the owning player's dash input.</summary>
    private void Update()
    {
        if (!IsInHockeyMap()) return;

        UpdateBellyTiltVisual();

        if (!IsOwner) return;

        if (slapAttack != null && slapAttack.IsStunned) return;

        if (!isDashing && Time.time >= nextDashTime && IsDashInputPressed())
        {
            StartCoroutine(PerformBellyDash());
        }
    }

    /// <summary>Applies rigidbody-based dash velocity during the physics update.</summary>
    private void FixedUpdate()
    {
        // Apply physics velocity in FixedUpdate if the player uses a non-kinematic Rigidbody
        if (!IsOwner || !isDashing || (slapAttack != null && slapAttack.IsStunned)) return;

        if (rb != null && !rb.isKinematic && (characterController == null || !characterController.enabled))
        {
            Vector3 targetVel = activeDashDirection * dashSpeed;
            targetVel.y = Mathf.Min(rb.linearVelocity.y, 0f);
            rb.linearVelocity = targetVel;
        }
    }

    /// <summary>Checks whether either configured dash input was pressed this frame.</summary>
    /// <returns><see langword="true"/> if a configured dash input was pressed; otherwise, <see langword="false"/>.</returns>
    private bool IsDashInputPressed()
    {
        bool rightClickPressed = useRightMouseButton &&
                                 Mouse.current != null &&
                                 Mouse.current.rightButton.wasPressedThisFrame;

        bool keyPressed = dashKey != Key.None &&
                          Keyboard.current != null &&
                          Keyboard.current[dashKey].wasPressedThisFrame;

        return rightClickPressed || keyPressed;
    }

    /// <summary>Determines whether dashing is permitted in the active scene.</summary>
    /// <returns><see langword="true"/> if the active scene qualifies as a hockey map; otherwise, <see langword="false"/>.</returns>
    private bool IsInHockeyMap()
    {
        if (!restrictToHockeyMap) return true;

        if (HockeyScoreManager.Instance != null) return true;

        string currentScene = SceneManager.GetActiveScene().name;
        return !string.IsNullOrEmpty(hockeySceneKeyword) &&
               currentScene.IndexOf(hockeySceneKeyword, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>Performs a dash, updates its replicated state, and ends it after the configured duration.</summary>
    /// <returns>An enumerator that runs the dash over multiple frames.</returns>
    private IEnumerator PerformBellyDash()
    {
        isDashing = true;
        netIsDashing.Value = true;
        nextDashTime = Time.time + dashCooldown;

        // Capture horizontal forward direction from the visual model (or root if null)
        Transform forwardRef = visualModel != null ? visualModel : transform;
        Vector3 flatForward = forwardRef.forward;
        flatForward.y = 0f;
        activeDashDirection = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : transform.forward;

        float elapsed = 0f;

        while (elapsed < dashDuration)
        {
            if (!IsInHockeyMap() || (slapAttack != null && slapAttack.IsStunned)) break;

            if (characterController != null && characterController.enabled)
            {
                // Move horizontally with strong dash impulse, keeping vertical velocity neutral
                Vector3 moveStep = activeDashDirection * dashSpeed * Time.deltaTime;
                characterController.Move(moveStep);
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        isDashing = false;
        netIsDashing.Value = false;
    }

    /// <summary>Smoothly tilts and offsets the visual model according to the replicated dash state.</summary>
    private void UpdateBellyTiltVisual()
    {
        if (visualModel == null) return;

        bool sliding = netIsDashing.Value;

        Quaternion targetRot = sliding
            ? defaultVisualLocalRot * Quaternion.Euler(bellyPitchAngle, 0f, 0f)
            : defaultVisualLocalRot;

        Vector3 targetPos = sliding
            ? defaultVisualLocalPos + new Vector3(0f, bellyHeightOffset, 0f)
            : defaultVisualLocalPos;

        visualModel.localRotation = Quaternion.Slerp(
            visualModel.localRotation,
            targetRot,
            Time.deltaTime * tiltSmoothSpeed
        );

        visualModel.localPosition = Vector3.Lerp(
            visualModel.localPosition,
            targetPos,
            Time.deltaTime * tiltSmoothSpeed
        );
    }

    /// <summary>Gets the current dash cooldown progress, from zero to one.</summary>
    /// <returns>One when ready to dash; otherwise, the elapsed fraction of the cooldown.</returns>
    public float GetCooldownProgress()
    {
        if (Time.time >= nextDashTime) return 1f;
        return 1f - Mathf.Clamp01((nextDashTime - Time.time) / dashCooldown);
    }
}