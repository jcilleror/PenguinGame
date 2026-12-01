using Unity.Netcode;
using UnityEngine;

[DefaultExecutionOrder(-1000)]
public class NetworkManagerBootstrap : MonoBehaviour
{
    [SerializeField] private NetworkManager networkManagerPrefab;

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