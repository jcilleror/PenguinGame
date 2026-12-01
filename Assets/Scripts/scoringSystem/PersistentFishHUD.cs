using Unity.Netcode;
using UnityEngine;
using TMPro;

public class PersistentFishHUD : MonoBehaviour
{
    [Header("HUD References")]
    [SerializeField] private TextMeshProUGUI fishCountText;

    private void Awake()
    {
        DontDestroyOnLoad(gameObject);
    }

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