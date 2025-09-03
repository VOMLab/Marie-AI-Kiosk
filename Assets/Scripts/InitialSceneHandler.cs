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

        var startAlpha = _bgText.color.a;
        _bgText.color = new Color(_bgText.color.r, _bgText.color.g, _bgText.color.b, startAlpha - 0.1f);

        _blinkTween = _bgText.DOFade(0f, 1f).SetEase(Ease.InOutSine).SetLoops(-1, LoopType.Yoyo);
    }
}
