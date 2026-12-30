using System.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>Implements a server-authoritative slap attack with range checks, cooldowns, and replicated stun state.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerController))]
public class PenguinSlapAttack : NetworkBehaviour
{
    private static readonly int SlapParameter = Animator.StringToHash("Slap");
    private static readonly int IsStunnedParameter = Animator.StringToHash("IsStunned");

    [Header("Attack")]
    [SerializeField, Min(0.1f)]
    private float hitRadius = 1.35f;
    [SerializeField, Range(0f, 360f)]
    private float frontAngle = 110f;
    [SerializeField]
    private Vector3 hitOriginOffset = new Vector3(0f, 0.35f, 0f);
    [SerializeField, Min(0f)]
    private float hitDelay = 0.2f;
    [SerializeField, Min(0f)]
    private float attackCooldown = 1f;

    [Header("Stun")]
    [SerializeField, Min(0.1f)]
    private float stunDuration = 2f;

    private readonly NetworkVariable<bool> isStunned = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server);

    private Animator animator;
    private float nextAttackTime;

    /// <summary>Gets whether this player is currently stunned.</summary>
    public bool IsStunned => isStunned.Value;

    /// <summary>Caches the player's animator for slap and stun animation updates.</summary>
    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogWarning("PenguinSlapAttack could not find an Animator on this player or its children.", this);
        }
    }

    /// <summary>Subscribes to replicated stun changes and synchronizes the initial stun animation.</summary>
    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        isStunned.OnValueChanged += OnStunnedChanged;
        UpdateStunnedAnimation(isStunned.Value);
    }

    /// <summary>Unsubscribes from replicated stun changes when this network object despawns.</summary>
    public override void OnNetworkDespawn()
    {
        isStunned.OnValueChanged -= OnStunnedChanged;
        base.OnNetworkDespawn();
    }

    /// <summary>Requests a slap from the server when this spawned player is eligible to attack.</summary>
    public void RequestSlap()
    {
        if (!IsOwner || !IsSpawned || IsStunned)
        {
            return;
        }

        RequestSlapServerRpc();
    }

    /// <summary>Validates an owner's slap request, starts the cooldown, broadcasts the animation, and schedules hit resolution.</summary>
    /// <param name="rpcParams">Netcode metadata identifying the requesting client.</param>
    [ServerRpc]
    private void RequestSlapServerRpc(ServerRpcParams rpcParams = default)
    {
        if (rpcParams.Receive.SenderClientId != OwnerClientId
            || isStunned.Value
            || Time.time < nextAttackTime)
        {
            return;
        }

        nextAttackTime = Time.time + attackCooldown;
        PlaySlapClientRpc();
        StartCoroutine(ResolveHitAfterDelay());
    }

    /// <summary>Plays the slap animation on each client.</summary>
    [ClientRpc]
    private void PlaySlapClientRpc()
    {
        if (animator != null)
        {
            animator.SetTrigger(SlapParameter);
        }
    }

    /// <summary>Waits for the configured hit delay and then checks for a valid player in front.</summary>
    /// <returns>An enumerator that yields until the hit delay has elapsed.</returns>
    private IEnumerator ResolveHitAfterDelay()
    {
        if (hitDelay > 0f)
        {
            yield return new WaitForSeconds(hitDelay);
        }

        TryHitPlayerInFront();
    }

    /// <summary>Finds the nearest eligible player within the slap range and facing arc and applies a stun.</summary>
    private void TryHitPlayerInFront()
    {
        PenguinSlapAttack[] players = FindObjectsByType<PenguinSlapAttack>();
        Vector3 attackOrigin = transform.TransformPoint(hitOriginOffset);
        float maxDistanceSquared = hitRadius * hitRadius;
        float minFacingDot = Mathf.Cos(frontAngle * 0.5f * Mathf.Deg2Rad);
        PenguinSlapAttack closestTarget = null;
        float closestDistanceSquared = float.PositiveInfinity;

        foreach (PenguinSlapAttack target in players)
        {
            if (target == this || !target.IsSpawned || target.isStunned.Value)
            {
                continue;
            }

            Vector3 targetPoint = target.transform.TransformPoint(target.hitOriginOffset);
            Vector3 toTarget = targetPoint - attackOrigin;
            if (toTarget.sqrMagnitude > maxDistanceSquared)
            {
                continue;
            }

            Vector3 flatDirection = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            if (flatDirection.sqrMagnitude < 0.0001f)
            {
                continue;
            }

            float facingDot = Vector3.Dot(transform.forward, flatDirection.normalized);
            if (facingDot >= minFacingDot && toTarget.sqrMagnitude < closestDistanceSquared)
            {
                closestTarget = target;
                closestDistanceSquared = toTarget.sqrMagnitude;
            }
        }

        closestTarget?.ApplyStun();
    }

    /// <summary>Applies a replicated stun on the server and starts its duration timer.</summary>
    private void ApplyStun()
    {
        if (!IsServer || isStunned.Value)
        {
            return;
        }

        isStunned.Value = true;
        StartCoroutine(RemoveStunAfterDelay());
    }

    /// <summary>Waits for the stun duration and then clears the replicated stun state.</summary>
    /// <returns>An enumerator that yields until the stun duration has elapsed.</returns>
    private IEnumerator RemoveStunAfterDelay()
    {
        yield return new WaitForSeconds(stunDuration);
        isStunned.Value = false;
    }

    /// <summary>Updates the stun animation when the replicated stun state changes.</summary>
    /// <param name="previousValue">The stun state before the network variable changed.</param>
    /// <param name="newValue">The new stun state.</param>
    private void OnStunnedChanged(bool previousValue, bool newValue)
    {
        UpdateStunnedAnimation(newValue);
    }

    /// <summary>Sets the animator's stun flag to match the supplied state.</summary>
    /// <param name="stunned"><see langword="true"/> to show the stunned animation; otherwise, <see langword="false"/>.</param>
    private void UpdateStunnedAnimation(bool stunned)
    {
        if (animator != null)
        {
            animator.SetBool(IsStunnedParameter, stunned);
        }
    }

    /// <summary>Draws the configured slap radius and forward-facing attack arc when this object is selected.</summary>
    private void OnDrawGizmosSelected()
    {
        Vector3 origin = transform.TransformPoint(hitOriginOffset);
        float halfAngle = frontAngle * 0.5f;

        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(origin, hitRadius);

        Vector3 previousPoint = origin + Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * hitRadius;
        int segments = 20;
        for (int i = 1; i <= segments; i++)
        {
            float angle = Mathf.Lerp(-halfAngle, halfAngle, i / (float)segments);
            Vector3 nextPoint = origin + Quaternion.Euler(0f, angle, 0f) * transform.forward * hitRadius;
            Gizmos.DrawLine(previousPoint, nextPoint);
            previousPoint = nextPoint;
        }

        Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, -halfAngle, 0f) * transform.forward * hitRadius);
        Gizmos.DrawLine(origin, origin + Quaternion.Euler(0f, halfAngle, 0f) * transform.forward * hitRadius);
    }
}
