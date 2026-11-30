using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 실제 마우스 포인터 우측을 항상 따라다니며,
/// 좌클릭(일반 잉크 / 스킬 시 특수 잉크) 또는 우클릭(발판 특수 잉크) 홀드 중
/// 잉크 잔량과 클릭 시작 시 소모된 양의 하얀색 축소 애니메이션 + 잉크 색 픽셀 파티클을 표시합니다.
/// </summary>
public class InkCursorGauge : MonoBehaviour
{
    private static InkCursorGauge activeInstance;

    private sealed class DonutBurstState
    {
        public bool active;
        public float startRatio;
        public float targetRatio;
        public float burstRatio;
        public float elapsed;
        public float duration;
        public float emitCarry;

        public void Trigger(float fromRatio, float toRatio)
        {
            float clampedFrom = Mathf.Clamp01(fromRatio);
            float clampedTo = Mathf.Clamp01(toRatio);

            startRatio = active ? Mathf.Max(burstRatio, clampedFrom) : clampedFrom;
            burstRatio = startRatio;
            targetRatio = clampedTo;
            duration = Mathf.Clamp(0.11f + Mathf.Max(0f, startRatio - targetRatio) * 0.28f, 0.12f, 0.24f);
            elapsed = 0f;
            emitCarry = 0f;
            active = startRatio > targetRatio + 0.001f;
        }

        public void Clear()
        {
            active = false;
            emitCarry = 0f;
        }
    }

    [Header("UI 참조")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Image trailFillImage;
    [SerializeField] private Image fillImage;
    [SerializeField] private CanvasGroup canvasGroup;

    [Header("위치 설정 (마우스 포인터 기준)")]
    [Tooltip("마우스 포인터 기준 UI 오프셋 (기본: 정확히 우측)")]
    [SerializeField] private Vector2 cursorOffset = new Vector2(45f, 0f);
    [SerializeField] private float fadeSpeed = 14f;

    [Header("색상 설정")]
    [SerializeField] private Color normalInkFallbackColor = new Color(0f, 0f, 0.9607844f, 1f);
    [SerializeField] private Color specialInkColor = new Color(0.45f, 0.92f, 1f, 1f);
    [SerializeField] private Color lowInkColor = new Color(0.95f, 0.32f, 0.32f, 1f);
    [SerializeField] private Color backgroundColor = new Color(0.08f, 0.08f, 0.1f, 0.65f);

    [Header("클릭 소모 버스트 연출 설정")]
    [SerializeField] private Color burstTrailColor = new Color(0.98f, 0.98f, 1f, 0.96f);
    [SerializeField] private float particlesPerFullCircle = 40f;

    private RectTransform rectTransform;
    private Canvas parentCanvas;
    private RectTransform parentRect;

    private readonly DonutBurstState normalBurst = new DonutBurstState();
    private readonly DonutBurstState specialBurst = new DonutBurstState();
    private readonly PlayerHudStyler.UiPixelParticlePool cursorParticlePool = new PlayerHudStyler.UiPixelParticlePool();

    public static void NotifyClickSpendBurst(bool isSpecial, float fromRatio, float toRatio)
    {
        if (activeInstance != null)
        {
            activeInstance.PlayClickSpendBurst(isSpecial, fromRatio, toRatio);
        }
    }

    private void Awake()
    {
        rectTransform = GetComponent<RectTransform>();

        if (canvasGroup == null)
        {
            canvasGroup = GetComponent<CanvasGroup>();
        }

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        if (backgroundImage != null)
        {
            backgroundImage.color = backgroundColor;
            backgroundImage.raycastTarget = false;
        }

        EnsureTrailFillImage();

        if (fillImage != null)
        {
            ConfigureRadialFillImage(fillImage);
        }

        CacheCanvasReference();
        EnsureParticlePool();
    }

    private void OnEnable()
    {
        activeInstance = this;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        if (activeInstance == this)
        {
            activeInstance = null;
        }
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnDestroy()
    {
        cursorParticlePool.Dispose();
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ResetBursts();
    }

    private void OnTransformParentChanged()
    {
        CacheCanvasReference();
        EnsureParticlePool();
    }

    private void LateUpdate()
    {
        UpdateCursorPosition();
        UpdateGaugeVisual();
    }

    public void PlayClickSpendBurst(bool isSpecial, float fromRatio, float toRatio)
    {
        UpdateCursorPosition();
        EnsureParticlePool();

        if (isSpecial)
        {
            specialBurst.Trigger(fromRatio, toRatio);
        }
        else
        {
            normalBurst.Trigger(fromRatio, toRatio);
        }
    }

    private void ResetBursts()
    {
        normalBurst.Clear();
        specialBurst.Clear();
        cursorParticlePool.Clear();
        if (trailFillImage != null)
        {
            trailFillImage.fillAmount = 0f;
        }
    }

    private void EnsureParticlePool()
    {
        if (parentRect == null)
        {
            CacheCanvasReference();
        }

        if (parentRect != null)
        {
            cursorParticlePool.EnsureContainer(parentRect, "CursorInkParticles", 48);
        }
    }

    private void EnsureTrailFillImage()
    {
        if (trailFillImage == null && fillImage != null)
        {
            Transform parentTf = fillImage.transform.parent;
            Transform existing = parentTf != null ? parentTf.Find("TrailFill") : null;
            if (existing != null)
            {
                trailFillImage = existing.GetComponent<Image>();
            }
            else if (parentTf != null)
            {
                GameObject trailGo = new GameObject("TrailFill", typeof(RectTransform), typeof(Image));
                trailGo.layer = fillImage.gameObject.layer;
                trailGo.transform.SetParent(parentTf, false);
                trailGo.transform.SetSiblingIndex(fillImage.transform.GetSiblingIndex());

                RectTransform trailRt = trailGo.GetComponent<RectTransform>();
                RectTransform fillRt = fillImage.rectTransform;
                trailRt.anchorMin = fillRt.anchorMin;
                trailRt.anchorMax = fillRt.anchorMax;
                trailRt.anchoredPosition = fillRt.anchoredPosition;
                trailRt.sizeDelta = fillRt.sizeDelta;
                trailRt.pivot = fillRt.pivot;

                trailFillImage = trailGo.GetComponent<Image>();
                trailFillImage.sprite = fillImage.sprite;
            }
        }

        if (trailFillImage != null)
        {
            if (fillImage != null)
            {
                if (trailFillImage.sprite == null)
                {
                    trailFillImage.sprite = fillImage.sprite;
                }

                if (trailFillImage.transform.parent == fillImage.transform.parent
                    && trailFillImage.transform.GetSiblingIndex() > fillImage.transform.GetSiblingIndex())
                {
                    trailFillImage.transform.SetSiblingIndex(fillImage.transform.GetSiblingIndex());
                }
            }

            ConfigureRadialFillImage(trailFillImage);
            trailFillImage.color = burstTrailColor;
            trailFillImage.fillAmount = 0f;
        }
    }

    private static void ConfigureRadialFillImage(Image img)
    {
        img.type = Image.Type.Filled;
        img.fillMethod = Image.FillMethod.Radial360;
        img.fillOrigin = (int)Image.Origin360.Top;
        img.fillClockwise = true;
        img.preserveAspect = true;
        img.raycastTarget = false;
    }

    private void CacheCanvasReference()
    {
        parentCanvas = GetComponentInParent<Canvas>();
        parentRect = transform.parent as RectTransform;
        if (parentRect == null && parentCanvas != null)
        {
            parentRect = parentCanvas.transform as RectTransform;
        }
    }

    private void UpdateCursorPosition()
    {
        if (rectTransform == null) return;

        Vector2 screenPos = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : (Vector2)Input.mousePosition;

        if (parentRect == null)
        {
            CacheCanvasReference();
        }

        if (parentRect != null)
        {
            Camera uiCam = (parentCanvas != null && parentCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
                ? parentCanvas.worldCamera
                : null;

            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parentRect, screenPos, uiCam, out Vector2 localPoint))
            {
                rectTransform.anchoredPosition = localPoint + cursorOffset;
            }
        }
        else
        {
            rectTransform.position = screenPos + cursorOffset;
        }
    }

    private void UpdateGaugeVisual()
    {
        Player player = Player.instance;
        PlayerStatus status = player != null ? player.status : null;

        bool blocked = status == null
            || status.HP <= 0
            || (GameManager.instance != null && GameManager.instance.isSetting);

        float dt = Time.unscaledDeltaTime;

        if (blocked)
        {
            if (status == null || status.HP <= 0)
            {
                ResetBursts();
            }
            cursorParticlePool.Tick(dt);

            if (canvasGroup != null)
            {
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, dt * fadeSpeed);
            }
            return;
        }

        float normalRatio = status.maxInk > 0f ? Mathf.Clamp01(status.ink / status.maxInk) : 0f;
        float specialRatio = status.maxSpecialInk > 0f ? Mathf.Clamp01(status.specialInk / status.maxSpecialInk) : 0f;

        Color normalColor = status.ink <= status.minInk ? lowInkColor : normalInkFallbackColor;
        Color specialColor = status.specialInk <= status.minSpecialInk ? lowInkColor : specialInkColor;

        TickBurst(normalBurst, normalRatio, normalColor, dt);
        TickBurst(specialBurst, specialRatio, specialColor, dt);
        cursorParticlePool.Tick(dt);

        bool drawingAttack = player.cursor != null && player.cursor.isMove;
        bool drawingGround = player.groundCursor != null && player.groundCursor.isMove;

        bool useSpecialInk;
        bool useNormalInk;

        // 실제로 그리기 진행 중인 선을 최우선으로 표시 (동시 홀드 전환 시 마지막 클릭 기준 유지)
        if (drawingGround)
        {
            useSpecialInk = true;
            useNormalInk = false;
        }
        else if (drawingAttack)
        {
            useSpecialInk = player.isSkill;
            useNormalInk = !player.isSkill;
        }
        else
        {
            bool pointerOverUI = PlayerInputScript.IsPointerOverInteractiveUI();
            bool leftHeld = !pointerOverUI && (Mouse.current != null ? Mouse.current.leftButton.isPressed : Input.GetMouseButton(0));
            bool rightHeld = !pointerOverUI && (Mouse.current != null ? Mouse.current.rightButton.isPressed : Input.GetMouseButton(1));

            useSpecialInk = rightHeld || (leftHeld && player.isSkill);
            useNormalInk = leftHeld && !player.isSkill && !rightHeld;
        }

        bool shouldShow = useSpecialInk || useNormalInk;

        if (useSpecialInk)
        {
            ApplyFill(specialRatio, specialBurst.active ? specialBurst.burstRatio : 0f, specialColor);
        }
        else if (useNormalInk)
        {
            ApplyFill(normalRatio, normalBurst.active ? normalBurst.burstRatio : 0f, normalColor);
        }

        if (canvasGroup != null)
        {
            float targetAlpha = shouldShow ? 1f : 0f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, dt * fadeSpeed);
        }
    }

    private void TickBurst(DonutBurstState burst, float liveRatio, Color inkColor, float dt)
    {
        if (!burst.active) return;

        burst.elapsed += dt;
        float t = Mathf.Clamp01(burst.elapsed / Mathf.Max(0.01f, burst.duration));
        float inv = 1f - t;
        float eased = 1f - inv * inv * inv;

        float prevBurst = burst.burstRatio;
        float destRatio = Mathf.Min(burst.targetRatio, liveRatio);
        burst.burstRatio = Mathf.Max(liveRatio, Mathf.Lerp(burst.startRatio, destRatio, eased));

        RectTransform particleContainer = cursorParticlePool.Container;
        if (particleContainer != null && rectTransform != null)
        {
            burst.emitCarry += Mathf.Max(0f, prevBurst - burst.burstRatio) * particlesPerFullCircle;
            int emitCount = Mathf.FloorToInt(burst.emitCarry);
            if (emitCount > 0)
            {
                burst.emitCarry -= emitCount;
                Rect r = rectTransform.rect;
                float ringRadius = Mathf.Min(r.width, r.height) * 0.36f;
                Vector2 center = r.center;

                for (int i = 0; i < emitCount; i++)
                {
                    float sampleRatio = Mathf.Lerp(burst.burstRatio, prevBurst, Random.value);
                    float angleRad = Mathf.PI * 0.5f - sampleRatio * Mathf.PI * 2f;
                    Vector2 radialDir = new Vector2(Mathf.Cos(angleRad), Mathf.Sin(angleRad));
                    Vector2 ccwTangent = new Vector2(-radialDir.y, radialDir.x);

                    float radiusJitter = ringRadius + Random.Range(-2f, 2f);
                    Vector3 localInDonut = new Vector3(
                        center.x + radialDir.x * radiusJitter,
                        center.y + radialDir.y * radiusJitter,
                        0f);
                    Vector3 localInContainer = particleContainer.InverseTransformPoint(rectTransform.TransformPoint(localInDonut));

                    Color pColor = Color.Lerp(inkColor, Color.white, Random.Range(0f, 0.25f));
                    pColor.a = 1f;
                    Vector2 vel = radialDir * Random.Range(45f, 115f) + ccwTangent * Random.Range(15f, 55f);

                    cursorParticlePool.Emit(
                        new Vector2(localInContainer.x, localInContainer.y),
                        vel,
                        pColor,
                        Random.Range(3f, 5.5f),
                        Random.Range(0.20f, 0.34f),
                        -300f);
                }
            }
        }

        if (t >= 1f || burst.burstRatio <= liveRatio + 0.001f)
        {
            burst.Clear();
        }
    }

    private void ApplyFill(float ratio, float trailRatio, Color color)
    {
        if (fillImage != null)
        {
            fillImage.fillAmount = Mathf.Clamp01(ratio);
            fillImage.color = color;
        }

        if (trailFillImage != null)
        {
            trailFillImage.fillAmount = Mathf.Clamp01(trailRatio);
            trailFillImage.color = burstTrailColor;
        }
    }
}
