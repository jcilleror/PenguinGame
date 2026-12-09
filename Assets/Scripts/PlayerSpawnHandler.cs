using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.SceneManagement;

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

    public int AssignedSpawnIndex => assignedSpawnIndex.Value;
    public int AssignedSpawnGroup => assignedSpawnGroup.Value;
    public byte AssignedTeam => assignedTeam.Value;
    public bool HasSpawnAssignment => AssignedSpawnIndex >= 0;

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

    public override void OnNetworkDespawn()
    {
        spawnAssignmentRevision.OnValueChanged -= OnSpawnAssignmentChanged;
        assignedTeam.OnValueChanged -= OnAssignedTeamChanged;
        SceneManager.activeSceneChanged -= OnActiveSceneChanged;
        base.OnNetworkDespawn();
    }

    public void SetSpawnAssignment(int spawnIndex, int spawnGroup)
    {
        if (!IsServer) return;

        assignedSpawnGroup.Value = spawnGroup;
        assignedSpawnIndex.Value = spawnIndex;
        spawnAssignmentRevision.Value++;
    }

    public void ClearSpawnAssignment()
    {
        if (!IsServer) return;

        assignedSpawnIndex.Value = -1;
        assignedSpawnGroup.Value = -1;
        assignedTeam.Value = 0;
    }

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

    private void OnSpawnAssignmentChanged(int previousRevision, int newRevision)
    {
        handledSpawnAssignment = HasSpawnAssignment;
        if (IsServer && handledSpawnAssignment)
        {
            TeleportToAssignedSpawn();
        }
    }

    private void OnAssignedTeamChanged(byte previousTeam, byte newTeam)
    {
        ApplyTeamRingMaterial();
    }

    private void OnActiveSceneChanged(Scene previousScene, Scene newScene)
    {
        ApplyTeamRingMaterial();
    }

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

    public void TeleportToAssignedSpawn()
    {
        if (!IsServer || !HasSpawnAssignment || SceneSpawnManager.Instance == null) return;

        Transform spawnPoint = SceneSpawnManager.Instance.GetSpawnPoint(AssignedSpawnIndex);
        if (spawnPoint == null) return;

        Teleport(spawnPoint.position, SceneSpawnManager.Instance.GetSpawnRotation(AssignedSpawnIndex));
    }

    public void ResetToSpawn()
    {
        if (IsServer)
        {
            TeleportToAssignedSpawn();
        }
    }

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

    [ClientRpc]
    private void SetMovementEnabledClientRpc(bool enabled)
    {
        if (IsOwner)
        {
            SetLocalMovementEnabled(enabled);
        }
    }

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
