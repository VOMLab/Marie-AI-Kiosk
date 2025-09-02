using UnityEngine;

public class AudioManager : MonoBehaviour
{
    [Header("Audio Files")]
    [SerializeField] private AudioClip _buttonClickSound;
    [SerializeField] private AudioClip _countDownSound;
    [SerializeField] private AudioClip _cameraShutterSound;

    private AudioSource _audioSource;

    void Awake()
    {
        _audioSource = GetComponent<AudioSource>();
    }

    public void PlayButtonClickSound()
    {
        if (_buttonClickSound != null)
        {
            _audioSource.PlayOneShot(_buttonClickSound);
        }
    }

    public void PlayCountDownSound()
    {
        if (_countDownSound != null)
        {
            _audioSource.PlayOneShot(_countDownSound);
        }
    }

    public void PlayCameraShutterSound()
    {
        if (_cameraShutterSound != null)
        {
            _audioSource.PlayOneShot(_cameraShutterSound);
        }
    }
}
