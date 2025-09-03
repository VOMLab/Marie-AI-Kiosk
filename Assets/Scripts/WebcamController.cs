using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using TMPro;
using System.IO;


public class WebcamController : MonoBehaviour
{
    public RawImage rawImage;
    private WebCamTexture webCamTexture;
    public TextMeshProUGUI countDownText;

    [SerializeField] private AudioManager _audioManager;


    void OnEnable()
    {

        WebCamDevice[] devices = WebCamTexture.devices;

        if (devices.Length == 0)
        {
            Debug.Log("카메라를 찾을 수 없습니다.");
            return;
        }

        webCamTexture = new WebCamTexture(devices[0].name);


        if (rawImage != null)
        {
            rawImage.texture = webCamTexture;
            rawImage.rectTransform.localScale = new Vector3(-1f, 1f, 1f);
        }
        else
        {
            Debug.Log("RawImage가 설정되지 않았습니다.");
            return;
        }

        webCamTexture.Play();

        // 웹캠이 시작된 후 비율 조정을 위해 코루틴으로 지연
        StartCoroutine(AdjustWebcamAspectRatio());
        //// 10초뒤 촬영
        StartCoroutine(CaptureImage(10));
    }


    IEnumerator AdjustWebcamAspectRatio()
    {
        // 웹캠 텍스처가 초기화될 때까지 대기
        while (webCamTexture.width <= 16 || webCamTexture.height <= 16)
        {
            yield return null;
        }

        // 웹캠과 RawImage의 종횡비 계산
        float webcamAspect = (float)webCamTexture.width / webCamTexture.height;
        float rawImageAspect = rawImage.rectTransform.rect.width / rawImage.rectTransform.rect.height;

        Debug.Log($"웹캠 해상도: {webCamTexture.width}x{webCamTexture.height}, 종횡비: {webcamAspect:F2}");
        Debug.Log($"RawImage 크기: {rawImage.rectTransform.rect.width}x{rawImage.rectTransform.rect.height}, 종횡비: {rawImageAspect:F2}");

        // UV Rect를 조정하여 원본 비율 유지하면서 크롭
        if (webcamAspect > rawImageAspect)
        {
            // 웹캠이 더 넓은 경우 - 좌우를 크롭
            float cropRatio = rawImageAspect / webcamAspect;
            float offsetX = (1f - cropRatio) * 0.5f;
            rawImage.uvRect = new Rect(offsetX, 0f, cropRatio, 1f);
            Debug.Log($"좌우 크롭 적용: offsetX={offsetX:F3}, width={cropRatio:F3}");
        }
        else
        {
            // 웹캠이 더 높은 경우 - 상하를 크롭
            float cropRatio = webcamAspect / rawImageAspect;
            float offsetY = (1f - cropRatio) * 0.5f;
            rawImage.uvRect = new Rect(0f, offsetY, 1f, cropRatio);
            Debug.Log($"상하 크롭 적용: offsetY={offsetY:F3}, height={cropRatio:F3}");
        }
    }

    IEnumerator CaptureImage(int seconds) {
        float countdownTimer = (float)seconds;
        int lastDisplayedSecond = seconds + 1;

        while (countdownTimer > 0)
        {
            countdownTimer -= Time.deltaTime;
            int currentSecond = Mathf.CeilToInt(countdownTimer);

            // 초 단위가 변경될 때만 텍스트 업데이트 및 사운드 재생
            if (currentSecond < lastDisplayedSecond)
            {
                lastDisplayedSecond = currentSecond;

                if (currentSecond > 0)
                {
                    countDownText.text = currentSecond.ToString();
                    //Debug.Log($"카운트다운: {currentSecond}");

                    if (currentSecond <= 3 && _audioManager != null)
                    {
                        _audioManager.PlayCountDownSound();
                    }
                }
            }
            yield return null; // 다음 프레임까지 대기
        }

        Debug.Log("촬영 완료");

        if(_audioManager != null)
        {
            _audioManager.PlayCameraShutterSound();
        }

        Texture2D photo = new Texture2D(webCamTexture.width, webCamTexture.height);
        Color[] pixels = webCamTexture.GetPixels();
        Color[] flippedPixels = new Color[pixels.Length];

        int width = webCamTexture.width;
        int height = webCamTexture.height;

        for(int y = 0; y < height; y++) {
            for(int x = 0; x < width; x++) {
                flippedPixels[y * width + x] = pixels[y * width + (width - 1 - x)];
            }
        }

        photo.SetPixels(flippedPixels);
        photo.Apply();

        byte[] bytes = photo.EncodeToPNG();

        string fileName = "capture_" + System.DateTime.Now.ToString("yyyyMMddHHmmss") + ".png";
        string filePath = Path.Combine(Application.persistentDataPath, fileName);
        File.WriteAllBytes(filePath, bytes);

        if (webCamTexture != null && webCamTexture.isPlaying)
        {
            webCamTexture.Stop();
            Debug.Log("웹캠 정지");
        }

        Debug.Log("촬영 이미지 저장 경로: " + filePath);

        SystemManager.instance.GetImage(filePath);

        // 10초 뒤 씬 이동
        SystemManager.instance.ChangeScene(5);
    }

    void OnDisable()
    {
        if (webCamTexture != null && webCamTexture.isPlaying)
        {
            webCamTexture.Stop();
        }
    }
}
