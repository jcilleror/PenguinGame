using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Stores server-assigned player spawn and team data and applies related movement and visual state.</summary>
public class PlayerSpawnHandler : NetworkBehaviour
{
    private const string HockeySceneName = "MGiceHockey";

    [SerializeField]
    private MonoBehaviour[] movementScripts;
    [SerializeField]
    private Renderer teamIndicatorRenderer;
    [SerializeField]
    private Material teamARingMaterial;
    [SerializeField]
    private Material teamBRingMaterial;

    private NetworkVariable<int> assignedSpawnIndex =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<int> assignedSpawnGroup =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<byte> assignedTeam =
        new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private NetworkVariable<int> spawnAssignmentRevision =
        new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
    private bool handledSpawnAssignment;
    private Material defaultTeamRingMaterial;

    /// <summary>Gets this player's assigned spawn-point index, or -1 when no spawn is assigned.</summary>
    public int AssignedSpawnIndex => assignedSpawnIndex.Value;
    /// <summary>Gets this player's assigned spawn-group identifier, or -1 when no group is assigned.</summary>
    public int AssignedSpawnGroup => assignedSpawnGroup.Value;
    /// <summary>Gets this player's team identifier: zero for no team, one for team A, or two for team B.</summary>
    public byte AssignedTeam => assignedTeam.Value;
    /// <summary>Gets whether this player currently has a valid spawn-point assignment.</summary>
    public bool HasSpawnAssignment => AssignedSpawnIndex >= 0;

    /// <summary>Subscribes to replicated assignment changes and initializes the player's team and spawn state.</summary>
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        handledSpawnAssignment = false;
        spawnAssignmentRevision.OnValueChanged += OnSpawnAssignmentChanged;
        assignedTeam.OnValueChanged += OnAssignedTeamChanged;
        SceneManager.activeSceneChanged += OnActiveSceneChanged;
        if (teamIndicatorRenderer != null)
        {
            defaultTeamRingMaterial = teamIndicatorRenderer.sharedMaterial;
        }
        else
        {
            Debug.LogError("The TeamIndicator renderer is not assigned on the player prefab.", this);
        }
        ApplyTeamRingMaterial();

        if (IsServer)
        {
            if (SceneSpawnManager.Instance == null)
            {
                Debug.LogError($"No SceneSpawnManager is configured in scene '{gameObject.scene.name}'.", this);
            }
            else if (SceneSpawnManager.Instance.IsReady)
            {
                SceneSpawnManager.Instance.AssignSpawnToPlayer(this);
            }
        }

        if (IsServer && HasSpawnAssignment && !handledSpawnAssignment)
        {
            TeleportToAssignedSpawn();
        }
    }

    /// <summary>Unsubscribes from replicated assignment and scene-change notifications when despawned.</summary>
    public override void OnNetworkDespawn()
    {
        spawnAssignmentRevision.OnValueChanged -= OnSpawnAssignmentChanged;
        assignedTeam.OnValueChanged -= OnAssignedTeamChanged;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        base.OnNetworkDespawn();
    }

    /// <summary>Sets this player's spawn index and spawn group on the server.</summary>
    /// <param name="spawnIndex">The index of the assigned spawn point.</param>
    /// <param name="spawnGroup">The group identifier associated with that spawn point.</param>
    public void SetSpawnAssignment(int spawnIndex, int spawnGroup)
    {
        if (!IsServer) return;

        assignedSpawnGroup.Value = spawnGroup;
        assignedSpawnIndex.Value = spawnIndex;
        spawnAssignmentRevision.Value++;
    }

    /// <summary>Clears this player's spawn and team assignments on the server.</summary>
    public void ClearSpawnAssignment()
    {
        if (!IsServer) return;

        assignedSpawnIndex.Value = -1;
        assignedSpawnGroup.Value = -1;
        assignedTeam.Value = 0;
    }

    /// <summary>Sets this player's team identifier on the server.</summary>
    /// <param name="team">The team identifier: zero for none, one for team A, or two for team B.</param>
    public void SetTeamAssignment(byte team)
    {
        if (!IsServer) return;
        if (team > 2)
        {
            Debug.LogError($"Invalid team assignment '{team}' for player {OwnerClientId}.", this);
            return;
        }

        assignedTeam.Value = team;
    }

    /// <summary>Handles a replicated spawn-assignment revision and teleports the server player when assigned.</summary>
    /// <param name="previousRevision">The assignment revision before the change.</param>
    /// <param name="newRevision">The new assignment revision.</param>
    private void OnSpawnAssignmentChanged(int previousRevision, int newRevision)
    {
        handledSpawnAssignment = HasSpawnAssignment;
        if (IsServer && handledSpawnAssignment)
        {
            TeleportToAssignedSpawn();
        }
    }

    /// <summary>Refreshes the team indicator when the replicated team assignment changes.</summary>
    /// <param name="previousTeam">The team identifier before the change.</param>
    /// <param name="newTeam">The new team identifier.</param>
    private void OnAssignedTeamChanged(byte previousTeam, byte newTeam)
    {
        ApplyTeamRingMaterial();
    }

    /// <summary>Refreshes the team indicator after the active scene changes.</summary>
    /// <param name="previousScene">The previously active scene.</param>
    /// <param name="newScene">The newly active scene.</param>
    private void OnActiveSceneChanged(Scene previousScene, Scene newScene)
    {
        ApplyTeamRingMaterial();
    }

    /// <summary>Shows the appropriate team ring in the hockey scene and restores or hides it otherwise.</summary>
    private void ApplyTeamRingMaterial()
    {
        if (teamIndicatorRenderer == null) return;

        bool hasTeam = assignedTeam.Value == 1 || assignedTeam.Value == 2;
        bool isHockeyScene = string.Equals(
            SceneManager.GetActiveScene().name,
            HockeySceneName,
            System.StringComparison.OrdinalIgnoreCase);
        teamIndicatorRenderer.enabled = isHockeyScene && hasTeam;

        if (!hasTeam)
        {
            if (defaultTeamRingMaterial != null)
                teamIndicatorRenderer.sharedMaterial = defaultTeamRingMaterial;
            return;
        }

        Material material = assignedTeam.Value == 1 ? teamARingMaterial : teamBRingMaterial;
        if (material == null)
        {
            teamIndicatorRenderer.enabled = false;
            Debug.LogError($"The ring material for team {assignedTeam.Value} is not assigned on the player prefab.", this);
            return;
        }

        teamIndicatorRenderer.sharedMaterial = material;
    }

    /// <summary>Teleports this player to its assigned spawn point on the server.</summary>
    public void TeleportToAssignedSpawn()
    {
        if (!IsServer || !HasSpawnAssignment || SceneSpawnManager.Instance == null) return;

        Transform spawnPoint = SceneSpawnManager.Instance.GetSpawnPoint(AssignedSpawnIndex);
        if (spawnPoint == null) return;

        Teleport(spawnPoint.position, SceneSpawnManager.Instance.GetSpawnRotation(AssignedSpawnIndex));
    }

    /// <summary>Returns this player to its assigned spawn point when called on the server.</summary>
    public void ResetToSpawn()
    {
        if (IsServer)
        {
            TeleportToAssignedSpawn();
        }
    }

    /// <summary>Enables or disables server-side and owner-local movement scripts for this player.</summary>
    /// <param name="enabled"><see langword="true"/> to allow movement; otherwise, <see langword="false"/>.</param>
    public void SetMovementEnabled(bool enabled)
    {
        if (!IsServer) return;

        PlayerController playerController = GetComponent<PlayerController>();
        if (playerController != null)
        {
            playerController.SetServerMovementEnabled(enabled);
        }

        SetMovementEnabledClientRpc(enabled);
    }

    /// <summary>Applies the movement-enabled state to the owning client.</summary>
    /// <param name="enabled"><see langword="true"/> to allow movement; otherwise, <see langword="false"/>.</param>
    [ClientRpc]
    private void SetMovementEnabledClientRpc(bool enabled)
    {
        if (IsOwner)
        {
            SetLocalMovementEnabled(enabled);
        }
    }

    /// <summary>Enables or disables this owner's movement controller and configured movement scripts.</summary>
    /// <param name="enabled"><see langword="true"/> to enable the scripts; otherwise, <see langword="false"/>.</param>
    private void SetLocalMovementEnabled(bool enabled)
    {
        PlayerController playerController = GetComponent<PlayerController>();
        if (playerController != null)
        {
            playerController.SetClientMovementEnabled(enabled);
        }

        if (movementScripts == null) return;

        foreach (MonoBehaviour script in movementScripts)
        {
            if (script != null && script != playerController)
            {
                script.enabled = enabled;
            }
        }
    }

    /// <summary>Teleports this networked player on the server and clears residual movement or physics velocity.</summary>
    /// <param name="position">The destination world position.</param>
    /// <param name="rotation">The destination world rotation.</param>
    public void Teleport(Vector3 position, Quaternion rotation)
    {
        if (!IsServer) return;

        PlayerController playerController = GetComponent<PlayerController>();
        if (playerController != null)
        {
            playerController.ResetServerMovementState();
        }

        CharacterController characterController = GetComponentInChildren<CharacterController>();
        if (characterController != null) characterController.enabled = false;

        Rigidbody rigidbody = GetComponentInChildren<Rigidbody>();
        if (rigidbody != null)
        {
            rigidbody.linearVelocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }

        if (TryGetComponent<NetworkTransform>(out NetworkTransform networkTransform)
            && networkTransform.CanCommitToTransform)
        {
            networkTransform.Teleport(position, rotation, transform.localScale);
        }
        else
        {
            transform.SetPositionAndRotation(position, rotation);
        }

        if (characterController != null) characterController.enabled = true;
    }
}
