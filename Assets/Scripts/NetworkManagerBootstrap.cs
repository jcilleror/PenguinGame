using Unity.Netcode;
using UnityEngine;

/// <summary>Creates the configured network manager early when the scene does not already have one.</summary>
[DefaultExecutionOrder(-1000)]
public class NetworkManagerBootstrap : MonoBehaviour
{
    [SerializeField] private NetworkManager networkManagerPrefab;

    /// <summary>Instantiates the configured network manager prefab if no singleton exists.</summary>
    private void Awake()
    {
        if (NetworkManager.Singleton != null)
        {
            return;
        }

        if (networkManagerPrefab == null)
        {
            Debug.LogError("NetworkManagerBootstrap: Assign the NetworkManager prefab in the Inspector.", this);
            return;
        }

        NetworkManager instance = Instantiate(networkManagerPrefab);
        instance.name = networkManagerPrefab.name;
    }
}