using UnityEngine;
using UnityEngine.UI;
using DG.Tweening;

public class InitialSceneHandler : MonoBehaviour
{
    [SerializeField] private RawImage _bgText;

    private Tween _blinkTween;

    async void OnEnable() 
    {
        Blinking();

        if (SystemManager.instance != null)
        {
            await SystemManager.instance.PrepareForNewUserSession();
        }
    }

    void OnDisable()
    {
        _blinkTween?.Kill();
    }

    private void Blinking()
    {
        _blinkTween?.Kill();

        Color initColor = _bgText.color;
        initColor.a = 1f;
        _bgText.color = initColor;

        _blinkTween = _bgText.DOFade(0f, 1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
    }
}
