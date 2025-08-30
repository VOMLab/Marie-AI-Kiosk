using UnityEngine;

public class ComfyUIManager : MonoBehaviour
{

    void OnEnable()
    {
        if (SystemManager.instance != null)
        {
            SystemManager.instance.StartComfyUIProcessingForCurrentImage();
        }

    }

}
