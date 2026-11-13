using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// 플레이 화면의 분위기를 잡는다. 씬에 오브젝트를 더하지 않고 있는 것(카메라, 조명, Global Volume, Child 색)만 다듬는다
// 배경은 카메라 뒤쪽 끝에 붙인 UI(그라데이션 + 빛 번짐)로 그린다
// 씬을 고치지 않아도 되도록 시작할 때 Main Camera에 스스로 붙는다. 이 파일을 지우면 원래 화면으로 돌아간다
[RequireComponent(typeof(Camera))]
public class StageLook : MonoBehaviour
{
    [Header("Camera")]
    // 좁은 화각으로 멀리서 보면 줄마다 카드 크기가 덜 달라져 그림이 한 장으로 읽힌다
    [SerializeField] private float fieldOfView = 26f;
    // 내려다보는 각도
    [SerializeField] private float pitch = 3f;
    // Child 무리가 화면 높이, 가사 패널을 뺀 너비에서 차지하는 비율
    [SerializeField] private float fillHeight = 0.74f;
    [SerializeField] private float fillWidth = 0.8f;
    // 키보드로 카메라를 좌우로 돌릴 수 있는 최대 각도와 속도(도/초)
    [SerializeField] private float orbitLimit = 50f;
    [SerializeField] private float orbitSpeed = 70f;
    // 돌다가 멈출 때 부드럽게 따라가는 시간(초)
    [SerializeField] private float orbitSmoothTime = 0.12f;

    [Header("Backdrop")]
    [SerializeField] private Color topColor = new Color(0.035f, 0.05f, 0.12f);
    [SerializeField] private Color middleColor = new Color(0.1f, 0.13f, 0.27f);
    [SerializeField] private Color bottomColor = new Color(0.03f, 0.035f, 0.075f);
    // Child 무리 뒤의 빛 번짐
    [SerializeField] private Color glowColor = new Color(0.42f, 0.5f, 1f, 0.34f);
    // 발밑 바닥에 떨어진 빛
    [SerializeField] private Color floorColor = new Color(1f, 0.84f, 0.6f, 0.2f);
    // 박마다 빛 번짐이 밝아지는 정도
    [SerializeField] private float beatPulse = 0.12f;

    [Header("Light")]
    [SerializeField] private Color keyColor = new Color(1f, 0.95f, 0.88f);
    [SerializeField] private float keyIntensity = 0.55f;
    [SerializeField] private Color frontColor = new Color(1f, 0.98f, 0.95f);
    [SerializeField] private float frontIntensity = 1.5f;
    [SerializeField] private Color ambientSky = new Color(0.42f, 0.46f, 0.62f);
    [SerializeField] private Color ambientEquator = new Color(0.36f, 0.36f, 0.42f);
    [SerializeField] private Color ambientGround = new Color(0.3f, 0.25f, 0.22f);

    [Header("Child")]
    [SerializeField] private Color childColor = new Color(0.93f, 0.9f, 0.86f);
    [SerializeField] private float childSmoothness = 0.3f;
    // 기본 머티리얼은 회색이라 카드 그림이 어둡게 나온다. 흰색으로 덮어 그림 색을 살린다
    [SerializeField] private Color cardColor = Color.white;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

    private Camera stageCamera;
    private SummonManager summonManager;
    private UIManager uiManager;
    private InputManager inputManager;
    // 관객 기준 오른쪽으로 돈 각도. targetOrbit을 orbit이 부드럽게 따라간다
    private float targetOrbit;
    private float orbit;
    private float orbitVelocity;
    private RectTransform glow;
    private RectTransform floor;
    private Image glowImage;
    private Bounds stageBounds;
    private bool framed;
    private Vector2Int framedScreen;
    private float pulse;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Attach()
    {
        Camera main = Camera.main;
        if (main != null && main.GetComponent<StageLook>() == null)
            main.gameObject.AddComponent<StageLook>();
    }

    private void Awake()
    {
        stageCamera = GetComponent<Camera>();
        summonManager = FindAnyObjectByType<SummonManager>();
        uiManager = FindAnyObjectByType<UIManager>();
        inputManager = FindAnyObjectByType<InputManager>();

        ApplyCamera();
        ApplyLights();
        ApplyVolume();
        BuildBackdrop();
    }

    private void Start()
    {
        if (summonManager == null) return;

        if (summonManager.IsSummoned)
            OnSummoned();
        else
            summonManager.OnSummoned += OnSummoned;

        if (Metronome.Instance != null)
            Metronome.Instance.OnBeat += OnBeat;
    }

    private void OnDestroy()
    {
        if (summonManager != null)
            summonManager.OnSummoned -= OnSummoned;
        if (Metronome.Instance != null)
            Metronome.Instance.OnBeat -= OnBeat;
    }

    private void OnBeat(int beat) => pulse = 1f;

    private void Update()
    {
        // 창 크기가 바뀌면 가사 패널이 차지하는 비율도 바뀌므로 구도를 다시 잡는다
        if (framed && (Screen.width != framedScreen.x || Screen.height != framedScreen.y))
            Frame();

        // 좌우 키로 Child 무리를 중심에 두고 카메라를 돌린다
        if (framed && inputManager != null)
        {
            targetOrbit = Mathf.Clamp(targetOrbit + inputManager.OrbitInput * orbitSpeed * Time.unscaledDeltaTime, -orbitLimit, orbitLimit);
            float next = Mathf.SmoothDamp(orbit, targetOrbit, ref orbitVelocity, orbitSmoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
            if (!Mathf.Approximately(next, orbit))
            {
                orbit = next;
                Frame();
            }
        }

        if (glowImage == null) return;
        pulse = Mathf.MoveTowards(pulse, 0f, Time.deltaTime * 2.5f);
        Color color = glowColor;
        color.a += beatPulse * pulse * pulse;
        glowImage.color = color;
    }

    private void ApplyCamera()
    {
        stageCamera.clearFlags = CameraClearFlags.SolidColor;
        stageCamera.backgroundColor = bottomColor;
        stageCamera.fieldOfView = fieldOfView;

        UniversalAdditionalCameraData data = stageCamera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        // 팔다리와 카드 가장자리의 계단을 없앤다
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        // 어두운 그라데이션에 띠가 생기지 않게 한다
        data.dithering = true;
    }

    private void ApplyLights()
    {
        RenderSettings.fog = false;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ambientSky;
        RenderSettings.ambientEquatorColor = ambientEquator;
        RenderSettings.ambientGroundColor = ambientGround;

        foreach (Light light in FindObjectsByType<Light>())
        {
            if (light.type == LightType.Directional)
            {
                light.color = keyColor;
                light.intensity = keyIntensity;
                light.shadows = LightShadows.Soft;
                light.shadowStrength = 0.45f;
            }
            else
            {
                // 관객 쪽에서 카드를 비추는 조명
                light.color = frontColor;
                light.intensity = frontIntensity;
            }
        }
    }

    // profile은 실행 중에만 쓰는 복사본이라 에셋은 바뀌지 않는다
    private void ApplyVolume()
    {
        foreach (Volume volume in FindObjectsByType<Volume>())
        {
            if (!volume.isGlobal || volume.sharedProfile == null) continue;

            VolumeProfile profile = volume.profile;
            if (profile.TryGet(out Vignette vignette))
            {
                vignette.active = true;
                vignette.intensity.Override(0.3f);
                vignette.smoothness.Override(0.5f);
            }
            if (profile.TryGet(out Bloom bloom))
            {
                bloom.active = true;
                bloom.threshold.Override(1.05f);
                bloom.intensity.Override(0.3f);
                bloom.scatter.Override(0.75f);
            }
        }
    }

    private void BuildBackdrop()
    {
        // Screen Space - Camera 캔버스를 멀리 두면 3D 오브젝트 뒤에 그려지고 후처리도 함께 받는다
        stageCamera.farClipPlane = Mathf.Max(stageCamera.farClipPlane, 100f);
        GameObject canvasObject = new GameObject("Backdrop", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasObject.transform.SetParent(transform, false);
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = stageCamera;
        canvas.planeDistance = 60f;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        RawImage gradient = CreateImage<RawImage>("Gradient", canvasObject.transform);
        gradient.rectTransform.anchorMin = Vector2.zero;
        gradient.rectTransform.anchorMax = Vector2.one;
        gradient.rectTransform.sizeDelta = Vector2.zero;
        gradient.texture = CreateGradientTexture();

        Sprite radial = CreateRadialSprite();
        glowImage = CreateImage<Image>("Glow", canvasObject.transform);
        glowImage.sprite = radial;
        glowImage.color = glowColor;
        glow = glowImage.rectTransform;
        glow.sizeDelta = new Vector2(1900f, 1500f);
        glow.anchorMin = glow.anchorMax = new Vector2(0.6f, 0.55f);

        Image floorImage = CreateImage<Image>("Floor", canvasObject.transform);
        floorImage.sprite = radial;
        floorImage.color = floorColor;
        floor = floorImage.rectTransform;
        floor.sizeDelta = new Vector2(1500f, 230f);
        floor.anchorMin = floor.anchorMax = new Vector2(0.6f, 0.14f);
    }

    private static T CreateImage<T>(string name, Transform parent) where T : Graphic
    {
        GameObject gameObject = new GameObject(name, typeof(RectTransform));
        gameObject.transform.SetParent(parent, false);
        T graphic = gameObject.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    // 위 -> 가운데 -> 아래로 이어지는 세로 그라데이션. 가운데 색은 조금 아래(바닥과 벽이 만나는 높이)에 둔다
    private Texture2D CreateGradientTexture()
    {
        const int height = 256;
        const float middle = 0.36f;
        Texture2D texture = new Texture2D(1, height, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        for (int y = 0; y < height; y++)
        {
            float t = y / (height - 1f);
            Color color = t < middle
                ? Color.Lerp(bottomColor, middleColor, Mathf.SmoothStep(0f, 1f, t / middle))
                : Color.Lerp(middleColor, topColor, Mathf.SmoothStep(0f, 1f, (t - middle) / (1f - middle)));
            color.a = 1f;
            texture.SetPixel(0, y, color);
        }
        texture.Apply();
        return texture;
    }

    // 가운데가 밝고 가장자리로 부드럽게 사라지는 원
    private static Sprite CreateRadialSprite()
    {
        const int size = 128;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
        };
        float half = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float distance = new Vector2(x - half, y - half).magnitude / half;
                float alpha = Mathf.SmoothStep(1f, 0f, distance);
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
            }
        }
        texture.Apply();
        return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
    }

    private void OnSummoned()
    {
        summonManager.OnSummoned -= OnSummoned;

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        bool hasBounds = false;
        foreach (ChildBehavior child in summonManager.Children)
        {
            foreach (Renderer renderer in child.GetComponentsInChildren<Renderer>())
            {
                // 카드는 ChildBehavior가 같은 block에 그림을 넣으므로 색만 더해 둔다
                bool isCard = renderer == child.CardRenderer;
                renderer.GetPropertyBlock(block);
                block.SetColor(BaseColorId, isCard ? cardColor : childColor);
                block.SetFloat(SmoothnessId, isCard ? 0f : childSmoothness);
                renderer.SetPropertyBlock(block);

                if (hasBounds)
                    stageBounds.Encapsulate(renderer.bounds);
                else
                    stageBounds = renderer.bounds;
                hasBounds = true;
            }
        }

        if (hasBounds)
            Frame();
    }

    // Child 무리가 가사 패널 오른쪽 빈 곳의 가운데에 오도록 카메라를 둔다
    private void Frame()
    {
        framed = true;
        framedScreen = new Vector2Int(Screen.width, Screen.height);

        // Child는 +z(관객 쪽)를 향하므로 카메라는 그 반대로 본다
        Vector3 stageForward = summonManager.transform.forward;
        // 카메라의 오른쪽은 -x라서, 관객 기준 오른쪽으로 돌려면 y축으로 음의 방향으로 돌린다
        transform.rotation = Quaternion.AngleAxis(-orbit, Vector3.up) * Quaternion.LookRotation(-stageForward, Vector3.up) * Quaternion.Euler(pitch, 0f, 0f);

        float panel = uiManager != null ? uiManager.PanelScreenFraction : 0f;
        float aspect = stageCamera.aspect;
        float tan = Mathf.Tan(stageCamera.fieldOfView * 0.5f * Mathf.Deg2Rad);

        float byHeight = stageBounds.size.y / (2f * tan * fillHeight);
        float byWidth = stageBounds.size.x / (2f * tan * aspect * (1f - panel) * fillWidth);
        float distance = Mathf.Max(byHeight, byWidth) + stageBounds.extents.z;

        // 카메라를 왼쪽으로 옮기면 무리가 화면 오른쪽으로 간다
        float shift = panel * distance * tan * aspect;
        transform.position = stageBounds.center - transform.forward * distance - transform.right * shift;

        // 빛 번짐은 무리 가운데, 바닥 빛은 발밑에 맞춘다
        if (glow != null)
            glow.anchorMin = glow.anchorMax = stageCamera.WorldToViewportPoint(stageBounds.center);
        if (floor != null)
        {
            Vector3 feet = new Vector3(stageBounds.center.x, stageBounds.min.y, stageBounds.center.z);
            floor.anchorMin = floor.anchorMax = stageCamera.WorldToViewportPoint(feet);
        }
    }
}
