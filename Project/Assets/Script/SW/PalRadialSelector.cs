using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Pal UI의 중앙을 기준으로 마우스의 거리와 방향(각도)을 계산해 스탠스를 선택합니다.
/// 빠른 마우스 이동으로 PointerEnter가 누락되는 문제를 방지하며, Scene 뷰 기즈모로 범위를 표시합니다.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class PalRadialSelector : MonoBehaviour
{
    [Header("거리 판정 (Pal 로컬 좌표 기준)")]
    [Tooltip("이 반지름 안쪽이면 중앙 White(0)로 판정합니다.")]
    [SerializeField, Min(0f)] private float centerRadius = 189f;

    [Tooltip("켜면 maxRadius 바깥에 마우스가 있을 때 선택을 변경하지 않습니다. 끄면 아무리 빠르게 멀리 튕겨도 방향대로 인식합니다.")]
    [SerializeField] private bool useMaxRadius = false;

    [Tooltip("최대 판정 반지름 (useMaxRadius가 꺼져 있어도 기즈모 외곽 가이드 원으로 사용됩니다).")]
    [SerializeField, Min(1f)] private float maxRadius = 500f;

    [Header("각도 판정")]
    [Tooltip("섹터 경계 각도 오프셋(도). 기본 0도 기준: Red(30~150), Blue(150~270), Green(270~30)")]
    [SerializeField, Range(-180f, 180f)] private float angleOffset = 0f;

    [Header("안전 설정")]
    [Tooltip("씬 인스턴스 등에 남아있을 수 있는 하위 EventTrigger를 실행 시 자동 비활성화합니다.")]
    [SerializeField] private bool disableChildEventTriggers = true;

    [Header("기즈모 표시")]
    [SerializeField] private bool alwaysShowGizmos = false;
    [SerializeField, Range(16, 96)] private int gizmoSegments = 48;

    private RectTransform palRect;
    private Canvas rootCanvas;
    private UI ownerUI;
    private int lastSelectedIndex = -1;
    private Vector2 lastLocalMousePos;
    private bool hasValidMousePos;

    private void Awake()
    {
        CacheReferences();
        if (disableChildEventTriggers)
        {
            DisableLegacyEventTriggers();
        }
    }

    private void OnEnable()
    {
        CacheReferences();
        if (disableChildEventTriggers)
        {
            DisableLegacyEventTriggers();
        }
    }

    private void Update()
    {
        EvaluateSelection(forceApply: false);
    }

    /// <summary>
    /// 팔레트가 열릴 때 초기 선택 상태(기본 White=0)를 동기화합니다.
    /// </summary>
    public void ResetSelection(int initialIndex = 0)
    {
        CacheReferences();
        lastSelectedIndex = initialIndex;
        hasValidMousePos = false;
    }

    /// <summary>
    /// 현재 마우스 위치의 Pal 로컬 좌표 기준 거리/각도를 계산해 스탠스를 갱신합니다.
    /// </summary>
    public void EvaluateSelection(bool forceApply = false)
    {
        if (palRect == null) CacheReferences();
        if (palRect == null) return;

        Camera uiCamera = (rootCanvas != null && rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay)
            ? rootCanvas.worldCamera
            : null;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            palRect, Input.mousePosition, uiCamera, out Vector2 localPos))
        {
            return;
        }

        lastLocalMousePos = localPos;
        hasValidMousePos = true;

        float dist = localPos.magnitude;
        int targetIndex;

        if (dist <= centerRadius)
        {
            targetIndex = 0; // White
        }
        else
        {
            if (useMaxRadius && dist > maxRadius)
            {
                return;
            }

            float angle = Mathf.Atan2(localPos.y, localPos.x) * Mathf.Rad2Deg - angleOffset;
            angle = Mathf.Repeat(angle, 360f);

            if (angle >= 30f && angle < 150f)
            {
                targetIndex = 1; // Red (12시)
            }
            else if (angle >= 150f && angle < 270f)
            {
                targetIndex = 2; // Blue (8시)
            }
            else
            {
                targetIndex = 3; // Green (4시)
            }
        }

        if (forceApply || targetIndex != lastSelectedIndex)
        {
            lastSelectedIndex = targetIndex;
            UI targetUI = ownerUI != null ? ownerUI : UI.Instance;
            if (targetUI != null)
            {
                targetUI.ChangeStance(targetIndex);
            }
        }
    }

    private void CacheReferences()
    {
        if (palRect == null) palRect = GetComponent<RectTransform>();
        if (rootCanvas == null) rootCanvas = GetComponentInParent<Canvas>();
        if (ownerUI == null) ownerUI = GetComponentInParent<UI>();
    }

    private void DisableLegacyEventTriggers()
    {
        EventTrigger[] triggers = GetComponentsInChildren<EventTrigger>(true);
        for (int i = 0; i < triggers.Length; i++)
        {
            if (triggers[i] != null && triggers[i].enabled)
            {
                triggers[i].enabled = false;
            }
        }
    }

    private void OnDrawGizmos()
    {
        if (!alwaysShowGizmos) return;
        DrawRadialGizmos();
    }

    private void OnDrawGizmosSelected()
    {
        if (alwaysShowGizmos) return;
        DrawRadialGizmos();
    }

    private void DrawRadialGizmos()
    {
        RectTransform rt = palRect != null ? palRect : GetComponent<RectTransform>();
        if (rt == null) return;

        Matrix4x4 prevMatrix = Gizmos.matrix;
        Color prevColor = Gizmos.color;
        Gizmos.matrix = rt.localToWorldMatrix;

        float inner = Mathf.Max(0f, centerRadius);
        float outer = Mathf.Max(inner + 10f, maxRadius);
        int segs = Mathf.Clamp(gizmoSegments, 16, 96);

        // 1. 중앙 White 판정 원
        Gizmos.color = new Color(1f, 1f, 1f, 0.95f);
        DrawCircle(inner, segs);

        // 2. 외곽 원 (useMaxRadius 활성 시 노란색 실선, 비활성 시 반투명 참조선)
        Gizmos.color = useMaxRadius
            ? new Color(1f, 0.85f, 0.2f, 0.9f)
            : new Color(0.8f, 0.8f, 0.8f, 0.35f);
        DrawCircle(outer, segs);

        // 3. 3개 섹터 경계선 (30°, 150°, 270° + angleOffset)
        Gizmos.color = new Color(1f, 1f, 1f, 0.75f);
        DrawRadialLine(30f + angleOffset, inner, outer);
        DrawRadialLine(150f + angleOffset, inner, outer);
        DrawRadialLine(270f + angleOffset, inner, outer);

        // 4. 각 섹터 중앙 방향 가이드 (Red 90°, Blue 210°, Green 330°)
        float midRadius = Mathf.Lerp(inner, outer, 0.55f);
        Gizmos.color = new Color(1f, 0.32f, 0.38f, 0.9f);
        DrawRadialLine(90f + angleOffset, inner, midRadius);

        Gizmos.color = new Color(0.25f, 0.75f, 1f, 0.9f);
        DrawRadialLine(210f + angleOffset, inner, midRadius);

        Gizmos.color = new Color(0.28f, 0.92f, 0.58f, 0.9f);
        DrawRadialLine(330f + angleOffset, inner, midRadius);

        // 5. Play 모드 중 실시간 마우스 방향 표시
        if (Application.isPlaying && hasValidMousePos)
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(Vector3.zero, new Vector3(lastLocalMousePos.x, lastLocalMousePos.y, 0f));
            Gizmos.DrawWireSphere(new Vector3(lastLocalMousePos.x, lastLocalMousePos.y, 0f), 12f);
        }

        Gizmos.color = prevColor;
        Gizmos.matrix = prevMatrix;
    }

    private void DrawCircle(float radius, int segments)
    {
        if (radius <= 0.001f) return;

        float step = (Mathf.PI * 2f) / segments;
        Vector3 prev = new Vector3(radius, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float rad = step * i;
            Vector3 next = new Vector3(Mathf.Cos(rad) * radius, Mathf.Sin(rad) * radius, 0f);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }

    private void DrawRadialLine(float degrees, float startRadius, float endRadius)
    {
        float rad = degrees * Mathf.Deg2Rad;
        Vector3 dir = new Vector3(Mathf.Cos(rad), Mathf.Sin(rad), 0f);
        Gizmos.DrawLine(dir * startRadius, dir * endRadius);
    }
}
