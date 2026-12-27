using UnityEngine;

/// <summary>
/// Detects a puck entering a goal and reports the corresponding point to the score manager.
/// </summary>
public class GoalZone : MonoBehaviour
{
    /// <summary>Gets or sets whether this goal zone awards a point to Team A.</summary>
    [Header("Goal Configuration")]
    [Tooltip("Checked = Point for Team A | Unchecked = Point for Team B")]
    public bool awardsPointToTeamA = true;
    /// <summary>Gets or sets the score manager to use, or falls back to the active instance.</summary>
    public HockeyScoreManager scoreManager;

    /// <summary>Indicates whether this goal zone is temporarily ignoring puck entries.</summary>
    private bool goalCooldown = false;

    /// <summary>Registers a goal when a puck enters this trigger and starts its cooldown.</summary>
    /// <param name="other">The collider that entered the goal zone.</param>
    private void OnTriggerEnter(Collider other)
    {
        if (goalCooldown) return;

        GameObject rootObj = other.attachedRigidbody != null ? other.attachedRigidbody.gameObject : other.gameObject;

        if (rootObj.CompareTag("Puck") || rootObj.name.ToLower().Contains("punk") || rootObj.name.ToLower().Contains("puck"))
        {
            HockeyScoreManager manager = scoreManager != null ? scoreManager : HockeyScoreManager.Instance;
            if (manager != null)
            {
                goalCooldown = true;
                manager.RegisterGoal(awardsPointToTeamA);
                Invoke(nameof(ResetCooldown), 2.5f);
            }
        }
    }

    /// <summary>Clears the goal zone's temporary scoring cooldown.</summary>
    private void ResetCooldown()
    {
        goalCooldown = false;
    }
}