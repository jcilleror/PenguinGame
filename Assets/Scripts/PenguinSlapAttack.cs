using System.Collections;
using Unity.Netcode;
using UnityEngine;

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

    public bool IsStunned => isStunned.Value;

    private void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (animator == null)
        {
            Debug.LogWarning("PenguinSlapAttack could not find an Animator on this player or its children.", this);
        }
    }

    public override void OnNetworkSpawn()
    {
        base.OnNetworkSpawn();
        isStunned.OnValueChanged += OnStunnedChanged;
        UpdateStunnedAnimation(isStunned.Value);
    }

    public override void OnNetworkDespawn()
    {
        isStunned.OnValueChanged -= OnStunnedChanged;
        base.OnNetworkDespawn();
    }

    public void RequestSlap()
    {
        if (!IsOwner || !IsSpawned || IsStunned)
        {
            return;
        }

        RequestSlapServerRpc();
    }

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

    [ClientRpc]
    private void PlaySlapClientRpc()
    {
        if (animator != null)
        {
            animator.SetTrigger(SlapParameter);
        }
    }

    private IEnumerator ResolveHitAfterDelay()
    {
        if (hitDelay > 0f)
        {
            yield return new WaitForSeconds(hitDelay);
        }

        TryHitPlayerInFront();
    }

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

    private void ApplyStun()
    {
        if (!IsServer || isStunned.Value)
        {
            return;
        }

        isStunned.Value = true;
        StartCoroutine(RemoveStunAfterDelay());
    }

    private IEnumerator RemoveStunAfterDelay()
    {
        yield return new WaitForSeconds(stunDuration);
        isStunned.Value = false;
    }

    private void OnStunnedChanged(bool previousValue, bool newValue)
    {
        UpdateStunnedAnimation(newValue);
    }

    private void UpdateStunnedAnimation(bool stunned)
    {
        if (animator != null)
        {
            animator.SetBool(IsStunnedParameter, stunned);
        }
    }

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
