using UnityEngine;
using System;
using System.Collections;
using System.IO;
using System.Net.WebSockets;
using System.Net.Http;
using System.Threading.Tasks;
using System.Threading;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine.Networking;
using UnityEngine.UI;

using System.Diagnostics;
using Debug = UnityEngine.Debug;
using System.Drawing;
using System.Drawing.Printing;
using System.Drawing.Drawing2D;

using TMPro;


public class SystemManager : MonoBehaviour
{
    private byte _userChoice;
    private string _imagePath;
    private string _loadedWorkflowJson;

	[Header("Streaming Asset 폴더에 .json 파일 저장")]
    [SerializeField] private string _comfyUIWorkflow_API = "sf_workflow_0526_fin.json";
    private string _imageInputNodeId = "14";
    private string _styleInputNodeId = "10";
    private string _finalNodeIdInWorkflow = "37";
    private string _kSamplerNodeId = "11";
    private string _currentPromptId = null;
    private volatile bool _isCurrentPromptExecuted = false;
    private Coroutine _imageDownloadCoroutine = null;

	[Header("ComfyUI에 사용될 이미지")]
    [SerializeField] private string _comfy_man;
	[SerializeField] private string _comfy_woman;

    // websocket 및 Http 관련
    [Header("Server Setting")]
    [SerializeField] private string serverAddress = "127.0.0.1:8000";
    private string clientId;
    private ClientWebSocket ws = null;
    private HttpClient httpClient = null;
    private CancellationTokenSource _wsCts = null;
    private Task _listenTask = null;

    public static SystemManager instance;
    public GameObject[] sceneObjects;
    public Texture2D LastComfyUIOutputImage { get; private set; }

    // 인쇄용
    public Texture2D printBackgroundImage;
    public Rect foregroundLayoutNormalized = new Rect(0.1f, 0.1f, 0.8f, 0.8f);
    public bool preserveForegroundAspect = true;
    public string targetPrinterName = "EPSON L8050 Series";

    [Header("프린트 카메라 세팅")] public Camera PrintCamera;
    public RawImage foregroundPrintUIRawImage;
    public int printOutputWidth = 400;
    public int printOutputHeight = 600;

    [Header("마지막 페이지 카운트다운 텍스트")]
    [SerializeField] private TextMeshProUGUI _countDownText;

    #region Unity 이벤트 메서드

    void Awake()
    {
        if (instance == null)
        {
            instance = this;
        }
        else
        {
            Destroy(gameObject);
        }

        // 워크플로우 입력 
        LoadWorkFlowApiAsync();

        // 씬 초기화
        InitializeScene();
    }


    async void OnDestroy()
    {

        if (_wsCts != null && !_wsCts.IsCancellationRequested)
        {
            _wsCts.Cancel();
        }

        if (_listenTask != null && !_listenTask.IsCompleted)
        {
            try
            {
                bool completedInTime = await Task.WhenAny(_listenTask, Task.Delay(TimeSpan.FromMilliseconds(500))) ==
                                       _listenTask;

            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning(ex.ToString());
            }

            _listenTask = null;
        }

        ClientWebSocket wsToCloseAndDispose = ws;

        if (wsToCloseAndDispose != null)
        {
            if (wsToCloseAndDispose.State == WebSocketState.Open ||
                wsToCloseAndDispose.State == WebSocketState.CloseReceived)
            {
                try
                {
                    using (var finalCloseCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200)))
                    {
                        await wsToCloseAndDispose.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty,
                            finalCloseCts.Token);
                    }
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning(e.ToString());
                }

                wsToCloseAndDispose.Dispose();
            }

            ws = null;

            _wsCts?.Dispose();
            _wsCts = null;

            httpClient?.Dispose();
            httpClient = null;
        }

    }

    #endregion

    #region 씬 전환 메서드

    private void InitializeScene()
    {
        for (int i = 0; i < sceneObjects.Length; i++)
        {
            if (i == 0)
            {
                continue;
            }
            else
            {
                sceneObjects[i].SetActive(false);
            }
        }
    }
    


    public void ChangeScene(int sceneIndex)
    {
        if (sceneIndex == 6)
        {
            // 마지막 씬에서 10초 뒤 초기화
            StartCoroutine(WaitForResetScene(20));
        }

        sceneObjects[sceneIndex - 1].SetActive(false);
        sceneObjects[sceneIndex].SetActive(true);
    }

    public void ResetScene()
    {
        for (int i = 0; i < sceneObjects.Length; i++)
        {
            if (i == 0)
            {
                sceneObjects[i].SetActive(true);
            }
            else
            {
                sceneObjects[i].SetActive(false);
            }
        }
    }

    IEnumerator WaitForResetScene(int seconds)
    {       
        for(int i = seconds; i > 0; i--) {
            _countDownText.text = i.ToString();
            yield return new WaitForSeconds(1.0f);
        }

        ResetScene();
    }

    public async Task PrepareForNewUserSession()
    {
        UnityEngine.Debug.Log("새로운 사용자 세션 구성중");

        if (_wsCts != null && !_wsCts.IsCancellationRequested)
        {
            _wsCts.Cancel();
        }

        if (_listenTask != null && _listenTask.IsCompleted)
        {
            try
            {
                await Task.WhenAny(_listenTask, Task.Delay(TimeSpan.FromMilliseconds(500)));
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning("이전 작업 진행중");
            }

            _listenTask = null;
        }


        ClientWebSocket wsToDispose = ws;
        ws = null;

        if (wsToDispose != null)
        {
            if (wsToDispose.State == WebSocketState.Open || wsToDispose.State == WebSocketState.Connecting)
            {
                try
                {
                    CancellationTokenSource cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await wsToDispose.CloseAsync(WebSocketCloseStatus.NormalClosure, "새로운 세션", cts.Token);
                    UnityEngine.Debug.Log("이전 연결이 정상적으로 종료");
                }
                catch (OperationCanceledException)
                {
                    UnityEngine.Debug.LogWarning("이전 Websocket 닫기 작업시간 초과");
                }
            }

            wsToDispose.Dispose();
        }

        _wsCts?.Dispose();
        _wsCts = null;

        // 상태 변수 초기화
        _imagePath = null;
        _currentPromptId = null;
        _isCurrentPromptExecuted = false;

        if (LastComfyUIOutputImage != null)
        {
            Destroy(LastComfyUIOutputImage);
            LastComfyUIOutputImage = null;
        }

        if (_imageDownloadCoroutine != null)
        {
            StopCoroutine(_imageDownloadCoroutine);
            _imageDownloadCoroutine = null;
        }

        // 새 세션을 위한 리소스 생성
        _wsCts = new CancellationTokenSource();
        clientId = Guid.NewGuid().ToString();
        ws = new ClientWebSocket();

        httpClient?.Dispose();
        httpClient = new HttpClient();

        Uri comfyWsUri = new Uri($"ws://{serverAddress}/ws?clientId={clientId}");

        try
        {
            if (ws == null)
                throw new InvalidOperationException(
                    "'ws' is null before ConnectAsync. This should not happen if re-instantiated correctly.");
            if (_wsCts == null)
                throw new InvalidOperationException(
                    "'_wsCts' is null before ConnectAsync. This should not happen if re-instantiated correctly.");

            await ws.ConnectAsync(comfyWsUri, _wsCts.Token);
            UnityEngine.Debug.Log("새로운 소캣 연결 완료");
            _listenTask = ListenForWebSocketMessagesAsync(_wsCts.Token);
        }
        catch (OperationCanceledException)
        {
            UnityEngine.Debug.Log($"{comfyWsUri}");
        }

        UnityEngine.Debug.Log("새로운 세션 준비 완료");
    }

    #endregion

    public void SetUserChoice(string choice)
    {
        if (choice == "남자")
        {
            _userChoice = 1;
        }
        else if (choice == "여자")
        {
            _userChoice = 0;
        }
    }

    public void GetImage(string imagePath)
    {
        _imagePath = imagePath;
    }

    void LoadWorkFlowApiAsync()
    {
        string filePath = Path.Combine(Application.streamingAssetsPath, _comfyUIWorkflow_API);

        string jsonString = File.ReadAllText(filePath);
        _loadedWorkflowJson = jsonString;
    }

    public void StartComfyUIProcessingForCurrentImage()
    {
        StartCoroutine(ProcessImageWithComfyUICore(6));
    }

    private IEnumerator ProcessImageWithComfyUICore(int changeSceneIndex)
    {
        string modifiedWorkflow = ModifyWorkflowWithImage(_loadedWorkflowJson, _imageInputNodeId, _styleInputNodeId,
            _kSamplerNodeId, _imagePath);

        _isCurrentPromptExecuted = false;

        Task<bool> queueTask = QueueComfyWorkflowAsync(modifiedWorkflow);

        yield return new WaitUntil(() => queueTask.IsCompleted);

        yield return new WaitUntil(() => _isCurrentPromptExecuted);

        ChangeScene(changeSceneIndex);

        _currentPromptId = null;
        _isCurrentPromptExecuted = false;

        UnityEngine.Debug.Log("ProcessImageWithComfyUICore 코루틴 정상 종료");
    }

    private string ModifyWorkflowWithImage(string workflowJsonApi, string imageNodeId, string styleImageNodeId,
        string kSamplerNodeId, string newImagePath)
    {
        try
        {
            // 1. 문자열로 된 JSON API를 JObject로 파싱
            JObject workflow = JObject.Parse(workflowJsonApi);

            // 2. imageNodeId를 사용해서 특정 노드 서칭
            JToken nodeToUpdate = workflow[imageNodeId];
            JToken styleNodeToUpdate = workflow[styleImageNodeId];

            if (nodeToUpdate != null && nodeToUpdate["inputs"] != null)
            {
                nodeToUpdate["inputs"]["image"] = newImagePath;
                UnityEngine.Debug.Log("워크플로우 인풋 노드 변경 완료");
            }
            else
            {
                UnityEngine.Debug.Log("워크플로우 노드 변경 실패");
                return null;
            }

            if (styleNodeToUpdate != null && styleNodeToUpdate["inputs"] != null)
            {
                if (_userChoice == 0)
                {
                    styleNodeToUpdate["inputs"]["image"] = _comfy_woman;
                }
                else if (_userChoice == 1)
                {
                    styleNodeToUpdate["inputs"]["image"] = _comfy_man;
                }
            }

            if (!string.IsNullOrEmpty(kSamplerNodeId))
            {
                JToken kSamplerNodeToUpdate = workflow[kSamplerNodeId];
                if (kSamplerNodeToUpdate != null && kSamplerNodeToUpdate["inputs"] != null)
                {
                    int randomSeed = UnityEngine.Random.Range(0, int.MaxValue);
                    kSamplerNodeToUpdate["inputs"]["seed"] = randomSeed;
                }
            }

            return workflow.ToString();
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("워크플로우 JSON 수정중 오류 발생" + e.Message);
            return null;
        }
    }

    private async Task<bool> QueueComfyWorkflowAsync(string modifiedWorkflowJson)
    {
        if (ws.State != WebSocketState.Open)
        {
            return false;
        }

        try
        {
            string queuePromptUrl = $"http://{serverAddress}/prompt";

            JObject payload = new JObject
            {
                ["client_id"] = this.clientId,
                ["prompt"] = JObject.Parse(modifiedWorkflowJson)
            };

            // HTTP 본문 생성
            HttpContent content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");

            HttpResponseMessage response = await httpClient.PostAsync(queuePromptUrl, content);

            if (response.IsSuccessStatusCode)
            {
                string responseBody = await response.Content.ReadAsStringAsync();
                JObject responseJson = JObject.Parse(responseBody);
                _currentPromptId = responseJson["prompt_id"]?.ToString();

                if (!string.IsNullOrEmpty(_currentPromptId))
                {
                    UnityEngine.Debug.Log($"프롬프트가 성공적으로 큐에 등록되었습니다.");
                }
                else
                {
                    _currentPromptId = null;
                    return false;
                }

                return true;
            }
            else
            {
                string errorBody = await response.Content.ReadAsStringAsync();
                _currentPromptId = null;
                return false;
            }
        }
        catch (Exception e)
        {
            _currentPromptId = null;
            return false;
        }
    }


    /// <summary>
    /// Websocket을 통해 ComfyUI 서버로부터 메시지를 비동기적으로 수신
    /// </summary>
    private async Task ListenForWebSocketMessagesAsync(CancellationToken token)
    {
        byte[] buffer = new byte[8192];
        MemoryStream messageStream = null;
        ClientWebSocket currentWsInstance = ws;

        if (currentWsInstance == null)
        {
            UnityEngine.Debug.LogError("ListenForWebSocketMessageAsync : null error");
            return;
        }

        try
        {
            while (currentWsInstance.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                messageStream = new MemoryStream();
                WebSocketReceiveResult result;

                do
                {
                    if (token.IsCancellationRequested)
                    {
                        messageStream?.Dispose();
                        return;
                    }

                    ArraySegment<byte> bufferSegment = new ArraySegment<byte>(buffer);
                    result = await currentWsInstance.ReceiveAsync(bufferSegment, token);

                    if (result.MessageType == WebSocketMessageType.Close)
                    {
                        messageStream?.Dispose();

                        if (currentWsInstance.State == WebSocketState.Open ||
                            currentWsInstance.State == WebSocketState.CloseReceived)
                        {
                            await currentWsInstance.CloseAsync(WebSocketCloseStatus.NormalClosure, string.Empty,
                                CancellationToken.None);
                        }

                        return;
                    }

                    if (bufferSegment.Array != null)
                    {
                        messageStream.Write(bufferSegment.Array, bufferSegment.Offset, result.Count);
                    }
                } while (!result.EndOfMessage);

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    string message = Encoding.UTF8.GetString(messageStream.ToArray());
                    ProcessWebSocketMessage(message);
                }

                messageStream.Dispose();
                messageStream = null;
            }
        }
        catch (WebSocketException wse)
        {
            UnityEngine.Debug.LogError("수신 중 오류 발생");
        }
        finally
        {
            messageStream?.Dispose();

            // if (ws.State != WebSocketState.Closed && ws.State != WebSocketState.Aborted)
            // {
            //     await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Client Closing", CancellationToken.None);
            // }

            UnityEngine.Debug.Log("WebSocket 메시지 수신 루프 종료");
        }
    }

    /// <summary>
    /// 수신한 websocket message를 파싱하고 처리
    /// </summary>
    /// <param name="message"></param>
    private void ProcessWebSocketMessage(string message)
    {
        try
        {
            JObject msgJson = JObject.Parse(message);
            string type = msgJson["type"]?.ToString();

            if (type == "executed")
            {
                JToken data = msgJson["data"];
                string executedPromptId = data?["prompt_id"]?.ToString(); // 아이디
                string executedNodeId = data?["node"]?.ToString(); // 마지막 노드

                if (!string.IsNullOrEmpty(executedPromptId) && executedPromptId == _currentPromptId &&
                    !string.IsNullOrEmpty(executedNodeId) && executedNodeId == _finalNodeIdInWorkflow)
                {
                    UnityEngine.Debug.Log(
                        $"Prompt ID ({_currentPromptId}) 및 최종 노드 ID ({_finalNodeIdInWorkflow}) 일치! 이미지 처리가 '최종적으로' 완료된 것으로 간주합니다. _isCurrentPromptExecuted를 true로 설정합니다.");
                    JToken imagesOutput = data?["output"]?["images"];

                    if (imagesOutput != null && imagesOutput.Type == JTokenType.Array && imagesOutput.HasValues)
                    {
                        JToken firstImageInfo = imagesOutput[0];
                        string filename = firstImageInfo["filename"]?.ToString();
                        string subfolder = firstImageInfo["subfolder"]?.ToString() ?? "";
                        string imageType = firstImageInfo["type"]?.ToString() ?? "output";

                        if (!string.IsNullOrEmpty(filename))
                        {
                            if (_imageDownloadCoroutine != null)
                            {
                                StopCoroutine(_imageDownloadCoroutine);
                            }

                            _imageDownloadCoroutine =
                                StartCoroutine(DownloadComfyUIImage(filename, subfolder, imageType));
                        }
                    }
                }
            }
            else if (type == "status")
            {

            }
            else if (type == "executing")
            {
                string nodeId = msgJson["data"]?["node"]?.ToString();
                string promptId = msgJson["data"]?["prompt_id"]?.ToString();
                if (promptId == _currentPromptId)
                {
                    UnityEngine.Debug.Log($"Node '{nodeId}' (PromptID: {_currentPromptId})");
                }
            }
        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError("WebSocket 메시지 처리 중 오류 발생" + e.Message);
        }

    }

    private IEnumerator DownloadComfyUIImage(string filename, string subfolder, string imageType)
    {
        string imageUrl =
            $"http://{serverAddress}/view?filename={Uri.EscapeDataString(filename)}&subfolder={Uri.EscapeDataString(subfolder)}&type={Uri.EscapeDataString(imageType)}&rand={UnityEngine.Random.value}";

        using (UnityWebRequest www = UnityWebRequestTexture.GetTexture(imageUrl))
        {
            yield return www.SendWebRequest();

            if (www.result == UnityWebRequest.Result.Success)
            {
                LastComfyUIOutputImage = DownloadHandlerTexture.GetContent(www);

                if (LastComfyUIOutputImage != null)
                {
                    _isCurrentPromptExecuted = true;

                    if (PrintCamera != null && (foregroundPrintUIRawImage != null))
                    {
                        yield return StartCoroutine(CaptureAndPrintRoutine(LastComfyUIOutputImage));
                    }
                }
                else
                {
                    LastComfyUIOutputImage = null;
                    _isCurrentPromptExecuted = false;
                }
            }
            else
            {
                LastComfyUIOutputImage = null;
                _isCurrentPromptExecuted = false;
            }
        }

        _imageDownloadCoroutine = null;
    }


    private IEnumerator CaptureAndPrintRoutine(Texture2D comfyResultTexture)
    {
        foregroundPrintUIRawImage.texture = comfyResultTexture;

        yield return new WaitForEndOfFrame();

        RenderTexture rt = null;
        Texture2D capturedImage = null;
        RenderTexture previousActive = RenderTexture.active;

        try
        {
            rt = RenderTexture.GetTemporary(printOutputWidth, printOutputHeight, 24);

            PrintCamera.targetTexture = rt;
            PrintCamera.enabled = true;

            PrintCamera.Render();

            PrintCamera.enabled = false;
            PrintCamera.targetTexture = null;

            RenderTexture.active = rt;
            capturedImage = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            capturedImage.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            capturedImage.Apply();
        }
        catch (Exception e)
        {
            Debug.Log(e);
        }
        finally
        {
            RenderTexture.active = previousActive;
            if (rt != null) RenderTexture.ReleaseTemporary(rt);
        }

        if (capturedImage != null)
        {
            string tempPrintImagePath = Path.Combine(Application.persistentDataPath, "temp.png");
            try
            {
                byte[] imageBytes = capturedImage.EncodeToPNG();
                File.WriteAllBytes(tempPrintImagePath, imageBytes);

                // 프린트 진행하는 부분
                //PrintImage(tempPrintImagePath);
                //PrintImageUsingDLL(tempPrintImagePath);
                //PrintImageWithDefaultViewer(tempPrintImagePath);

                PrintImageAutomated(tempPrintImagePath);

                if (capturedImage != LastComfyUIOutputImage)
                {
                    Destroy(capturedImage);
                }
            }
            catch (Exception e)
            {
                Debug.Log(e);
            }
        }

    }

    void PrintImage(string imagePath)
    {
        Process printProcess = new Process();

        try
        {
            printProcess.StartInfo.FileName = "mspaint.exe";
            printProcess.StartInfo.Arguments = $"/pt \"{imagePath}\" \"{targetPrinterName}\"";
            printProcess.StartInfo.CreateNoWindow = true;
            printProcess.StartInfo.UseShellExecute = true;

            printProcess.Start();

        }
        catch (Exception e)
        {
            UnityEngine.Debug.LogError(e.Message);
        }
    }

    public void PrintImageUsingDLL(string imagePath)
    {
        if (string.IsNullOrEmpty(targetPrinterName))
        {
            Debug.LogError("PMM_DLL: 대상 프린터 이름이 지정되지 않았습니다.");
            return;
        }

        if (!File.Exists(imagePath))
        {
            Debug.LogError($"PMM_DLL: 인쇄할 이미지 파일을 찾을 수 없습니다: {imagePath}");
            return;
        }

        try
        {
            using (PrintDocument pd = new PrintDocument())
            {
                pd.PrinterSettings.PrinterName = targetPrinterName;
                pd.DefaultPageSettings.Landscape = false;

                // 용지 크기 설정
                PaperSize customPaperSize = new PaperSize("4x6 Photo", 400, 600);
                pd.DefaultPageSettings.PaperSize = customPaperSize;
                pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

                // DPI 설정
                bool resolutionSet = false;
                foreach (PrinterResolution pr in pd.PrinterSettings.PrinterResolutions)
                {
                    if (pr.Kind == PrinterResolutionKind.High)
                    {
                        pd.DefaultPageSettings.PrinterResolution = pr;
                        Debug.Log($"PMM_DLL: 프린터 해상도 설정: {pr.X}x{pr.Y} DPI, Kind: {pr.Kind}");
                        resolutionSet = true;
                        break;
                    }
                }

                if (!resolutionSet)
                {
                    pd.DefaultPageSettings.PrinterResolution = new PrinterResolution
                    { Kind = PrinterResolutionKind.Custom, X = 300, Y = 300 };
                    Debug.Log("PMM_DLL: 기본 해상도를 300x300 DPI로 설정");
                }

                pd.PrintPage += (sender, e) =>
                {
                    try
                    {
                        using (System.Drawing.Image img = System.Drawing.Image.FromFile(imagePath))
                        {
                            Debug.Log($"PMM_DLL: 로드된 이미지 크기: {img.Width}x{img.Height}");
                            System.Drawing.RectangleF srcRect = new System.Drawing.RectangleF(0, 0, img.Width, img.Height);
                            System.Drawing.RectangleF destRect = e.Graphics.VisibleClipBounds;

                            // 종횡비 유지
                            float imgAspect = (float)img.Width / img.Height;
                            float destAspect = destRect.Width / destRect.Height;
                            if (imgAspect > destAspect)
                            {
                                float newHeight = destRect.Height;
                                float newWidth = newHeight * imgAspect;
                                destRect = new System.Drawing.RectangleF(destRect.X + (destRect.Width - newWidth) / 2,
                                    destRect.Y, newWidth, newHeight);
                            }
                            else
                            {
                                float newWidth = destRect.Width;
                                float newHeight = newWidth / imgAspect;
                                destRect = new System.Drawing.RectangleF(destRect.X,
                                    destRect.Y + (destRect.Height - newHeight) / 2, newWidth, newHeight);
                            }

                            Debug.Log(
                                $"PMM_DLL: 조정된 destRect: X={destRect.X:F2}, Y={destRect.Y:F2}, Width={destRect.Width:F2}, Height={destRect.Height:F2}");
                            Debug.Log(
                                $"PMM_DLL: 페이지 설정 - 용지: {e.PageSettings.PaperSize.PaperName}, W:{e.PageSettings.PaperSize.Width}, H:{e.PageSettings.PaperSize.Height}");
                            Debug.Log(
                                $"PMM_DLL: 여백: L{e.PageSettings.Margins.Left}, T{e.PageSettings.Margins.Top}, R{e.PageSettings.Margins.Right}, B{e.PageSettings.Margins.Bottom}");
                            Debug.Log($"PMM_DLL: 그래픽스 DPI: {e.Graphics.DpiX}x{e.Graphics.DpiY}");
                            Debug.Log($"PMM_DLL: VisibleClipBounds: {e.Graphics.VisibleClipBounds}");

                            e.Graphics.ResetTransform();
                            e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            e.Graphics.DrawImage(img, destRect, srcRect, GraphicsUnit.Pixel);
                        }
                    }
                    catch (Exception exInner)
                    {
                        Debug.LogError($"PMM_DLL: PrintPage 오류: {exInner.Message}\n{exInner.StackTrace}");
                    }
                };

                pd.Print();
                Debug.Log($"PMM_DLL: 인쇄 작업 전송 완료 ({imagePath})");
            }
        }
        catch (InvalidPrinterException ipe)
        {
            Debug.LogError($"PMM_DLL: 프린터 설정 오류 ('{targetPrinterName}'): {ipe.Message}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"PMM_DLL: 인쇄 중 예외 발생: {ex.ToString()}");
        }
    }

    public void PrintImageWithDefaultViewer(string imagePath)
    {
        if (!System.IO.File.Exists(imagePath))
        {
            Debug.LogError($"PMM_Viewer: 이미지 파일을 찾을 수 없습니다: {imagePath}");
            return;
        }

        try
        {
            System.Diagnostics.Process process = new System.Diagnostics.Process();
            process.StartInfo.FileName = imagePath; // 이미지 파일을 직접 실행 파일로 지정
            process.StartInfo.Verb = "print"; // "인쇄" 동사 사용
            process.StartInfo.CreateNoWindow = true;
            process.StartInfo.WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden;
            // process.StartInfo.UseShellExecute = true; // 기본적으로 true

            // 특정 프린터를 지정하는 것은 이 방식에서는 직접적으로 어려울 수 있으며,
            // Windows의 기본 프린터 또는 마지막으로 사용한 프린터로 인쇄될 가능성이 높습니다.
            // 만약 특정 프린터로 보내려면, 기본 프린터를 미리 변경해두거나,
            // 해당 이미지 뷰어가 /pt 같은 프린터 지정 명령어를 지원하는지 확인해야 합니다 (보통 지원 안 함).

            process.Start();
            Debug.Log($"PMM_Viewer: 기본 이미지 뷰어를 통해 인쇄 시도: {imagePath}");

            // 이 방식은 인쇄 대화상자가 나타날 수 있으며, 완전 자동은 아닐 수 있습니다.
            // 또한, 인쇄 완료를 프로그램이 알기 어렵습니다.
        }
        catch (Exception ex)
        {
            Debug.LogError($"PMM_Viewer: 기본 뷰어 인쇄 중 오류: {ex.ToString()}");
        }
    }

    public void PrintImageAutomated(string imagePath) // 새 메서드 이름
    {
        if (string.IsNullOrEmpty(targetPrinterName))
        {
            Debug.LogError("PMM_Auto: 대상 프린터 이름이 지정되지 않았습니다.");
            return;
        }

        if (!File.Exists(imagePath))
        {
            Debug.LogError($"PMM_Auto: 인쇄할 이미지 파일을 찾을 수 없습니다: {imagePath}");
            return;
        }

        try
        {
            PrintDocument pd = new PrintDocument();
            pd.PrinterSettings.PrinterName = targetPrinterName;
            pd.DefaultPageSettings.Landscape = false; // 세로 방향으로 설정

            PaperSize selectedPaperSize = null;
            bool borderlessPaperFound = false;

            // 프린터가 지원하는 용지 크기 목록에서 "여백 없음" 관련 4x6 용지 검색
            foreach (PaperSize ps in pd.PrinterSettings.PaperSizes)
            {
                // 프린터 드라이버마다 '여백 없음' 용지 이름이 다를 수 있습니다.
                // 일반적인 키워드: "borderless", "여백 없음", "edge-to-edge" 등
                // 정확한 이름 확인을 위해 ps.PaperName을 로그로 출력해볼 수 있습니다.
                // 예: Debug.Log($"PMM_Auto: Available Paper: {ps.PaperName}, Width: {ps.Width}, Height: {ps.Height}, Kind: {ps.Kind}");
                bool nameMatches = ps.PaperName.ToLower().Contains("borderless") ||
                                   ps.PaperName.ToLower().Contains("여백 없음") ||
                                   ps.PaperName.ToLower().Contains("edge to edge") ||
                                   ps.PaperName.ToLower().Contains("사진(여백 없음)"); // 예시 추가

                // 4x6인치 (1인치 = 100단위 이므로 400x600 또는 그 반대)
                bool sizeMatches = (ps.Width == 400 && ps.Height == 600) ||
                                   (ps.Width == 600 && ps.Height == 400 && pd.DefaultPageSettings.Landscape);


                if (nameMatches && sizeMatches)
                {
                    selectedPaperSize = ps;
                    borderlessPaperFound = true;
                    Debug.Log(
                        $"PMM_Auto: 여백 없는 용지 발견 및 선택: {ps.PaperName}, W:{ps.Width}, H:{ps.Height}, Kind:{ps.Kind}");
                    break;
                }
            }

            if (borderlessPaperFound)
            {
                pd.DefaultPageSettings.PaperSize = selectedPaperSize;
                Debug.Log($"PMM_Auto: 선택된 용지: {pd.DefaultPageSettings.PaperSize.PaperName}");
            }
            else
            {
                Debug.LogWarning(
                    "PMM_Auto: 프린터에서 지정된 여백 없는 4x6 용지를 찾을 수 없습니다. 수동으로 생성한 '4x6 Photo' 용지를 사용합니다. 여백이 발생할 수 있습니다.");
                // 기존처럼 커스텀 PaperSize를 사용 (이 경우 프린터가 여백 없음을 지원하지 않을 수 있음)
                pd.DefaultPageSettings.PaperSize = new PaperSize("4x6 Photo", 400, 600);
            }

            // 여백은 항상 0으로 설정하여 최대한 여백 없음을 시도
            pd.DefaultPageSettings.Margins = new Margins(0, 0, 0, 0);

            // 프린터 해상도 설정 시도 (기존 코드 참조)
            bool resolutionSet = false;
            foreach (PrinterResolution pkResolution in pd.PrinterSettings.PrinterResolutions)
            {
                if (pkResolution.Kind == PrinterResolutionKind.High)
                {
                    pd.DefaultPageSettings.PrinterResolution = pkResolution;
                    Debug.Log(
                        $"PMM_Auto: 프린터 해상도를 High로 설정: {pkResolution.X}x{pkResolution.Y} DPI, Kind: {pkResolution.Kind}");
                    resolutionSet = true;
                    break;
                }
            }

            if (!resolutionSet && pd.PrinterSettings.PrinterResolutions.Count > 0)
            {
                // High가 없다면 사용 가능한 것 중 마지막 (보통 고해상도) 또는 특정 값으로 설정
                // pd.DefaultPageSettings.PrinterResolution = pd.PrinterSettings.PrinterResolutions[pd.PrinterSettings.PrinterResolutions.Count - 1];
                // Debug.Log($"PMM_Auto: 프린터 해상도를 사용 가능한 것 중 마지막으로 설정: {pd.DefaultPageSettings.PrinterResolution.X}x{pd.DefaultPageSettings.PrinterResolution.Y} DPI, Kind: {pd.DefaultPageSettings.PrinterResolution.Kind}");
                // 또는 DPI 직접 지정 (프린터가 지원해야 함)
                pd.DefaultPageSettings.PrinterResolution = new PrinterResolution
                    { Kind = PrinterResolutionKind.Custom, X = 300, Y = 300 };
                Debug.LogWarning("PMM_Auto: High 해상도 옵션을 찾지 못해 300x300 DPI로 설정합니다.");
            }


            pd.PrintPage += (sender, e) =>
            {
                try
                {
                    using (System.Drawing.Image img = System.Drawing.Image.FromFile(imagePath))
                    {
                        Debug.Log($"PMM_Auto: 로드된 이미지 크기: {img.Width}px x {img.Height}px");
                        Debug.Log(
                            $"PMM_Auto: PageSettings - PaperSize: {e.PageSettings.PaperSize.PaperName} (W:{e.PageSettings.PaperSize.Width}, H:{e.PageSettings.PaperSize.Height}), Margins: {e.PageSettings.Margins}");
                        Debug.Log(
                            $"PMM_Auto: Graphics - PageUnit: {e.Graphics.PageUnit}, DPI: {e.Graphics.DpiX}x{e.Graphics.DpiY}");
                        Debug.Log(
                            $"PMM_Auto: Bounds - PageBounds: {e.PageBounds}, MarginBounds: {e.MarginBounds}, VisibleClipBounds: {e.Graphics.VisibleClipBounds}");

                        // 그리기 대상 영역 설정 (여백없는 용지가 제대로 선택되었다면 MarginBounds가 PageBounds와 거의 같거나, VisibleClipBounds가 전체 영역을 의미해야 함)
                        System.Drawing.RectangleF destRect = e.Graphics.VisibleClipBounds; // Margins(0,0,0,0)이므로 PageBounds와 유사해야 함

                        System.Drawing.RectangleF srcRect = new System.Drawing.RectangleF(0, 0, img.Width, img.Height);

                        if (preserveForegroundAspect)
                        {
                            float imgAspect = (float)img.Width / img.Height;
                            float destAspect = destRect.Width / destRect.Height;

                            if (imgAspect > destAspect) // 이미지가 대상 영역보다 넓은 경우 (높이에 맞춰 스케일링, 가로 중앙 정렬)
                            {
                                float newWidth = destRect.Height * imgAspect;
                                destRect = new System.Drawing.RectangleF(destRect.X + (destRect.Width - newWidth) / 2,
                                    destRect.Y, newWidth, destRect.Height);
                            }
                            else // 이미지가 대상 영역보다 높거나 종횡비가 같은 경우 (너비에 맞춰 스케일링, 세로 중앙 정렬)
                            {
                                float newHeight = destRect.Width / imgAspect;
                                destRect = new System.Drawing.RectangleF(destRect.X,
                                    destRect.Y + (destRect.Height - newHeight) / 2, destRect.Width, newHeight);
                            }

                            Debug.Log($"PMM_Auto: 종횡비 유지 적용 후 destRect: {destRect}");
                        }
                        else
                        {
                            Debug.Log($"PMM_Auto: 종횡비 유지 안 함. destRect: {destRect} 에 이미지를 채웁니다.");
                        }

                        e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        e.Graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

                        // 최종적으로 이미지를 그립니다.
                        e.Graphics.DrawImage(img, destRect, srcRect, GraphicsUnit.Pixel);
                        Debug.Log(
                            $"PMM_Auto: DrawImage(img, destRect:[{destRect.Width}x{destRect.Height}], srcRect:[{srcRect.Width}x{srcRect.Height}]) 호출 완료");
                    }
                }
                catch (Exception exInner)
                {
                    Debug.LogError($"PMM_Auto: PrintPage 이벤트 내 오류 발생: {exInner.Message}\n{exInner.StackTrace}");
                }
            };

            pd.PrintController = new StandardPrintController(); // 인쇄 대화상자 없이 바로 인쇄
            pd.Print();
            Debug.Log($"PMM_Auto: 인쇄 작업 전송 완료 ({imagePath})");
        }
        catch (InvalidPrinterException ipe)
        {
            Debug.LogError($"PMM_Auto: 잘못된 프린터 또는 프린터 설정 오류 ('{targetPrinterName}'): {ipe.Message}\n{ipe.StackTrace}");
        }
        catch (Exception ex)
        {
            Debug.LogError($"PMM_Auto: 인쇄 중 예외 발생: {ex.ToString()}");
        }
    }
}