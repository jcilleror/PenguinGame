using Unity.Netcode;
using UnityEngine;
using TMPro;

/// <summary>Displays the local player's fish balance across scene transitions.</summary>
public class PersistentFishHUD : MonoBehaviour
{
    [Header("HUD References")]
    [SerializeField] private TextMeshProUGUI fishCountText;

    /// <summary>Keeps this HUD object alive across scene loads.</summary>
    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

    /// <summary>Updates the displayed fish balance from the local player's replicated tournament state.</summary>
    private void Update()
    {
        var mgr = TournamentBettingManager.Instance;
        if (mgr == null || NetworkManager.Singleton == null || !NetworkManager.Singleton.IsListening) return;

        if (mgr.TryGetPlayerData(NetworkManager.Singleton.LocalClientId, out PlayerFishData myData))
        {
            if (fishCountText != null)
            {
                fishCountText.text = myData.FishCount.ToString();
            }
        }
    }
}