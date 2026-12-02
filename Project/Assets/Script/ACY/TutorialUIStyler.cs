using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 기존 Talk 패널의 양피지 프레임(Interface.png)과 픽셀 폰트를 유지하면서,
/// 우상단 설정 버튼(BT_Option)과 겹치지 않는 위치에 텍스트 길이에 맞춰 높이를 자동 조절합니다.
/// </summary>
public class TutorialUIStyler : MonoBehaviour
{
    private const float CardWidth = 460f;
    private const float CardMinHeight = 152f;
    private const float MarginRight = -24f;
    private const float MarginTop = -96f; // 우상단 설정 버튼(-20, 60x60 -> 하단 -80) 아래로 여유 배치

    private const float PadHorizontal = 42f;
    private const float BodyTopInset = 66f;
    private const float BodyBottomInset = 30f;
    private const float SkipButtonWidth = 56f;
    private const float SkipButtonHeight = 22f;

    // SettingsUIStyler / GuidePanel과 동일한 따뜻한 먹색·세피아 팔레트
    private static readonly Color InkTitleColor = new Color(0.22f, 0.12f, 0.10f, 1f);
    private static readonly Color InkBodyColor = new Color(0.24f, 0.14f, 0.11f, 1f);
    private static readonly Color InkSubtleColor = new Color(0.44f, 0.29f, 0.22f, 0.95f);
    private static readonly Color InkCompleteColor = new Color(0.18f, 0.42f, 0.22f, 1f);
    private static readonly Color DividerRuleColor = new Color(0.49f, 0.32f, 0.21f, 0.45f);

    private RectTransform rootRect;
    private Image rootBgImage;
    private Image dividerImage;
    private Image checkBoxImage;
    private Image checkMarkImage;

    private Text titleText;
    private Text statusText;
    private Text bodyText;
    private Button skipButton;
    private UnityEngine.Events.UnityAction currentSkipAction;

    private float settleTimer;
    private bool initialized;

    private const float SettleDuration = 0.16f;

    public static TutorialUIStyler AttachOrGet(GameObject talkPanel, Text existingTalkText)
    {
        if (talkPanel == null) return null;

        TutorialUIStyler styler = talkPanel.GetComponent<TutorialUIStyler>();
        if (styler == null)
        {
            styler = talkPanel.AddComponent<TutorialUIStyler>();
        }
        styler.EnsureHierarchy(existingTalkText);
        return styler;
    }

    public void EnsureHierarchy(Text existingTalkText)
    {
        if (initialized && bodyText != null && titleText != null)
        {
            return;
        }

        rootRect = GetComponent<RectTransform>();
        if (rootRect == null) return;

        float prevScale = rootRect.localScale.x > 0.01f ? rootRect.localScale.x : 1f;

        rootRect.anchorMin = new Vector2(1f, 1f);
        rootRect.anchorMax = new Vector2(1f, 1f);
        rootRect.pivot = new Vector2(1f, 1f);
        rootRect.localScale = Vector3.one;
        rootRect.anchoredPosition = new Vector2(MarginRight, MarginTop);
        rootRect.sizeDelta = new Vector2(CardWidth, CardMinHeight);

        Font pixelFont = existingTalkText != null && existingTalkText.font != null
            ? existingTalkText.font
            : SettingsUIStyler.GetPixelFont(transform.root);

        // 1. 기존 Talk 패널 양피지 프레임 유지 (없을 경우 Chroma_ParchmentFrame / InsetBox 폴백)
        rootBgImage = GetComponent<Image>();
        if (rootBgImage == null)
        {
            rootBgImage = gameObject.AddComponent<Image>();
        }

        if (rootBgImage.sprite == null)
        {
            Sprite parchment = SettingsUIStyler.GetParchmentFrameSprite();
            if (parchment != null)
            {
                rootBgImage.sprite = parchment;
                rootBgImage.type = Image.Type.Sliced;
                rootBgImage.pixelsPerUnitMultiplier = 1f;
            }
            else
            {
                Sprite inset = DisplaySettingsManager.GetInsetBoxSprite();
                if (inset != null)
                {
                    rootBgImage.sprite = inset;
                    rootBgImage.type = Image.Type.Sliced;
                    rootBgImage.pixelsPerUnitMultiplier = 1f;
                }
            }
        }
        else if (prevScale < 0.9f && rootBgImage.type == Image.Type.Sliced)
        {
            rootBgImage.pixelsPerUnitMultiplier = Mathf.Max(0.35f, rootBgImage.pixelsPerUnitMultiplier / prevScale);
        }

        rootBgImage.color = Color.white;
        rootBgImage.raycastTarget = false;

        // 2. 상단 좌측 제목
        titleText = GetOrCreateText("Tut_Title", rootRect, pixelFont, 21, FontStyle.Bold, TextAnchor.MiddleLeft);
        RectTransform titleRt = titleText.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.offsetMin = new Vector2(PadHorizontal, -54f);
        titleRt.offsetMax = new Vector2(-140f, -24f);
        titleText.color = InkTitleColor;

        // 3. 상단 우측 픽셀 체크박스 + 진행 수치
        checkBoxImage = GetOrCreateImage("Tut_CheckBox", rootRect);
        RectTransform boxRt = checkBoxImage.rectTransform;
        boxRt.anchorMin = new Vector2(1f, 1f);
        boxRt.anchorMax = new Vector2(1f, 1f);
        boxRt.pivot = new Vector2(1f, 0.5f);
        boxRt.anchoredPosition = new Vector2(-PadHorizontal, -39f);
        boxRt.sizeDelta = new Vector2(22f, 22f);

        Sprite insetSprite = DisplaySettingsManager.GetInsetBoxSprite();
        if (insetSprite != null)
        {
            checkBoxImage.sprite = insetSprite;
            checkBoxImage.type = Image.Type.Sliced;
            checkBoxImage.pixelsPerUnitMultiplier = 1f;
            checkBoxImage.color = Color.white;
        }
        else
        {
            checkBoxImage.color = new Color(0.92f, 0.85f, 0.74f, 1f);
        }

        checkMarkImage = GetOrCreateImage("Tut_CheckMark", boxRt);
        RectTransform markRt = checkMarkImage.rectTransform;
        markRt.anchorMin = new Vector2(0.5f, 0.5f);
        markRt.anchorMax = new Vector2(0.5f, 0.5f);
        markRt.pivot = new Vector2(0.5f, 0.5f);
        markRt.anchoredPosition = Vector2.zero;
        markRt.sizeDelta = new Vector2(16f, 14f);
        checkMarkImage.sprite = DisplaySettingsManager.GetCheckmarkSprite();
        checkMarkImage.preserveAspect = true;
        checkMarkImage.color = Color.white;
        checkMarkImage.enabled = false;

        statusText = GetOrCreateText("Tut_Status", rootRect, pixelFont, 17, FontStyle.Normal, TextAnchor.MiddleRight);
        RectTransform statusRt = statusText.rectTransform;
        statusRt.anchorMin = new Vector2(1f, 1f);
        statusRt.anchorMax = new Vector2(1f, 1f);
        statusRt.pivot = new Vector2(1f, 0.5f);
        statusRt.anchoredPosition = new Vector2(-(PadHorizontal + 28f), -39f);
        statusRt.sizeDelta = new Vector2(90f, 26f);
        statusText.color = InkSubtleColor;

        // 4. 얇은 세피아 구분선
        dividerImage = GetOrCreateImage("Tut_Divider", rootRect);
        RectTransform divRt = dividerImage.rectTransform;
        divRt.anchorMin = new Vector2(0f, 1f);
        divRt.anchorMax = new Vector2(1f, 1f);
        divRt.pivot = new Vector2(0.5f, 1f);
        divRt.offsetMin = new Vector2(PadHorizontal - 2f, -60f);
        divRt.offsetMax = new Vector2(-(PadHorizontal - 2f), -58f);
        dividerImage.color = DividerRuleColor;

        // 5. 본문 설명 텍스트 (넉넉한 좌우/하단 여백으로 프레임 밖 이탈 원천 방지)
        if (existingTalkText != null)
        {
            bodyText = existingTalkText;
            bodyText.transform.SetParent(rootRect, false);
        }
        else
        {
            bodyText = GetOrCreateText("Tut_Body", rootRect, pixelFont, 18, FontStyle.Normal, TextAnchor.MiddleLeft);
        }

        Outline existingOutline = bodyText.GetComponent<Outline>();
        if (existingOutline != null)
        {
            existingOutline.enabled = false;
        }

        if (pixelFont != null) bodyText.font = pixelFont;
        bodyText.raycastTarget = false;
        bodyText.supportRichText = true;
        bodyText.resizeTextForBestFit = false;
        bodyText.fontSize = 18;
        bodyText.fontStyle = FontStyle.Normal;
        bodyText.lineSpacing = 1.32f;
        bodyText.alignment = TextAnchor.MiddleLeft;
        bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
        bodyText.verticalOverflow = VerticalWrapMode.Overflow;
        bodyText.color = InkBodyColor;

        RectTransform bodyRt = bodyText.rectTransform;
        bodyRt.anchorMin = Vector2.zero;
        bodyRt.anchorMax = Vector2.one;
        bodyRt.pivot = new Vector2(0.5f, 0.5f);
        bodyRt.offsetMin = new Vector2(PadHorizontal, BodyBottomInset);
        bodyRt.offsetMax = new Vector2(-PadHorizontal, -BodyTopInset);
        bodyRt.localScale = Vector3.one;

        // 6. 우측 하단 작은 Skip 버튼 (양피지 내부에 은은하게 배치)
        EnsureSkipButton(rootRect);

        initialized = true;
    }

    public void ShowStep(
        int stepNumber,
        int totalSteps,
        string stepTitle,
        string description,
        float initialProgress,
        string statusLabel,
        bool showSkip = false,
        UnityEngine.Events.UnityAction onSkipClick = null)
    {
        if (!initialized) return;

        gameObject.SetActive(true);
        settleTimer = 0f;
        if (rootRect != null)
        {
            rootRect.localScale = Vector3.one;
            rootRect.anchoredPosition = new Vector2(MarginRight, MarginTop);
        }

        if (titleText != null)
        {
            titleText.text = string.IsNullOrEmpty(stepTitle) ? "안내" : stepTitle;
            titleText.color = InkTitleColor;
        }

        if (checkBoxImage != null)
        {
            checkBoxImage.gameObject.SetActive(true);
        }

        if (checkMarkImage != null)
        {
            checkMarkImage.enabled = false;
        }

        if (statusText != null)
        {
            statusText.gameObject.SetActive(true);
            statusText.color = InkSubtleColor;
            statusText.text = statusLabel ?? string.Empty;
        }

        ConfigureSkipButton(showSkip ? onSkipClick : null);

        if (bodyText != null)
        {
            bodyText.text = description ?? string.Empty;
            AdjustCardHeightForText(bodyText.text);
        }
    }

    public void ShowTip(string tipTitle, string description)
    {
        if (!initialized) return;

        gameObject.SetActive(true);
        settleTimer = 0f;
        if (rootRect != null)
        {
            rootRect.localScale = Vector3.one;
            rootRect.anchoredPosition = new Vector2(MarginRight, MarginTop);
        }

        if (titleText != null)
        {
            titleText.text = string.IsNullOrEmpty(tipTitle) ? "팁" : tipTitle;
            titleText.color = InkTitleColor;
        }

        if (checkBoxImage != null)
        {
            checkBoxImage.gameObject.SetActive(false);
        }

        if (statusText != null)
        {
            statusText.gameObject.SetActive(false);
        }

        ConfigureSkipButton(null);

        if (bodyText != null)
        {
            bodyText.text = description ?? string.Empty;
            AdjustCardHeightForText(bodyText.text);
        }
    }

    public void UpdateProgress(float progress01, string statusLabel)
    {
        if (!initialized) return;

        if (statusText != null && statusLabel != null)
        {
            statusText.text = statusLabel;
        }
    }

    public void ShowCompleted(string completedLabel = "완료")
    {
        if (!initialized) return;

        settleTimer = SettleDuration;

        if (checkMarkImage != null)
        {
            checkMarkImage.enabled = true;
        }

        if (statusText != null)
        {
            statusText.color = InkCompleteColor;
            statusText.text = completedLabel;
        }
    }

    private void Update()
    {
        if (!initialized || rootRect == null) return;

        if (settleTimer > 0f)
        {
            settleTimer = Mathf.Max(0f, settleTimer - Time.unscaledDeltaTime);
            float t = 1f - (settleTimer / SettleDuration);
            float bump = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * 0.016f;
            rootRect.localScale = new Vector3(1f + bump, 1f + bump, 1f);
        }
        else if (rootRect.localScale != Vector3.one)
        {
            rootRect.localScale = Vector3.one;
        }
    }

    private void AdjustCardHeightForText(string description)
    {
        if (rootRect == null || bodyText == null) return;

        float innerWidth = CardWidth - (PadHorizontal * 2f);
        Canvas.ForceUpdateCanvases();

        TextGenerationSettings settings = bodyText.GetGenerationSettings(new Vector2(innerWidth, 0f));
        float ppu = Mathf.Max(0.01f, bodyText.pixelsPerUnit);
        float preferredHeight = bodyText.cachedTextGeneratorForLayout.GetPreferredHeight(description ?? string.Empty, settings) / ppu;

        float targetHeight = Mathf.Max(CardMinHeight, BodyTopInset + BodyBottomInset + preferredHeight + 14f);
        rootRect.sizeDelta = new Vector2(CardWidth, targetHeight);
    }

    private void EnsureSkipButton(RectTransform parent)
    {
        Transform existing = parent.Find("Tut_SkipButton");
        GameObject btnGo;
        if (existing != null)
        {
            btnGo = existing.gameObject;
        }
        else
        {
            btnGo = new GameObject("Tut_SkipButton", typeof(RectTransform), typeof(Image), typeof(Button));
            btnGo.layer = parent.gameObject.layer;
            btnGo.transform.SetParent(parent, false);
        }

        RectTransform rt = btnGo.GetComponent<RectTransform>();
        rt.anchorMin = new Vector2(1f, 0f);
        rt.anchorMax = new Vector2(1f, 0f);
        rt.pivot = new Vector2(1f, 0f);
        rt.anchoredPosition = new Vector2(-36f, 16f);
        rt.sizeDelta = new Vector2(SkipButtonWidth, SkipButtonHeight);

        Image img = btnGo.GetComponent<Image>();
        Sprite insetSprite = DisplaySettingsManager.GetInsetBoxSprite();
        if (insetSprite != null)
        {
            img.sprite = insetSprite;
            img.type = Image.Type.Sliced;
            img.pixelsPerUnitMultiplier = 1f;
            img.color = Color.white;
        }
        else
        {
            img.color = new Color(0.92f, 0.85f, 0.74f, 0.85f);
        }
        img.raycastTarget = true;

        skipButton = btnGo.GetComponent<Button>();
        skipButton.targetGraphic = img;
        skipButton.navigation = new Navigation { mode = Navigation.Mode.None };
        ColorBlock cb = skipButton.colors;
        cb.normalColor = new Color(1f, 1f, 1f, 0.70f);
        cb.highlightedColor = Color.white;
        cb.pressedColor = new Color(0.86f, 0.78f, 0.68f, 1f);
        cb.selectedColor = cb.normalColor;
        cb.disabledColor = new Color(0.85f, 0.85f, 0.85f, 0.5f);
        cb.fadeDuration = 0.08f;
        skipButton.colors = cb;
        SettingsUIStyler.AttachButtonClickSound(skipButton);

        TMP_FontAsset tmpFont = SettingsUIStyler.GetPixelTmpFont(parent.root);
        TMP_Text skipLabel = SettingsUIStyler.EnsureTmpLabel(
            rt,
            "Tut_SkipLabel",
            "Skip",
            tmpFont,
            14f,
            InkSubtleColor,
            new Vector2(0.5f, 0.5f),
            Vector2.zero,
            new Vector2(SkipButtonWidth, SkipButtonHeight),
            TextAlignmentOptions.Center);
        RectTransform labelRt = skipLabel.rectTransform;
        labelRt.anchorMin = Vector2.zero;
        labelRt.anchorMax = Vector2.one;
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;

        btnGo.SetActive(false);
    }

    private void ConfigureSkipButton(UnityEngine.Events.UnityAction onClick)
    {
        bool show = onClick != null;
        if (skipButton == null) return;

        if (currentSkipAction != null)
        {
            skipButton.onClick.RemoveListener(currentSkipAction);
            currentSkipAction = null;
        }
        if (show)
        {
            currentSkipAction = onClick;
            skipButton.onClick.AddListener(onClick);
            skipButton.interactable = true;
        }

        skipButton.gameObject.SetActive(show);
    }

    private static Image GetOrCreateImage(string childName, RectTransform parent)
    {
        Transform existing = parent.Find(childName);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(childName, typeof(RectTransform), typeof(Image));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
        }

        Image img = go.GetComponent<Image>();
        if (img == null) img = go.AddComponent<Image>();
        img.raycastTarget = false;
        return img;
    }

    private static Text GetOrCreateText(
        string childName,
        RectTransform parent,
        Font font,
        int fontSize,
        FontStyle style,
        TextAnchor alignment)
    {
        Transform existing = parent.Find(childName);
        GameObject go;
        if (existing != null)
        {
            go = existing.gameObject;
        }
        else
        {
            go = new GameObject(childName, typeof(RectTransform), typeof(Text));
            go.layer = parent.gameObject.layer;
            go.transform.SetParent(parent, false);
        }

        Text txt = go.GetComponent<Text>();
        if (txt == null) txt = go.AddComponent<Text>();
        if (font != null) txt.font = font;
        txt.fontSize = fontSize;
        txt.fontStyle = style;
        txt.alignment = alignment;
        txt.supportRichText = true;
        txt.raycastTarget = false;

        Outline outline = go.GetComponent<Outline>();
        if (outline != null) outline.enabled = false;

        return txt;
    }
}
