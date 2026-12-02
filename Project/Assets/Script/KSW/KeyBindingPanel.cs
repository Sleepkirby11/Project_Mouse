using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using TMPro;

/// <summary>
/// 설정창 안의 키 설정(Controls) 패널.
/// 기존 설정창과 동일한 양피지 프레임 / 버튼 스프라이트 / MaruMinya 폰트를 사용한다.
/// 표시/숨김은 CanvasGroup 으로만 처리 (SetActive 충돌 방지).
/// </summary>
public class KeyBindingPanel : MonoBehaviour
{
    private const string PanelName = "KeyBindingPanel";
    private const float RowStartY = 232f;
    private const float RowStep = 52f;

    private static readonly Color InkDark = new Color(0.22f, 0.12f, 0.10f, 1f);
    private static readonly Color InkLabel = new Color(0.24f, 0.13f, 0.11f, 1f);
    private static readonly Color InkSoft = new Color(0.38f, 0.23f, 0.18f, 1f);
    private static readonly Color InkListening = new Color(0.72f, 0.36f, 0.10f, 1f);
    private static readonly Color InkWarning = new Color(0.64f, 0.11f, 0.14f, 1f);
    private static readonly Color BoxIdle = Color.white;
    private static readonly Color BoxListening = new Color(1f, 0.86f, 0.66f, 1f);

    private static KeyBindingPanel s_open;
    private static int s_escHandledFrame = -1;

    private Transform settingPanel;
    private CanvasGroup selfGroup;
    private Button[] keyButtons = new Button[KeyBindingManager.SlotCount];
    private TMP_Text[] keyTexts = new TMP_Text[KeyBindingManager.SlotCount];
    private TMP_Text hintText;
    private bool built;
    private bool isOpen;
    private int listeningSlot = -1;
    private int listeningStartFrame = -1;
    private int warningSlot = -1;
    private float warningUntil;

    public bool IsOpen => isOpen;

    public static bool AnyOpen => s_open != null && s_open.isOpen;

    /// <summary>
    /// 설정 패널 하위에 키 설정 패널을 찾거나 생성.
    /// </summary>
    public static KeyBindingPanel Ensure(Transform settingPanel)
    {
        if (settingPanel == null) return null;

        Transform existing = settingPanel.Find(PanelName);
        GameObject go;
        if (existing == null)
        {
            go = new GameObject(PanelName, typeof(RectTransform), typeof(CanvasGroup));
            go.layer = settingPanel.gameObject.layer;
            go.transform.SetParent(settingPanel, false);
        }
        else
        {
            go = existing.gameObject;
        }

        KeyBindingPanel panel = go.GetComponent<KeyBindingPanel>();
        if (panel == null) panel = go.AddComponent<KeyBindingPanel>();
        panel.settingPanel = settingPanel;
        panel.Build();
        return panel;
    }

    /// <summary>
    /// ESC 입력 처리. 키 설정 패널이 열려 있으면 소비하고 true 반환.
    /// (입력 대기 중이면 대기 취소, 아니면 패널 닫기)
    /// </summary>
    public static bool HandleEscape()
    {
        if (!AnyOpen) return false;
        if (s_escHandledFrame == Time.frameCount) return true;
        s_escHandledFrame = Time.frameCount;

        if (s_open.listeningSlot >= 0) s_open.CancelListening();
        else s_open.Close();
        return true;
    }

    private void Build()
    {
        if (built) return;
        built = true;

        RectTransform rootRt = (RectTransform)transform;
        rootRt.anchorMin = Vector2.zero;
        rootRt.anchorMax = Vector2.one;
        rootRt.pivot = new Vector2(0.5f, 0.5f);
        rootRt.offsetMin = Vector2.zero;
        rootRt.offsetMax = Vector2.zero;
        rootRt.localScale = Vector3.one;
        transform.SetAsLastSibling();

        selfGroup = GetComponent<CanvasGroup>();
        if (selfGroup == null) selfGroup = gameObject.AddComponent<CanvasGroup>();

        TMP_FontAsset font = SettingsUIStyler.GetPixelTmpFont(transform.root);
        Sprite buttonSprite = SettingsUIStyler.GetButtonSprite(settingPanel != null ? settingPanel.Find("Scroll View") : null);
        Sprite insetSprite = DisplaySettingsManager.GetInsetBoxSprite();

        // 양피지 프레임 (설정창과 동일 크기)
        Transform frameTf = transform.Find("Frame");
        GameObject frameGo = frameTf != null ? frameTf.gameObject : new GameObject("Frame", typeof(RectTransform), typeof(Image));
        if (frameTf == null)
        {
            frameGo.layer = gameObject.layer;
            frameGo.transform.SetParent(transform, false);
        }
        RectTransform frameRt = frameGo.GetComponent<RectTransform>();
        frameRt.anchorMin = new Vector2(0.5f, 0.5f);
        frameRt.anchorMax = new Vector2(0.5f, 0.5f);
        frameRt.pivot = new Vector2(0.5f, 0.5f);
        frameRt.anchoredPosition = Vector2.zero;
        frameRt.sizeDelta = new Vector2(684f, 750f);
        Image frameImg = frameGo.GetComponent<Image>();
        Sprite parchment = SettingsUIStyler.GetParchmentFrameSprite();
        if (parchment != null)
        {
            frameImg.sprite = parchment;
            frameImg.type = Image.Type.Sliced;
            frameImg.pixelsPerUnitMultiplier = 1f;
        }
        else
        {
            frameImg.color = new Color(0.94f, 0.89f, 0.82f, 1f);
        }
        Transform frame = frameGo.transform;

        // 타이틀
        SettingsUIStyler.EnsureTmpLabel(frame, "HeaderTitle", "CONTROLS", font, 34f, InkDark,
            new Vector2(0.5f, 0.5f), new Vector2(0f, 316f), new Vector2(360f, 48f), TextAlignmentOptions.Center);
        SettingsUIStyler.EnsureDividerRule(frame, "HeaderRuleTop", 272f);

        // 키 행
        for (int i = 0; i < KeyBindingManager.SlotCount; i++)
        {
            int slot = i;
            RectTransform row = SettingsUIStyler.EnsureRowContainer(
                frame, "KeyRow_" + (KeyBindSlot)i, new Vector2(0f, RowStartY - RowStep * i), new Vector2(480f, 44f));

            SettingsUIStyler.EnsureTmpLabel(row, "Label", KeyBindingManager.SlotLabels[i], font, 24f, InkLabel,
                new Vector2(0.5f, 0.5f), new Vector2(-113f, 0f), new Vector2(240f, 36f), TextAlignmentOptions.MidlineLeft);

            Button keyBtn = SettingsUIStyler.EnsureDisplayButton(row, "KeyBox", new Vector2(151f, 0f), new Vector2(172f, 36f),
                insetSprite != null ? insetSprite : buttonSprite, BoxIdle);
            keyButtons[i] = keyBtn;
            keyTexts[i] = SettingsUIStyler.EnsureTmpButtonLabel(keyBtn.transform, "-", font, 20f);
            keyBtn.onClick.AddListener(() => StartListening(slot));
        }

        SettingsUIStyler.EnsureDividerRule(frame, "ButtonsDivider", -168f);

        hintText = SettingsUIStyler.EnsureTmpLabel(frame, "Hint", "Click a box, then press a key or wheel click", font, 18f, InkSoft,
            new Vector2(0.5f, 0.5f), new Vector2(0f, -194f), new Vector2(500f, 28f), TextAlignmentOptions.Center);

        // 하단 버튼 (Reset / Back)
        CreateBottomButton(frame, "Reset", "Reset", new Vector2(-125f, 94f), buttonSprite, font, OnClickReset);
        CreateBottomButton(frame, "Back", "Back", new Vector2(125f, 94f), buttonSprite, font, Close);

        SetVisible(false);
        RefreshLabels();
    }

    private static void CreateBottomButton(Transform parent, string name, string label, Vector2 pos, Sprite sprite,
        TMP_FontAsset font, UnityEngine.Events.UnityAction onClick)
    {
        Button btn = SettingsUIStyler.EnsureDisplayButton(parent, name, Vector2.zero, new Vector2(224f, 64f), sprite, Color.white);
        RectTransform rt = (RectTransform)btn.transform;
        rt.anchorMin = new Vector2(0.5f, 0f);
        rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = new Vector2(224f, 64f);
        SettingsUIStyler.EnsureTmpButtonLabel(btn.transform, label, font, 26f);
        btn.onClick.AddListener(onClick);
    }

    private void OnEnable()
    {
        KeyBindingManager.OnBindingsChanged -= RefreshLabels;
        KeyBindingManager.OnBindingsChanged += RefreshLabels;
    }

    private void OnDisable()
    {
        KeyBindingManager.OnBindingsChanged -= RefreshLabels;
        // 설정창 자체가 닫히면 키 설정 패널도 숨김 상태로 되돌림
        if (isOpen) Close();
    }

    public void Open()
    {
        Build();
        listeningSlot = -1;
        warningSlot = -1;
        isOpen = true;
        s_open = this;
        transform.SetAsLastSibling();
        SetSettingsFrameVisible(false);
        SetVisible(true);
        RefreshLabels();
    }

    public void Close()
    {
        listeningSlot = -1;
        warningSlot = -1;
        isOpen = false;
        if (s_open == this) s_open = null;
        SetVisible(false);
        SetSettingsFrameVisible(true);
        RefreshLabels();
        SettingsUIStyler.ClearEventSelection();
    }

    private void SetVisible(bool visible)
    {
        if (selfGroup == null) selfGroup = GetComponent<CanvasGroup>();
        if (selfGroup == null) return;
        selfGroup.alpha = visible ? 1f : 0f;
        selfGroup.interactable = visible;
        selfGroup.blocksRaycasts = visible;
    }

    private void SetSettingsFrameVisible(bool visible)
    {
        if (settingPanel == null) return;
        Transform frameTf = settingPanel.Find("Scroll View");
        if (frameTf == null) return;
        CanvasGroup cg = frameTf.GetComponent<CanvasGroup>();
        if (cg == null)
        {
            if (visible) return;
            cg = frameTf.gameObject.AddComponent<CanvasGroup>();
        }
        cg.alpha = visible ? 1f : 0f;
        cg.interactable = visible;
        cg.blocksRaycasts = visible;
    }

    private void StartListening(int slot)
    {
        if (!isOpen) return;
        listeningSlot = slot;
        listeningStartFrame = Time.frameCount;
        warningSlot = -1;
        RefreshLabels();
        SettingsUIStyler.ClearEventSelection();
    }

    private void CancelListening()
    {
        listeningSlot = -1;
        RefreshLabels();
    }

    private void OnClickReset()
    {
        listeningSlot = -1;
        warningSlot = -1;
        KeyBindingManager.ResetToDefaults();
        SettingsUIStyler.ClearEventSelection();
    }

    private void Update()
    {
        if (!isOpen) return;

        if (warningSlot >= 0 && Time.unscaledTime >= warningUntil)
        {
            warningSlot = -1;
            RefreshLabels();
        }

        if (listeningSlot < 0) return;

        Keyboard kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)
        {
            if (s_escHandledFrame != Time.frameCount)
            {
                s_escHandledFrame = Time.frameCount;
                CancelListening();
            }
            return;
        }

        if (Time.frameCount == listeningStartFrame) return;

        if (TryGetCapturedMouseWheelPath(out string mousePath))
        {
            ApplyCapturedPath(mousePath);
            return;
        }

        if (kb == null) return;

        var keys = kb.allKeys;
        for (int i = 0; i < keys.Count; i++)
        {
            KeyControl key = keys[i];
            if (key == null || !key.wasPressedThisFrame) continue;

            ApplyCapturedPath(KeyBindingManager.BuildKeyPath(key));
            return;
        }
    }

    private static bool TryGetCapturedMouseWheelPath(out string path)
    {
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.middleButton != null && mouse.middleButton.wasPressedThisFrame)
            {
                path = KeyBindingManager.MouseMiddlePath;
                return true;
            }

            if (mouse.scroll != null)
            {
                float scrollY = mouse.scroll.ReadValue().y;
                if (scrollY > 0.01f)
                {
                    path = "<Mouse>/scroll/up";
                    return true;
                }
                if (scrollY < -0.01f)
                {
                    path = "<Mouse>/scroll/down";
                    return true;
                }
            }
        }

        path = null;
        return false;
    }

    private void ApplyCapturedPath(string path)
    {
        int slot = listeningSlot;
        listeningSlot = -1;

        if (KeyBindingManager.IsReserved(path))
        {
            warningSlot = slot;
            warningUntil = Time.unscaledTime + 1.2f;
        }
        else
        {
            KeyBindingManager.SetBinding((KeyBindSlot)slot, path);
        }

        RefreshLabels();
        if (AudioManager.instance != null) AudioManager.instance.PlayUIClick();
    }

    private void RefreshLabels()
    {
        for (int i = 0; i < KeyBindingManager.SlotCount; i++)
        {
            TMP_Text t = keyTexts[i];
            Button b = keyButtons[i];
            bool listening = i == listeningSlot;
            bool warning = i == warningSlot;

            if (t != null)
            {
                if (listening)
                {
                    t.text = "Press a key";
                    t.color = InkListening;
                }
                else if (warning)
                {
                    t.text = "Not allowed";
                    t.color = InkWarning;
                }
                else
                {
                    t.text = KeyBindingManager.GetDisplayName((KeyBindSlot)i);
                    t.color = InkDark;
                }
            }

            if (b != null && b.targetGraphic != null)
            {
                b.targetGraphic.color = listening ? BoxListening : BoxIdle;
            }
        }

        if (hintText != null)
        {
            hintText.text = listeningSlot >= 0
                ? "Press a key or wheel click  ( Esc : Cancel )"
                : "Click a box, then press a key or wheel click";
        }
    }
}
