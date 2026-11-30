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

    private const float HealMinDuration = 0.26f;
    private const float HealMaxDuration = 0.58f;
    private const float HealFlashDuration = 0.30f;

    private static readonly Color TrailColor = new Color(0.95f, 0.93f, 0.98f, 0.88f);
    private static readonly Color HealTrailColor = new Color(0.66f, 1f, 0.80f, 0.95f);
    private static readonly Color HealFlashTint = new Color(0.74f, 1f, 0.84f, 1f);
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

    private sealed class UiHealParticlePool
    {
        public enum ShapeKind
        {
            Cross,
            Sparkle,
            Dot
        }

        private struct Particle
        {
            public RectTransform rt;
            public Image img;
            public Color baseColor;
            public Vector2 velocity;
            public float drag;
            public float buoyancy;
            public float swayAmp;
            public float swayFreq;
            public float swayPhase;
            public float spinSpeed;
            public float elapsed;
            public float lifetime;
            public bool active;
        }

        private static Sprite sharedCrossSprite;
        private static Sprite sharedSparkleSprite;
        private static Sprite sharedDotSprite;

        private readonly List<Particle> particles = new List<Particle>();
        private RectTransform container;
        private int cursor;

        public RectTransform Container => container;

        public void EnsureContainer(Transform parent, string containerName, int capacity = 48)
        {
            if (parent == null) return;

            EnsureSprites();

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
                    GameObject pGo = new GameObject($"HealPx_{i}", typeof(RectTransform), typeof(Image));
                    pGo.layer = container.gameObject.layer;
                    pGo.transform.SetParent(container, false);
                    pGo.SetActive(false);

                    RectTransform rt = pGo.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0.5f, 0.5f);
                    rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.pivot = new Vector2(0.5f, 0.5f);

                    Image img = pGo.GetComponent<Image>();
                    img.preserveAspect = true;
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

        public void Emit(
            Vector2 localPos,
            Vector2 velocity,
            Color color,
            float size,
            float lifetime,
            ShapeKind shape,
            float drag,
            float buoyancy,
            float swayAmp,
            float swayFreq,
            float spinSpeed)
        {
            if (container == null || particles.Count == 0) return;

            EnsureSprites();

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
            p.drag = drag;
            p.buoyancy = buoyancy;
            p.swayAmp = swayAmp;
            p.swayFreq = swayFreq;
            p.swayPhase = Random.Range(0f, Mathf.PI * 2f);
            p.spinSpeed = spinSpeed;
            p.elapsed = 0f;
            p.lifetime = Mathf.Max(0.12f, lifetime);
            p.active = true;

            p.rt.anchoredPosition = localPos;
            p.rt.sizeDelta = new Vector2(size, size);
            p.rt.localScale = Vector3.one * 0.4f;
            p.rt.localRotation = Quaternion.identity;
            p.img.sprite = GetSprite(shape);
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

                // 초반에 경쾌하게 튀었다가 감속하며 치유 기운처럼 위로 떠오름
                float damping = Mathf.Exp(-p.drag * dt);
                p.velocity *= damping;
                p.velocity.y += p.buoyancy * dt;

                Vector2 pos = p.rt.anchoredPosition;
                pos += p.velocity * dt;
                if (p.swayAmp > 0f)
                {
                    pos.x += Mathf.Sin(p.elapsed * p.swayFreq + p.swayPhase) * p.swayAmp * dt;
                }
                p.rt.anchoredPosition = pos;

                if (Mathf.Abs(p.spinSpeed) > 0.01f)
                {
                    p.rt.Rotate(0f, 0f, p.spinSpeed * dt);
                }

                float t = p.elapsed / p.lifetime;
                float scale;
                if (t < 0.18f)
                {
                    scale = Mathf.Lerp(0.35f, 1.18f, t / 0.18f);
                }
                else if (t < 0.55f)
                {
                    scale = Mathf.Lerp(1.18f, 1f, (t - 0.18f) / 0.37f);
                }
                else
                {
                    scale = Mathf.Lerp(1f, 0f, (t - 0.55f) / 0.45f);
                }
                p.rt.localScale = new Vector3(scale, scale, 1f);

                Color c = p.baseColor;
                float alphaFade = t < 0.6f ? 1f : Mathf.Lerp(1f, 0f, (t - 0.6f) / 0.4f);
                c.a = p.baseColor.a * alphaFade;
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

        private static Sprite GetSprite(ShapeKind shape)
        {
            switch (shape)
            {
                case ShapeKind.Cross:
                    return sharedCrossSprite;
                case ShapeKind.Sparkle:
                    return sharedSparkleSprite;
                default:
                    return sharedDotSprite;
            }
        }

        private static void EnsureSprites()
        {
            if (sharedCrossSprite == null) sharedCrossSprite = CreateCrossSprite();
            if (sharedSparkleSprite == null) sharedSparkleSprite = CreateSparkleSprite();
            if (sharedDotSprite == null) sharedDotSprite = CreateDotSprite();
        }

        private static Sprite CreateCrossSprite()
        {
            const int size = 7;
            Texture2D tex = NewPointTexture(size, "HudHeal_CrossTex");
            Color32[] px = new Color32[size * size];
            int c = size / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int ax = Mathf.Abs(x - c);
                    int ay = Mathf.Abs(y - c);
                    bool arm = (ax <= 1 && ay <= 2) || (ay <= 1 && ax <= 2);
                    bool tip = (ax == 0 && ay == c) || (ay == 0 && ax == c);
                    byte a = arm ? (byte)255 : (tip ? (byte)215 : (byte)0);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateSparkleSprite()
        {
            const int size = 7;
            Texture2D tex = NewPointTexture(size, "HudHeal_SparkleTex");
            Color32[] px = new Color32[size * size];
            int c = size / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int ax = Mathf.Abs(x - c);
                    int ay = Mathf.Abs(y - c);
                    bool core = ax + ay <= 1;
                    bool ray = (ax == 0 && ay <= c) || (ay == 0 && ax <= c);
                    byte a = core ? (byte)255 : (ray ? (byte)220 : (byte)0);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateDotSprite()
        {
            const int size = 4;
            Texture2D tex = NewPointTexture(size, "HudHeal_DotTex");
            Color32[] px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool corner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                    px[y * size + x] = new Color32(255, 255, 255, corner ? (byte)0 : (byte)255);
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Texture2D NewPointTexture(int size, string texName)
        {
            return new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
                name = texName
            };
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
    private RectTransform hpFillAreaRect;
    private Image hpFillImage;
    private RectTransform hpTrailRect;
    private RectTransform hpHealTrailRect;
    private Image hpHealTrailImage;
    private Color baseHpFillColor = new Color(0.21583721f, 0.7830189f, 0f, 1f);

    private float currentHpRatio = 1f;
    private float displayedHpRatio = 1f;
    private float trailHpRatio = 1f;
    private float trailHoldTimer = 0f;
    private float hitFlashTimer = 0f;

    private bool isHealingAnim = false;
    private float healStartRatio = 1f;
    private float healElapsed = 0f;
    private float healDuration = 0.3f;
    private float healFlashTimer = 0f;
    private float healEmitCarry = 0f;

    private readonly InkSpendBurstBar inkBurstBar = new InkSpendBurstBar();
    private readonly InkSpendBurstBar specialInkBurstBar = new InkSpendBurstBar();
    private readonly UiPixelParticlePool hudInkParticlePool = new UiPixelParticlePool();
    private readonly UiHealParticlePool hudHealParticlePool = new UiHealParticlePool();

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
        hudHealParticlePool.Dispose();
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
            hudHealParticlePool.EnsureContainer(hp.transform.parent, "HudHealParticles", 48);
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
        hudHealParticlePool.Clear();
    }

    public void SetHPImmediate(float ratio)
    {
        float clamped = Mathf.Clamp01(ratio);
        currentHpRatio = clamped;
        displayedHpRatio = clamped;
        trailHpRatio = clamped;
        trailHoldTimer = 0f;
        hitFlashTimer = 0f;
        isHealingAnim = false;
        healElapsed = 0f;
        healFlashTimer = 0f;
        healEmitCarry = 0f;

        if (hpSlider != null)
        {
            hpSlider.value = clamped;
        }
        if (hpFillImage != null)
        {
            hpFillImage.color = baseHpFillColor;
        }
        ApplyTrailAnchor(hpTrailRect, trailHpRatio);
        if (hpHealTrailRect != null)
        {
            ApplyTrailAnchor(hpHealTrailRect, clamped);
            hpHealTrailRect.gameObject.SetActive(false);
        }
        hudHealParticlePool.Clear();
    }

    public void NotifyHPChanged(float ratio)
    {
        float nextRatio = Mathf.Clamp01(ratio);
        if (nextRatio < currentHpRatio - 0.0001f)
        {
            // 피격 시 진행 중이던 힐 애니메이션은 즉시 중단하고 데미지 트레일로 전환
            float visibleBeforeHit = isHealingAnim ? displayedHpRatio : currentHpRatio;
            CancelHealAnimation();

            trailHpRatio = Mathf.Max(trailHpRatio, visibleBeforeHit);
            trailHoldTimer = TrailHoldDuration;
            hitFlashTimer = HitFlashDuration;

            currentHpRatio = nextRatio;
            displayedHpRatio = nextRatio;
            if (hpSlider != null)
            {
                hpSlider.value = nextRatio;
            }
            ApplyTrailAnchor(hpTrailRect, trailHpRatio);
        }
        else if (nextRatio > currentHpRatio + 0.0001f)
        {
            // 체력이 이전보다 증가(힐): 달라진 구간만큼 부드럽게 차오르는 애니메이션 + 힐 파티클 방출
            float prevTargetRatio = currentHpRatio;
            float animStart = isHealingAnim ? displayedHpRatio : prevTargetRatio;
            float addedDelta = nextRatio - prevTargetRatio;
            float totalDelta = nextRatio - animStart;

            healStartRatio = animStart;
            displayedHpRatio = animStart;
            currentHpRatio = nextRatio;
            healElapsed = 0f;
            healDuration = Mathf.Clamp(HealMinDuration + totalDelta * 0.55f, HealMinDuration, HealMaxDuration);
            isHealingAnim = true;
            healFlashTimer = HealFlashDuration;
            healEmitCarry = 0f;

            if (trailHpRatio < nextRatio)
            {
                trailHpRatio = nextRatio;
                ApplyTrailAnchor(hpTrailRect, trailHpRatio);
            }

            if (hpHealTrailRect != null)
            {
                hpHealTrailRect.gameObject.SetActive(true);
                ApplyTrailAnchor(hpHealTrailRect, currentHpRatio);
                if (hpHealTrailImage != null)
                {
                    hpHealTrailImage.color = HealTrailColor;
                }
            }

            if (hpSlider != null)
            {
                hpSlider.value = displayedHpRatio;
            }

            EmitHealBurst(prevTargetRatio, nextRatio, addedDelta);
        }
        else
        {
            currentHpRatio = nextRatio;
            if (!isHealingAnim)
            {
                displayedHpRatio = nextRatio;
                if (hpSlider != null)
                {
                    hpSlider.value = nextRatio;
                }
            }
        }
    }

    private void CancelHealAnimation()
    {
        isHealingAnim = false;
        healElapsed = 0f;
        healFlashTimer = 0f;
        healEmitCarry = 0f;
        if (hpHealTrailRect != null)
        {
            hpHealTrailRect.gameObject.SetActive(false);
        }
    }

    private void EmitHealBurst(float fromRatio, float toRatio, float deltaRatio)
    {
        if (hpSlider == null || hpFillAreaRect == null || hpSlider.transform.parent == null) return;

        hudHealParticlePool.EnsureContainer(hpSlider.transform.parent, "HudHealParticles", 48);
        RectTransform container = hudHealParticlePool.Container;
        if (container == null) return;

        Rect r = hpFillAreaRect.rect;
        int burstCount = Mathf.Clamp(Mathf.RoundToInt(7f + deltaRatio * 34f), 8, 26);

        for (int i = 0; i < burstCount; i++)
        {
            float sampleRatio = Mathf.Lerp(fromRatio, toRatio, Random.value);
            float yOffset = Random.Range(r.yMin - 2f, r.yMax + 2f);
            EmitSingleHealParticle(container, r, sampleRatio, yOffset, isBurst: true, index: i);
        }
    }

    private void EmitHealSweepParticles(float fromRatio, float toRatio)
    {
        if (hpSlider == null || hpFillAreaRect == null || hpSlider.transform.parent == null) return;
        float delta = Mathf.Max(0f, toRatio - fromRatio);
        if (delta <= 0f) return;

        hudHealParticlePool.EnsureContainer(hpSlider.transform.parent, "HudHealParticles", 48);
        RectTransform container = hudHealParticlePool.Container;
        if (container == null) return;

        healEmitCarry += delta * 28f;
        int count = Mathf.FloorToInt(healEmitCarry);
        if (count <= 0) return;

        healEmitCarry -= count;
        Rect r = hpFillAreaRect.rect;
        for (int i = 0; i < count; i++)
        {
            float sampleRatio = Mathf.Lerp(fromRatio, toRatio, Random.value);
            float yOffset = Random.Range(r.yMin, r.yMax);
            EmitSingleHealParticle(container, r, sampleRatio, yOffset, isBurst: false, index: i);
        }
    }

    private void EmitSingleHealParticle(RectTransform container, Rect fillRect, float sampleRatio, float localY, bool isBurst, int index)
    {
        Vector3 localInFill = new Vector3(
            Mathf.Lerp(fillRect.xMin, fillRect.xMax, Mathf.Clamp01(sampleRatio)),
            localY,
            0f);
        Vector3 localInContainer = container.InverseTransformPoint(hpFillAreaRect.TransformPoint(localInFill));

        // 십자가(+) 40%, 반짝이 별 35%, 빛방울 25% 비율로 구성 (버스트 첫 몇 개는 십자가 보장)
        UiHealParticlePool.ShapeKind shape;
        if (isBurst && index < 3)
        {
            shape = UiHealParticlePool.ShapeKind.Cross;
        }
        else
        {
            float roll = Random.value;
            if (roll < 0.42f) shape = UiHealParticlePool.ShapeKind.Cross;
            else if (roll < 0.76f) shape = UiHealParticlePool.ShapeKind.Sparkle;
            else shape = UiHealParticlePool.ShapeKind.Dot;
        }

        Color pColor = PickHealColor(shape);
        float size = shape == UiHealParticlePool.ShapeKind.Cross
            ? Random.Range(10f, 15f)
            : (shape == UiHealParticlePool.ShapeKind.Sparkle ? Random.Range(8f, 13f) : Random.Range(5f, 8f));

        Vector2 velocity = isBurst
            ? new Vector2(Random.Range(-52f, 58f), Random.Range(48f, 128f))
            : new Vector2(Random.Range(-28f, 42f), Random.Range(32f, 88f));

        float lifetime = isBurst ? Random.Range(0.42f, 0.76f) : Random.Range(0.32f, 0.56f);
        float drag = Random.Range(2.2f, 3.6f);
        float buoyancy = Random.Range(28f, 62f);
        float swayAmp = Random.Range(10f, 24f);
        float swayFreq = Random.Range(6f, 11f);
        float spinSpeed = shape == UiHealParticlePool.ShapeKind.Sparkle ? Random.Range(-110f, 110f) : 0f;

        hudHealParticlePool.Emit(
            new Vector2(localInContainer.x, localInContainer.y),
            velocity,
            pColor,
            size,
            lifetime,
            shape,
            drag,
            buoyancy,
            swayAmp,
            swayFreq,
            spinSpeed);
    }

    private static Color PickHealColor(UiHealParticlePool.ShapeKind shape)
    {
        float roll = Random.value;
        if (shape == UiHealParticlePool.ShapeKind.Cross)
        {
            if (roll < 0.45f) return new Color(0.36f, 1f, 0.62f, 1f);      // 에메랄드 민트
            if (roll < 0.80f) return new Color(0.68f, 1f, 0.44f, 1f);      // 밝은 라임 힐
            return new Color(0.92f, 1f, 0.90f, 1f);                         // 연한 힐 화이트
        }
        if (shape == UiHealParticlePool.ShapeKind.Sparkle)
        {
            if (roll < 0.50f) return new Color(0.95f, 1f, 0.82f, 1f);      // 따뜻한 힐 골드-화이트
            return new Color(0.55f, 1f, 0.76f, 1f);                         // 민트 스파클
        }
        return Color.Lerp(new Color(0.42f, 1f, 0.66f, 0.95f), Color.white, Random.Range(0.15f, 0.65f));
    }

    private void Update()
    {
        if (hpSlider == null) return;

        float dt = Time.unscaledDeltaTime;
        float clampedDt = Mathf.Min(dt, 0.05f);

        if (isHealingAnim)
        {
            healElapsed += clampedDt;
            float t = Mathf.Clamp01(healElapsed / Mathf.Max(0.01f, healDuration));
            float inv = 1f - t;
            float eased = 1f - inv * inv * inv;

            float prevDisplayed = displayedHpRatio;
            displayedHpRatio = Mathf.Lerp(healStartRatio, currentHpRatio, eased);
            hpSlider.value = displayedHpRatio;

            if (hpHealTrailImage != null)
            {
                Color c = HealTrailColor;
                c.a = HealTrailColor.a * (0.72f + 0.28f * Mathf.Sin(healElapsed * 24f));
                hpHealTrailImage.color = c;
            }

            EmitHealSweepParticles(prevDisplayed, displayedHpRatio);

            if (t >= 1f)
            {
                displayedHpRatio = currentHpRatio;
                hpSlider.value = currentHpRatio;
                isHealingAnim = false;
                if (hpHealTrailRect != null)
                {
                    hpHealTrailRect.gameObject.SetActive(false);
                }
                if (trailHpRatio < currentHpRatio)
                {
                    trailHpRatio = currentHpRatio;
                    ApplyTrailAnchor(hpTrailRect, trailHpRatio);
                }
            }
        }

        if (hitFlashTimer > 0f && hpFillImage != null)
        {
            hitFlashTimer = Mathf.Max(0f, hitFlashTimer - dt);
            float t = hitFlashTimer / HitFlashDuration;
            hpFillImage.color = Color.Lerp(baseHpFillColor, Color.white, t * 0.55f);
        }
        else if (healFlashTimer > 0f && hpFillImage != null)
        {
            healFlashTimer = Mathf.Max(0f, healFlashTimer - clampedDt);
            float t = healFlashTimer / HealFlashDuration;
            hpFillImage.color = Color.Lerp(baseHpFillColor, HealFlashTint, t * 0.68f);
        }

        if (!isHealingAnim && trailHpRatio > currentHpRatio)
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
        hudHealParticlePool.Tick(clampedDt);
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
                        hpFillAreaRect = faRt;
                        hpFillImage = fillImg;
                        baseHpFillColor = fillImg.color;
                        hpTrailRect = EnsureTrailRect(fillAreaTf, fillTf, fillImg.sprite, "DamageTrail", TrailColor, trailHpRatio, startActive: true);
                        hpHealTrailRect = EnsureTrailRect(fillAreaTf, fillTf, fillImg.sprite, "HealTrail", HealTrailColor, currentHpRatio, startActive: false);
                        if (hpTrailRect != null)
                        {
                            hpTrailRect.SetAsFirstSibling();
                        }
                        if (hpHealTrailRect != null)
                        {
                            // Sibling 순서 보장: DamageTrail(0) -> HealTrail(1) -> Fill(2+)
                            hpHealTrailRect.SetSiblingIndex(1);
                            hpHealTrailImage = hpHealTrailRect.GetComponent<Image>();
                        }
                        if (fillTf.GetSiblingIndex() < 2)
                        {
                            fillTf.SetSiblingIndex(2);
                        }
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
