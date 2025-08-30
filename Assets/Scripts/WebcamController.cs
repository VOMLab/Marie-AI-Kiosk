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

    //IEnumerator Start()
    //{
    //    // 1. 사용자에게 카메라 사용 권한을 요청합니다. (빌드 시 필수)
    //    yield return Application.RequestUserAuthorization(UserAuthorization.WebCam);

    //    if (Application.HasUserAuthorization(UserAuthorization.WebCam))
    //    {
    //        // 2. 사용 가능한 웹캠 장치가 있는지 확인합니다.
    //        WebCamDevice[] devices = WebCamTexture.devices;
    //        if (devices.Length == 0)
    //        {
    //            //statusText.text = "카메라를 찾을 수 없습니다.";
    //            Debug.LogError("카메라를 찾을 수 없습니다.");
    //            yield break; // 코루틴을 여기서 중단합니다.
    //        }

    //        // 3. 첫 번째 카메라로 WebCamTexture를 초기화합니다.
    //        webCamTexture = new WebCamTexture(devices[0].name);

    //        // 4. RawImage의 텍스처에 웹캠 텍스처를 연결합니다.
    //        rawImage.texture = webCamTexture;
    //        rawImage.rectTransform.localScale = new Vector3(1f, 1f, 1f); // 우선 좌우 반전 없이 정상 출력

    //        // 5. 웹캠 재생을 시작합니다.
    //        webCamTexture.Play();
    //        //statusText.text = "카메라 켜짐";
    //        Debug.Log("웹캠이 정상적으로 시작되었습니다.");
    //    }
    //    else
    //    {
    //        //statusText.text = "카메라 권한이\n거부되었습니다.";
    //        Debug.LogError("카메라 권한이 거부되었습니다.");
    //    }
    //}
    //void Start()
    //{
    //    // 모든 웹캠 장치 목록을 가져옵니다.
    //    WebCamDevice[] devices = WebCamTexture.devices;

    //    if (devices.Length == 0)
    //    {
    //        Debug.Log("No webcam detected.");
    //        return;
    //    }

    //    // 첫 번째 웹캠을 사용하여 WebCamTexture를 생성합니다.
    //    WebCamTexture webcamTexture = new WebCamTexture(devices[0].name);

    //    // RawImage 컴포넌트에 웹캠 영상을 할당합니다.
    //    rawImage.texture = webcamTexture;

    //    // 웹캠을 시작합니다.
    //    webcamTexture.Play();
    //}

    void OnEnable()
    {

        WebCamDevice[] devices = WebCamTexture.devices;
        Debug.Log(devices[0]);

        if (devices.Length == 0)
        {
            Debug.Log("카메라를 찾을 수 없습니다.");
            return;
        }

        webCamTexture = new WebCamTexture(devices[0].name);

        //webCamTexture = new WebCamTexture();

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
        //AdjustWebcamAspectRatio();
        //// 10초뒤 촬영
        StartCoroutine(CaptureImage(10));
    }

    //void AdjustWebcamAspectRatio()
    //{

    //    // 웹캠과 RawImage의 종횡비 계산
    //    float webcamAspect = (float)webCamTexture.width / webCamTexture.height;
    //    float rawImageAspect = rawImage.rectTransform.rect.width / rawImage.rectTransform.rect.height;

    //    Debug.Log($"웹캠 해상도: {webCamTexture.width}x{webCamTexture.height}, 종횡비: {webcamAspect:F2}");
    //    Debug.Log($"RawImage 크기: {rawImage.rectTransform.rect.width}x{rawImage.rectTransform.rect.height}, 종횡비: {rawImageAspect:F2}");

    //    // UV Rect를 조정하여 원본 비율 유지하면서 크롭
    //    if (webcamAspect > rawImageAspect)
    //    {
    //        // 웹캠이 더 넓은 경우 - 좌우를 크롭
    //        float cropRatio = rawImageAspect / webcamAspect;
    //        float offsetX = (1f - cropRatio) * 0.5f;
    //        rawImage.uvRect = new Rect(offsetX, 0f, cropRatio, 1f);
    //        Debug.Log($"좌우 크롭 적용: offsetX={offsetX:F3}, width={cropRatio:F3}");
    //    }
    //    else
    //    {
    //        // 웹캠이 더 높은 경우 - 상하를 크롭
    //        float cropRatio = webcamAspect / rawImageAspect;
    //        float offsetY = (1f - cropRatio) * 0.5f;
    //        rawImage.uvRect = new Rect(0f, offsetY, 1f, cropRatio);
    //        Debug.Log($"상하 크롭 적용: offsetY={offsetY:F3}, height={cropRatio:F3}");
    //    }
    //}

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
        for(int i = seconds; i > 0; i--) {
            countDownText.text = i.ToString();
            yield return new WaitForSeconds(1.0f);
        }

        Debug.Log("촬영 완료");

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
