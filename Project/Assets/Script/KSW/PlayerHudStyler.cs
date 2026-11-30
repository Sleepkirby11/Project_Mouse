using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Styles the Player's top-left HP, Ink, and SpecialInk gauges into clean minimal pixel bars
/// matching the brush icon and Boss HUD, with a delayed damage trail on HP and click-spend burst + pixel particles on Ink bars.
/// </summary>
public class PlayerHudStyler : MonoBehaviour
{
    private const float BarsStartX = 64f;
    private const float BarWidth = 500f;
    private const float HpHeight = 26f;
    private const float ThinBarHeight = 14f;

    private const float TrailHoldDuration = 0.14f;
    private const float TrailDrainSpeed = 0.95f;
    private const float HitFlashDuration = 0.08f;

    private static readonly Color TrailColor = new Color(0.95f, 0.93f, 0.98f, 0.88f);
    private static readonly Color InkBurstTrailColor = new Color(0.98f, 0.98f, 1f, 0.96f);

    public sealed class UiPixelParticlePool
    {
        private struct Particle
        {
            public RectTransform rt;
            public Image img;
            public Color baseColor;
            public Vector2 velocity;
            public float gravity;
            public float elapsed;
            public float lifetime;
            public bool active;
        }

        private readonly List<Particle> particles = new List<Particle>();
        private RectTransform container;
        private int cursor;

        public RectTransform Container => container;

        public void EnsureContainer(Transform parent, string containerName, int capacity = 48)
        {
            if (parent == null) return;

            if (container == null)
            {
                Transform existing = parent.Find(containerName);
                if (existing != null)
                {
                    container = existing as RectTransform;
                }
                else
                {
                    GameObject go = new GameObject(containerName, typeof(RectTransform));
                    go.layer = parent.gameObject.layer;
                    go.transform.SetParent(parent, false);
                    container = go.GetComponent<RectTransform>();
                }
            }
            else if (container.parent != parent)
            {
                container.SetParent(parent, false);
            }

            if (container != null)
            {
                container.anchorMin = Vector2.zero;
                container.anchorMax = Vector2.one;
                container.offsetMin = Vector2.zero;
                container.offsetMax = Vector2.zero;
                container.localScale = Vector3.one;
                container.SetAsLastSibling();
            }

            if (particles.Count == 0 && container != null)
            {
                for (int i = 0; i < capacity; i++)
                {
                    GameObject pGo = new GameObject($"InkPx_{i}", typeof(RectTransform), typeof(Image));
                    pGo.layer = container.gameObject.layer;
                    pGo.transform.SetParent(container, false);
                    pGo.SetActive(false);

                    RectTransform rt = pGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);

                    Image img = pGo.GetComponent<Image>();
                    img.sprite = null;
                    img.raycastTarget = false;

                    particles.Add(new Particle
                    {
                        rt = rt,
                        img = img,
                        active = false
                    });
                }
            }
        }

        public void Emit(Vector2 localPos, Vector2 velocity, Color color, float size, float lifetime, float gravity)
        {
            if (container == null || particles.Count == 0) return;

            int index = cursor;
            for (int i = 0; i < particles.Count; i++)
            {
                int probe = (cursor + i) % particles.Count;
                if (!particles[probe].active)
                {
                    index = probe;
                    break;
                }
            }
            cursor = (index + 1) % particles.Count;

            Particle p = particles[index];
            if (p.rt == null || p.img == null) return;

            p.baseColor = color;
            p.velocity = velocity;
            p.gravity = gravity;
            p.elapsed = 0f;
            p.lifetime = Mathf.Max(0.05f, lifetime);
            p.active = true;

            p.rt.anchoredPosition = localPos;
            p.rt.sizeDelta = new Vector2(size, size);
            p.rt.localScale = Vector3.one;
            p.img.color = color;
            p.rt.gameObject.SetActive(true);

            particles[index] = p;
        }

        public void Tick(float dt)
        {
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                if (!p.active || p.rt == null || p.img == null) continue;

                p.elapsed += dt;
                if (p.elapsed >= p.lifetime)
                {
                    p.active = false;
                    p.rt.gameObject.SetActive(false);
                    particles[i] = p;
                    continue;
                }

                p.velocity.y += p.gravity * dt;
                p.rt.anchoredPosition += p.velocity * dt;

                float t = p.elapsed / p.lifetime;
                float scale = t < 0.55f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f);
                p.rt.localScale = new Vector3(scale, scale, 1f);

                Color c = p.baseColor;
                c.a = p.baseColor.a * (1f - t * t);
                p.img.color = c;

                particles[i] = p;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < particles.Count; i++)
            {
                Particle p = particles[i];
                p.active = false;
                if (p.rt != null)
                {
                    p.rt.gameObject.SetActive(false);
                }
                particles[i] = p;
            }
        }

        public void Dispose()
        {
            particles.Clear();
            if (container != null)
            {
                Destroy(container.gameObject);
                container = null;
            }
        }
    }

    private sealed class InkSpendBurstBar
    {
        public Slider slider;
        public RectTransform fillAreaRect;
        public Image fillImage;
        public RectTransform burstTrailRect;

        private bool active;
        private float startRatio;
        private float targetRatio;
        private float burstRatio;
        private float elapsed;
        private float duration;
        private float emitCarry;

        public void Trigger(float fromRatio, float toRatio)
        {
            if (burstTrailRect == null) return;

            float clampedFrom = Mathf.Clamp01(fromRatio);
            float clampedTo = Mathf.Clamp01(toRatio);

            startRatio = active ? Mathf.Max(burstRatio, clampedFrom) : clampedFrom;
            burstRatio = startRatio;
            targetRatio = clampedTo;
            duration = Mathf.Clamp(0.11f + Mathf.Max(0f, startRatio - targetRatio) * 0.28f, 0.12f, 0.24f);
            elapsed = 0f;
            emitCarry = 0f;
            active = startRatio > targetRatio + 0.001f;

            if (active)
            {
                burstTrailRect.gameObject.SetActive(true);
                ApplyTrailAnchor(burstTrailRect, burstRatio);
            }
            else
            {
                Clear();
            }
        }

        public void Clear()
        {
            active = false;
            emitCarry = 0f;
            if (burstTrailRect != null)
            {
                ApplyTrailAnchor(burstTrailRect, 0f);
                burstTrailRect.gameObject.SetActive(false);
            }
        }

        public void Tick(float dt, UiPixelParticlePool particlePool, RectTransform particleContainer)
        {
            if (!active) return;

            float liveFill = slider != null ? Mathf.Clamp01(slider.value) : targetRatio;
            elapsed += dt;
            float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;

            float prevBurst = burstRatio;
            float destRatio = Mathf.Min(targetRatio, liveFill);
            burstRatio = Mathf.Max(liveFill, Mathf.Lerp(startRatio, destRatio, eased));

            ApplyTrailAnchor(burstTrailRect, burstRatio);

            if (particlePool != null && particleContainer != null && fillAreaRect != null)
            {
                emitCarry += Mathf.Max(0f, prevBurst - burstRatio) * 44f;
                int emitCount = Mathf.FloorToInt(emitCarry);
                if (emitCount > 0)
                {
                    emitCarry -= emitCount;
                    Rect r = fillAreaRect.rect;
                    Color baseColor = fillImage != null ? fillImage.color : Color.cyan;
                    baseColor.a = 1f;

                    for (int i = 0; i < emitCount; i++)
                    {
                        float sampleRatio = Mathf.Lerp(burstRatio, prevBurst, Random.value);
                        Vector3 localInFill = new Vector3(
                            Mathf.Lerp(r.xMin, r.xMax, sampleRatio),
                            Random.Range(r.yMin, r.yMax),
                            0f);
                        Vector3 localInContainer = particleContainer.InverseTransformPoint(fillAreaRect.TransformPoint(localInFill));

                        Color pColor = Color.Lerp(baseColor, Color.white, Random.Range(0f, 0.28f));
                        Vector2 vel = new Vector2(Random.Range(18f, 95f), Random.Range(35f, 130f));
                        particlePool.Emit(
                            new Vector2(localInContainer.x, localInContainer.y),
                            vel,
                            pColor,
                            Random.Range(4f, 7f),
                            Random.Range(0.22f, 0.38f),
                            -420f);
                    }
                }
            }

            if (t >= 1f || burstRatio <= liveFill + 0.001f)
            {
                Clear();
            }
        }
    }

    private Slider hpSlider;
    private Image hpFillImage;
    private RectTransform hpTrailRect;
    private Color baseHpFillColor = new Color(0.21583721f, 0.7830189f, 0f, 1f);

    private float currentHpRatio = 1f;
    private float trailHpRatio = 1f;
    private float trailHoldTimer = 0f;
    private float hitFlashTimer = 0f;

    private readonly InkSpendBurstBar inkBurstBar = new InkSpendBurstBar();
    private readonly InkSpendBurstBar specialInkBurstBar = new InkSpendBurstBar();
    private readonly UiPixelParticlePool hudInkParticlePool = new UiPixelParticlePool();

    public static PlayerHudStyler AttachAndStyle(Slider hpSlider, Slider inkSlider, Slider specialInkSlider, Slider coolTimeSlider)
    {
        if (hpSlider == null) return null;

        PlayerHudStyler styler = hpSlider.GetComponent<PlayerHudStyler>();
        if (styler == null)
        {
            styler = hpSlider.gameObject.AddComponent<PlayerHudStyler>();
        }
        styler.Configure(hpSlider, inkSlider, specialInkSlider, coolTimeSlider);
        return styler;
    }

    private void OnDestroy()
    {
        hudInkParticlePool.Dispose();
    }

    public void Configure(Slider hp, Slider ink, Slider specialInk, Slider coolTime)
    {
        hpSlider = hp;

        StyleBar(hp, BarsStartX, -2f, BarWidth, HpHeight, new Vector2(2f, 2f), new Vector2(-2f, -2f), createHpTrail: true, burstBar: null);
        StyleBar(ink, BarsStartX, -30f, BarWidth, ThinBarHeight, new Vector2(2f, 2f), new Vector2(-2f, -2f), createHpTrail: false, burstBar: inkBurstBar);
        StyleBar(specialInk, BarsStartX, -46f, BarWidth, ThinBarHeight, new Vector2(2f, 2f), new Vector2(-2f, -2f), createHpTrail: false, burstBar: specialInkBurstBar);

        if (hp != null && hp.transform.parent != null)
        {
            hudInkParticlePool.EnsureContainer(hp.transform.parent, "HudInkParticles", 48);
        }

        if (coolTime != null && coolTime.transform.parent != null)
        {
            Transform legacyBacking = coolTime.transform.parent.Find("IconBacking");
            if (legacyBacking != null)
            {
                legacyBacking.gameObject.SetActive(false);
            }
        }
    }

    public void PlayInkSpendBurst(bool isSpecial, float fromRatio, float toRatio)
    {
        if (hpSlider != null && hpSlider.transform.parent != null)
        {
            hudInkParticlePool.EnsureContainer(hpSlider.transform.parent, "HudInkParticles", 48);
        }

        if (isSpecial)
        {
            specialInkBurstBar.Trigger(fromRatio, toRatio);
        }
        else
        {
            inkBurstBar.Trigger(fromRatio, toRatio);
        }
    }

    public void ClearInkBursts()
    {
        inkBurstBar.Clear();
        specialInkBurstBar.Clear();
        hudInkParticlePool.Clear();
    }

    public void SetHPImmediate(float ratio)
    {
        currentHpRatio = Mathf.Clamp01(ratio);
        trailHpRatio = currentHpRatio;
        trailHoldTimer = 0f;
        hitFlashTimer = 0f;
        if (hpFillImage != null)
        {
            hpFillImage.color = baseHpFillColor;
        }
        ApplyTrailAnchor(hpTrailRect, trailHpRatio);
    }

    public void NotifyHPChanged(float ratio)
    {
        float nextRatio = Mathf.Clamp01(ratio);
        if (nextRatio < currentHpRatio - 0.0001f)
        {
            trailHoldTimer = TrailHoldDuration;
            hitFlashTimer = HitFlashDuration;
        }
        else if (nextRatio > trailHpRatio)
        {
            trailHpRatio = nextRatio;
            ApplyTrailAnchor(hpTrailRect, trailHpRatio);
        }
        currentHpRatio = nextRatio;
    }

    private void Update()
    {
        if (hpSlider == null) return;

        float dt = Time.unscaledDeltaTime;

        if (hitFlashTimer > 0f && hpFillImage != null)
        {
            hitFlashTimer = Mathf.Max(0f, hitFlashTimer - dt);
            float t = hitFlashTimer / HitFlashDuration;
            hpFillImage.color = Color.Lerp(baseHpFillColor, Color.white, t * 0.55f);
        }

        if (trailHpRatio > currentHpRatio)
        {
            if (trailHoldTimer > 0f)
            {
                trailHoldTimer -= dt;
            }
            else
            {
                trailHpRatio = Mathf.MoveTowards(trailHpRatio, currentHpRatio, TrailDrainSpeed * dt);
                ApplyTrailAnchor(hpTrailRect, trailHpRatio);
            }
        }

        inkBurstBar.Tick(dt, hudInkParticlePool, hudInkParticlePool.Container);
        specialInkBurstBar.Tick(dt, hudInkParticlePool, hudInkParticlePool.Container);
        hudInkParticlePool.Tick(dt);
    }

    private void StyleBar(
        Slider slider,
        float posX,
        float posY,
        float width,
        float height,
        Vector2 offsetMin,
        Vector2 offsetMax,
        bool createHpTrail,
        InkSpendBurstBar burstBar)
    {
        if (slider == null) return;

        RectTransform sliderRt = slider.GetComponent<RectTransform>();
        if (sliderRt != null)
        {
            sliderRt.anchorMin = new Vector2(0f, 1f);
            sliderRt.anchorMax = new Vector2(0f, 1f);
            sliderRt.pivot = new Vector2(0f, 1f);
            sliderRt.anchoredPosition = new Vector2(posX, posY);
            sliderRt.sizeDelta = new Vector2(width, height);
            sliderRt.localScale = Vector3.one;
        }

        Transform bgTf = slider.transform.Find("Background");
        if (bgTf != null)
        {
            Image bgImg = bgTf.GetComponent<Image>();
            if (bgImg != null)
            {
                bgImg.color = Color.white;
                bgImg.type = Image.Type.Sliced;
                bgImg.pixelsPerUnitMultiplier = 1f;
                bgImg.raycastTarget = false;
            }
        }

        Transform fillAreaTf = slider.transform.Find("Fill Area");
        if (fillAreaTf != null)
        {
            RectTransform faRt = fillAreaTf as RectTransform;
            if (faRt != null)
            {
                faRt.anchorMin = Vector2.zero;
                faRt.anchorMax = Vector2.one;
                faRt.offsetMin = offsetMin;
                faRt.offsetMax = offsetMax;
            }

            Transform fillTf = fillAreaTf.Find("Fill");
            if (fillTf != null)
            {
                RectTransform fillRt = fillTf as RectTransform;
                if (fillRt != null)
                {
                    fillRt.anchorMin = Vector2.zero;
                    fillRt.anchorMax = new Vector2(slider.value, 1f);
                    fillRt.offsetMin = Vector2.zero;
                    fillRt.offsetMax = Vector2.zero;
                }

                Image fillImg = fillTf.GetComponent<Image>();
                if (fillImg != null)
                {
                    fillImg.type = Image.Type.Sliced;
                    fillImg.pixelsPerUnitMultiplier = 1f;
                    fillImg.raycastTarget = false;

                    if (createHpTrail)
                    {
                        hpFillImage = fillImg;
                        baseHpFillColor = fillImg.color;
                        hpTrailRect = EnsureTrailRect(fillAreaTf, fillTf, fillImg.sprite, "DamageTrail", TrailColor, trailHpRatio, startActive: true);
                    }
                    else if (burstBar != null)
                    {
                        burstBar.slider = slider;
                        burstBar.fillAreaRect = faRt;
                        burstBar.fillImage = fillImg;
                        burstBar.burstTrailRect = EnsureTrailRect(fillAreaTf, fillTf, fillImg.sprite, "ClickSpendTrail", InkBurstTrailColor, 0f, startActive: false);
                    }
                }
            }
        }
    }

    private static RectTransform EnsureTrailRect(
        Transform fillAreaTf,
        Transform fillTf,
        Sprite fillSprite,
        string trailName,
        Color trailColor,
        float initialRatio,
        bool startActive)
    {
        Transform trailTf = fillAreaTf.Find(trailName);
        if (trailTf == null)
        {
            GameObject trailGo = new GameObject(trailName, typeof(RectTransform), typeof(Image));
            trailGo.layer = fillAreaTf.gameObject.layer;
            trailGo.transform.SetParent(fillAreaTf, false);
            trailGo.transform.SetAsFirstSibling();
            trailTf = trailGo.transform;
        }
        else if (fillTf != null && trailTf.GetSiblingIndex() > fillTf.GetSiblingIndex())
        {
            trailTf.SetSiblingIndex(fillTf.GetSiblingIndex());
        }

        RectTransform trailRt = trailTf as RectTransform;
        ApplyTrailAnchor(trailRt, initialRatio);

        Image trailImg = trailTf.GetComponent<Image>();
        if (trailImg != null)
        {
            if (fillSprite != null)
            {
                trailImg.sprite = fillSprite;
            }
            trailImg.type = Image.Type.Sliced;
            trailImg.pixelsPerUnitMultiplier = 1f;
            trailImg.color = trailColor;
            trailImg.raycastTarget = false;
        }

        trailTf.gameObject.SetActive(startActive);
        return trailRt;
    }

    private static void ApplyTrailAnchor(RectTransform targetRect, float ratio)
    {
        if (targetRect == null) return;
        targetRect.anchorMin = Vector2.zero;
        targetRect.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        targetRect.offsetMin = Vector2.zero;
        targetRect.offsetMax = Vector2.zero;
    }
}
