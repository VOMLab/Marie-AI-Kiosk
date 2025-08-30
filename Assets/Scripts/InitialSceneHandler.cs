using UnityEngine;

public class InitialSceneHandler : MonoBehaviour
{
    async void OnEnable() 
    {
        if (SystemManager.instance != null)
        {
            await SystemManager.instance.PrepareForNewUserSession();
        }
    }
}
