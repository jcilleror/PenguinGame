using UnityEngine;
using UnityEngine.InputSystem;
using Unity.Netcode;
using Unity.Cinemachine;

/// <summary>
/// Handles third-person movement, rotation, gravity, and optional animation parameters
/// for the player character using a CharacterController and the Unity Input System.
/// </summary>
public class PlayerController : NetworkBehaviour
{
    // Variables for input configuration and player movement.
    /// <summary>The input action asset used to read movement, jump, and attack input.</summary>
    public InputActionAsset InputActions;
    /// <summary>The character controller moved by authoritative server simulation.</summary>
    public CharacterController playerCharacterController;

    // Cloned input asset and action map for the local player instance.
    private InputActionAsset runtimeInputActions;
    private InputActionMap runtimePlayerMap;

    // Variables for the player movement and jump input actions.
    private InputAction playerMoveAction;
    private InputAction playerJumpAction;
    private InputAction playerAttackAction;
    private PenguinSlapAttack penguinSlapAttack;

    [SerializeField]
    private Transform playerCamera;

    // Animator used to drive this player's locomotion and jump animations.
    [SerializeField]
    private Animator animator;

    private Vector2 playerMoveAmount;
    private bool jumpRequested;
    private Vector2 serverMoveAmount;
    private float serverCameraYaw;
    private bool serverJumpRequested;
    private float lastMovementInputTime;
    private bool serverMovementEnabled = true;
    private bool clientMovementEnabled = true;
    [SerializeField]
    private float jumpHeight = 5.0f;
    
    [SerializeField]
    private float playerWalkSpeed = 5.0f;
    [SerializeField]
    private float playerRotateDampening = 0.1f;

    // Variable for storing the current rotation smoothing velocity.
    private float turnSmoothingVelocity;

    private float verticalVelocity = 0f;
    private float gravity = -9.81f;

    // Cached Cinemachine input controller and state tracker for the betting phase lock.
    private CinemachineInputAxisController cinemachineInput;
    private bool wasBettingLocked = false;


    /// <summary>
    /// Retrieves the input actions used by the controller before gameplay starts.
    /// Caching these actions avoids repeatedly looking them up during every frame.
    /// </summary>
    private void Awake()
    {
        // Find the Animator on the character model if it was not assigned in the Inspector.
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }

        if (animator == null)
        {
            Debug.LogWarning("PlayerController could not find an Animator on this player or its children.", this);
        }

        // Resolve actions from the assigned InputActions asset when available.
        if (InputActions != null)
        {
            var playerMap = InputActions.FindActionMap("Player", false);
            if (playerMap != null)
            {
                playerMoveAction = playerMap.FindAction("Move", false);
                playerJumpAction = playerMap.FindAction("Jump", false);
                playerAttackAction = playerMap.FindAction("Attack", false);
            }
        }

        if (playerMoveAction == null && InputSystem.actions != null)
        {
            playerMoveAction = InputSystem.actions.FindAction("Move");
        }

        if (playerJumpAction == null && InputSystem.actions != null)
        {
            playerJumpAction = InputSystem.actions.FindAction("Jump");
        }

        if (playerAttackAction == null && InputSystem.actions != null)
        {
            playerAttackAction = InputSystem.actions.FindAction("Attack");
        }

        penguinSlapAttack = GetComponent<PenguinSlapAttack>();
    }


    /// <summary>Captures local input and applies the betting-phase input lock.</summary>
    private void Update()
    {
        if (IsOwner)
        {
            bool bettingLocked = IsBettingLocked();
            UpdateBettingLockState(bettingLocked);

            if (bettingLocked || !clientMovementEnabled)
            {
                playerMoveAmount = Vector2.zero;
            }
            else
            {
                if (playerMoveAction != null)
                {
                    playerMoveAmount = playerMoveAction.ReadValue<Vector2>();
                }

                if (playerAttackAction != null
                    && playerAttackAction.WasPressedThisFrame()
                    && penguinSlapAttack != null
                    && !penguinSlapAttack.IsStunned)
                {
                    penguinSlapAttack.RequestSlap();
                }

                if (penguinSlapAttack != null && penguinSlapAttack.IsStunned)
                {
                    playerMoveAmount = Vector2.zero;
                }
            }

            if (!bettingLocked && clientMovementEnabled &&
                playerJumpAction != null && playerJumpAction.WasPressedThisFrame() &&
                (penguinSlapAttack == null || !penguinSlapAttack.IsStunned))
            {
                jumpRequested = true;
                if (animator != null)
                {
                    animator.SetTrigger("Jump");
                }
            }

            if (animator != null)
            {
                animator.SetFloat("Speed", playerMoveAmount.magnitude * playerWalkSpeed);
                if (playerCharacterController != null)
                {
                    animator.SetBool("IsGrounded", playerCharacterController.isGrounded);
                }
            }
        }
    }

    /// <summary>Submits owner movement input and simulates authoritative movement on the server.</summary>
    private void FixedUpdate()
    {
        if (!IsSpawned) return;

        if (IsOwner)
        {
            float cameraYaw = playerCamera != null ? playerCamera.eulerAngles.y : transform.eulerAngles.y;
            SubmitMovementInputRpc(
                playerMoveAmount.x,
                playerMoveAmount.y,
                cameraYaw,
                jumpRequested && clientMovementEnabled && !IsBettingLocked());
            jumpRequested = false;
        }

        if (IsServer)
        {
            SimulateServerMovement();
        }
    }

    /// <summary>Submits validated movement input from the owning client to the server.</summary>
    /// <param name="moveX">The horizontal movement-axis value.</param>
    /// <param name="moveY">The vertical movement-axis value.</param>
    /// <param name="cameraYaw">The camera's yaw in degrees, used to orient movement.</param>
    /// <param name="jumpPressed">Whether a jump was requested with this input update.</param>
    /// <param name="rpcParams">Netcode metadata identifying the sending client.</param>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    public void SubmitMovementInputRpc(
        float moveX,
        float moveY,
        float cameraYaw,
        bool jumpPressed,
        RpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId) return;
        if (float.IsNaN(moveX) || float.IsInfinity(moveX) ||
            float.IsNaN(moveY) || float.IsInfinity(moveY) ||
            float.IsNaN(cameraYaw) || float.IsInfinity(cameraYaw))
        {
            return;
        }

        serverMoveAmount = Vector2.ClampMagnitude(new Vector2(moveX, moveY), 1f);
        serverCameraYaw = Mathf.Repeat(cameraYaw, 360f);
        serverJumpRequested |= jumpPressed;
        lastMovementInputTime = Time.unscaledTime;
    }

    /// <summary>Enables or disables authoritative movement simulation on the server.</summary>
    /// <param name="enabled"><see langword="true"/> to allow movement; otherwise, <see langword="false"/>.</param>
    public void SetServerMovementEnabled(bool enabled)
    {
        if (IsServer)
        {
            serverMovementEnabled = enabled;
        }
    }

    /// <summary>Enables or disables movement input for the owning client.</summary>
    /// <param name="enabled"><see langword="true"/> to allow movement input; otherwise, <see langword="false"/>.</param>
    public void SetClientMovementEnabled(bool enabled)
    {
        if (IsOwner)
        {
            clientMovementEnabled = enabled;
            if (!enabled)
            {
                playerMoveAmount = Vector2.zero;
                jumpRequested = false;
            }
        }
    }

    /// <summary>Clears buffered movement and jump state and resets vertical velocity on the server.</summary>
    public void ResetServerMovementState()
    {
        if (!IsServer) return;

        serverMoveAmount = Vector2.zero;
        serverJumpRequested = false;
        verticalVelocity = 0f;
    }


    /// <summary>Determines whether the tournament betting phase is active and waiting for all players.</summary>
    /// <returns><see langword="true"/> if the betting phase is active; otherwise, <see langword="false"/>.</returns>
    private bool IsBettingLocked()
    {
        return TournamentBettingManager.Instance != null &&
               TournamentBettingManager.Instance.IsBettingPhaseActive.Value;
    }


    /// <summary>Toggles input maps, Cinemachine look input, and cursor state when the betting lock changes.</summary>
    /// <param name="bettingLocked"><see langword="true"/> to lock player input during betting; otherwise, <see langword="false"/>.</param>
    private void UpdateBettingLockState(bool bettingLocked)
    {
        if (bettingLocked == wasBettingLocked) return;
        wasBettingLocked = bettingLocked;

        if (runtimePlayerMap != null)
        {
            if (bettingLocked) runtimePlayerMap.Disable();
            else runtimePlayerMap.Enable();
        }

        if (cinemachineInput != null)
        {
            cinemachineInput.enabled = !bettingLocked;
        }

        if (bettingLocked)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        else
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }


    /// <summary>
    /// Configures owner-specific input, camera, audio-listener, and Cinemachine state when the player is spawned.
    /// Non-owner clients have the player's perspective cameras disabled.
    /// </summary>
    public override void OnNetworkSpawn()
    {
        bool isLocalPlayer = IsOwner;

        // Create and enable a dedicated input asset copy for the owning player.
        if (isLocalPlayer && InputActions != null)
        {
            runtimeInputActions = Instantiate(InputActions);
            runtimePlayerMap = runtimeInputActions.FindActionMap("Player", false);

            if (runtimePlayerMap != null)
            {
                playerMoveAction = runtimePlayerMap.FindAction("Move", false);
                playerJumpAction = runtimePlayerMap.FindAction("Jump", false);
                playerAttackAction = runtimePlayerMap.FindAction("Attack", false);
                runtimePlayerMap.Enable();
            }
        }
        else if (runtimePlayerMap != null)
        {
            runtimePlayerMap.Disable();
        }

        // Enable or disable the camera and audio listener based on whether this is the local player.
        Camera cam = playerCamera != null
            ? playerCamera.GetComponent<Camera>()
            : GetComponentInChildren<Camera>(true);

        if (cam != null)
        {
            cam.gameObject.SetActive(isLocalPlayer);

            AudioListener listener = cam.GetComponent<AudioListener>();
            if (listener != null)
            {
                listener.enabled = isLocalPlayer;
            }
        }

        // Enable or disable the Cinemachine camera based on whether this is the local player.
        var cinemachineCam = GetComponentInChildren<CinemachineCamera>(true);
        if (cinemachineCam != null)
        {
            cinemachineCam.gameObject.SetActive(isLocalPlayer);
            cinemachineInput = cinemachineCam.GetComponent<CinemachineInputAxisController>();
        }
    }


    /// <summary>Disables and releases the player's runtime input asset when the networked object despawns.</summary>
    public override void OnNetworkDespawn()
    {
        // Disable the runtime action map and destroy the cloned input asset.
        if (runtimePlayerMap != null)
        {
            runtimePlayerMap.Disable();
            runtimePlayerMap = null;
        }

        if (runtimeInputActions != null)
        {
            Destroy(runtimeInputActions);
            runtimeInputActions = null;
        }

        base.OnNetworkDespawn();
    }


    /// <summary>
    /// Moves the player relative to the camera's horizontal orientation, smoothly rotates toward movement,
    /// and applies vertical velocity for gravity and jumping.
    /// </summary>
    private void SimulateServerMovement()
    {
        if (!serverMovementEnabled || IsBettingLocked() ||
            playerCharacterController == null || !playerCharacterController.enabled)
        {
            serverMoveAmount = Vector2.zero;
            serverJumpRequested = false;
            return;
        }

        Vector3 playerDirection = new Vector3(serverMoveAmount.x, 0f, serverMoveAmount.y);
        if (Time.unscaledTime - lastMovementInputTime > 0.25f)
        {
            serverMoveAmount = Vector2.zero;
            serverJumpRequested = false;
            playerDirection = Vector3.zero;
        }

        bool isGrounded = playerCharacterController.isGrounded;
        if (isGrounded)
        {
            verticalVelocity = -1f;
            if (serverJumpRequested)
            {
                verticalVelocity = jumpHeight;
                if (animator != null)
                {
                    animator.SetTrigger("Jump");
                }
            }
        }
        else
        {
            verticalVelocity += gravity * Time.fixedDeltaTime;
        }

        serverJumpRequested = false;
        Vector3 verticalMove = new Vector3(0f, verticalVelocity, 0f) * Time.fixedDeltaTime;

        if(playerDirection.magnitude >= 0.1f)
        {
            // Add the camera's yaw so "forward" input follows the camera view
            // instead of always using the world's forward direction.
            float targetAngle = Mathf.Atan2(playerDirection.x, playerDirection.z) * Mathf.Rad2Deg + serverCameraYaw;
            float smoothTargetAngle = Mathf.SmoothDampAngle(
                transform.eulerAngles.y,
                targetAngle,
                ref turnSmoothingVelocity,
                playerRotateDampening,
                Mathf.Infinity,
                Time.fixedDeltaTime);

            transform.rotation = Quaternion.Euler(0f, smoothTargetAngle, 0f);

            Vector3 moveDirection = Quaternion.Euler(0f, targetAngle, 0f) * Vector3.forward;
            playerCharacterController.Move(moveDirection.normalized * playerWalkSpeed * Time.fixedDeltaTime + verticalMove);
        }
        else
        {
            // Continue applying vertical movement while the player is not moving
            // horizontally, allowing the character to fall or land correctly.
            playerCharacterController.Move(verticalMove);
        }

        // Report the actual horizontal speed after movement for the locomotion blend tree.
        if (animator != null)
        {
            Vector3 horizontalVelocity = new Vector3(
                playerCharacterController.velocity.x,
                0f,
                playerCharacterController.velocity.z);
            animator.SetFloat("Speed", horizontalVelocity.magnitude);
            animator.SetBool("IsGrounded", isGrounded);
        }
    }


}