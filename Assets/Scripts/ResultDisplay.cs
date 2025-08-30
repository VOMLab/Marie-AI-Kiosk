using UnityEngine;
using UnityEngine.UI;

public class ResultDisplay : MonoBehaviour
{
    public RawImage displayImageUI;

    void OnEnable()
    {
        if (SystemManager.instance != null)
        {
            displayImageUI.texture = SystemManager.instance.LastComfyUIOutputImage;
        }
    }
}
