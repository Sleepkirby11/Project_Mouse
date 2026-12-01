using System.Collections;
using UnityEngine;

/// <summary>
/// 튜토리얼 핵심 구간의 우측 경계에 세워지는 픽셀 아트 봉인 장벽입니다.
/// 해당 구간의 마지막 미션이 완료될 때까지 통과를 막고, 완료 시 픽셀 파티클과 함께 해체됩니다.
/// </summary>
public class TutorialBarrier : MonoBehaviour
{
    private const float VisualHeight = 13.5f;
    private const float ColliderHeight = 40f;
    private const float BarrierWidth = 0.85f;

    private static Texture2D sharedPixelTex;
    private static Texture2D sharedDiamondTex;
    private static Material sharedLineMat;
    private static Material sharedSparkMat;
    private static PhysicsMaterial2D sharedZeroFrictionMat;

    private string unlockStepName;
    private float worldX;
    private float fallbackFloorY;
    private float resolvedFloorY;
    private bool floorResolved;
    private bool isUnlocked;

    private BoxCollider2D barrierCollider;
    private LineRenderer outerGlowLine;
    private LineRenderer coreSealLine;
    private ParticleSystem ambientMotesPS;
    private ParticleSystem shatterBurstPS;
    private Coroutine unlockRoutine;

    public string UnlockStepName => unlockStepName;
    public bool IsUnlocked => isUnlocked;

    public static TutorialBarrier Create(Transform parent, string objName, float worldX, float fallbackFloorY, string unlockStepName)
    {
        EnsureSharedAssets();

        GameObject go = new GameObject(objName);
        go.layer = 0; // Default 레이어 (Ground가 아니므로 벽 점프 초기화 악용 방지)
        if (parent != null)
        {
            go.transform.SetParent(parent, false);
        }

        TutorialBarrier barrier = go.AddComponent<TutorialBarrier>();
        barrier.Initialize(worldX, fallbackFloorY, unlockStepName);
        return barrier;
    }

    private void Initialize(float targetWorldX, float defaultFloorY, string requiredStepName)
    {
        worldX = targetWorldX;
        fallbackFloorY = defaultFloorY;
        resolvedFloorY = defaultFloorY;
        unlockStepName = requiredStepName;
        isUnlocked = false;
        floorResolved = false;

        transform.position = new Vector3(worldX, resolvedFloorY, 0f);

        // 1. 물리 충돌 콜라이더 (무마찰 재질로 점프 중 벽 끼임 방지)
        barrierCollider = gameObject.AddComponent<BoxCollider2D>();
        barrierCollider.isTrigger = false;
        barrierCollider.sharedMaterial = sharedZeroFrictionMat;
        barrierCollider.size = new Vector2(BarrierWidth, ColliderHeight);
        barrierCollider.offset = new Vector2(0f, ColliderHeight * 0.5f);

        // 2. 외곽 오라 라인 & 중심 봉인 라인
        outerGlowLine = CreateSealLine("SealOuterGlow", 0.52f, 244);
        coreSealLine = CreateSealLine("SealCoreLine", 0.16f, 245);

        // 3. 상시 떠오르는 봉인 픽셀 입자 & 해체 시 폭발 파티클
        ambientMotesPS = CreateAmbientMotesSystem();
        shatterBurstPS = CreateShatterBurstSystem();

        UpdateVisualGeometry();
        ambientMotesPS.Play(false);
    }

    private void Update()
    {
        if (isUnlocked) return;

        if (!floorResolved)
        {
            TrySnapToGround();
        }

        // 차분한 먹·백묵 톤으로 은은하게 표시 (과한 네온/레이저 광원 지양)
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.2f);
        if (outerGlowLine != null)
        {
            float w = Mathf.Lerp(0.28f, 0.36f, pulse);
            outerGlowLine.startWidth = w;
            outerGlowLine.endWidth = w * 0.6f;
            SetLineVerticalFade(
                outerGlowLine,
                new Color(0.86f, 0.84f, 0.80f, Mathf.Lerp(0.14f, 0.22f, pulse)),
                new Color(0.86f, 0.84f, 0.80f, 0f));
        }

        if (coreSealLine != null)
        {
            float w = Mathf.Lerp(0.10f, 0.13f, pulse);
            coreSealLine.startWidth = w;
            coreSealLine.endWidth = w * 0.5f;
            SetLineVerticalFade(
                coreSealLine,
                new Color(0.95f, 0.93f, 0.88f, Mathf.Lerp(0.55f, 0.72f, pulse)),
                new Color(0.95f, 0.93f, 0.88f, 0f));
        }
    }

    private void TrySnapToGround()
    {
        if (ZoneManager.Instance != null && ZoneManager.Instance.IsInitializingFirstZone)
        {
            return;
        }

        int groundMask = LayerMask.GetMask("Ground");
        RaycastHit2D hit = Physics2D.Raycast(new Vector2(worldX, fallbackFloorY + 14f), Vector2.down, 28f, groundMask);
        if (hit.collider != null)
        {
            resolvedFloorY = hit.point.y;
            floorResolved = true;
            transform.position = new Vector3(worldX, resolvedFloorY, 0f);
            UpdateVisualGeometry();
        }
    }

    private void UpdateVisualGeometry()
    {
        Vector3 bottom = new Vector3(worldX, resolvedFloorY, 0f);
        Vector3 top = new Vector3(worldX, resolvedFloorY + VisualHeight, 0f);

        if (outerGlowLine != null)
        {
            outerGlowLine.positionCount = 2;
            outerGlowLine.SetPosition(0, bottom);
            outerGlowLine.SetPosition(1, top);
        }

        if (coreSealLine != null)
        {
            coreSealLine.positionCount = 2;
            coreSealLine.SetPosition(0, bottom);
            coreSealLine.SetPosition(1, top);
        }

        if (ambientMotesPS != null)
        {
            ambientMotesPS.transform.localPosition = new Vector3(0f, VisualHeight * 0.45f, 0f);
        }

        if (shatterBurstPS != null)
        {
            shatterBurstPS.transform.localPosition = new Vector3(0f, VisualHeight * 0.35f, 0f);
        }
    }

    public void Unlock(bool playEffect)
    {
        if (isUnlocked) return;
        isUnlocked = true;

        if (barrierCollider != null)
        {
            barrierCollider.enabled = false;
        }

        if (ambientMotesPS != null)
        {
            ambientMotesPS.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        if (!playEffect || !gameObject.activeInHierarchy)
        {
            gameObject.SetActive(false);
            return;
        }

        if (unlockRoutine != null)
        {
            StopCoroutine(unlockRoutine);
        }
        unlockRoutine = StartCoroutine(UnlockDissolveRoutine());
    }

    private IEnumerator UnlockDissolveRoutine()
    {
        if (shatterBurstPS != null)
        {
            shatterBurstPS.Play(false);
            shatterBurstPS.Emit(14);
        }

        const float duration = 0.28f;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float inv = 1f - t;

            if (outerGlowLine != null)
            {
                outerGlowLine.startWidth = Mathf.Lerp(0.36f, 0f, t);
                outerGlowLine.endWidth = 0f;
                SetLineVerticalFade(
                    outerGlowLine,
                    new Color(0.92f, 0.90f, 0.86f, 0.25f * inv),
                    new Color(0.92f, 0.90f, 0.86f, 0f));
            }

            if (coreSealLine != null)
            {
                coreSealLine.startWidth = Mathf.Lerp(0.14f, 0f, t);
                coreSealLine.endWidth = 0f;
                SetLineVerticalFade(
                    coreSealLine,
                    new Color(0.96f, 0.94f, 0.90f, 0.75f * inv),
                    new Color(0.96f, 0.94f, 0.90f, 0f));
            }

            yield return null;
        }

        if (outerGlowLine != null) outerGlowLine.enabled = false;
        if (coreSealLine != null) coreSealLine.enabled = false;

        yield return new WaitForSeconds(0.55f);
        gameObject.SetActive(false);
    }

    private LineRenderer CreateSealLine(string childName, float width, int sortingOrder)
    {
        GameObject child = new GameObject(childName);
        child.transform.SetParent(transform, false);

        LineRenderer lr = child.AddComponent<LineRenderer>();
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.startWidth = width;
        lr.endWidth = width * 0.6f;
        lr.numCapVertices = 0;
        lr.sortingOrder = sortingOrder;
        if (sharedLineMat != null)
        {
            lr.sharedMaterial = sharedLineMat;
        }
        return lr;
    }

    private static void SetLineVerticalFade(LineRenderer lr, Color bottomColor, Color topColor)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(bottomColor, 0f),
                new GradientColorKey(Color.Lerp(bottomColor, topColor, 0.5f), 0.65f),
                new GradientColorKey(topColor, 1f)
            },
            new[]
            {
                new GradientAlphaKey(bottomColor.a, 0f),
                new GradientAlphaKey(bottomColor.a * 0.85f, 0.55f),
                new GradientAlphaKey(0f, 1f)
            });
        lr.colorGradient = grad;
    }

    private ParticleSystem CreateAmbientMotesSystem()
    {
        GameObject child = new GameObject("SealMotes");
        child.SetActive(false);
        child.transform.SetParent(transform, false);

        ParticleSystem ps = child.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = true;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.35f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.96f, 0.94f, 0.90f, 0.65f),
            new Color(0.84f, 0.82f, 0.78f, 0.65f));
        main.maxParticles = 18;

        var em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 6f;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.35f, VisualHeight * 0.8f, 0.1f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(-0.15f, 0.15f);
        vel.y = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.4f),
            new Keyframe(0.3f, 1f),
            new Keyframe(1f, 0f)));

        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sortingOrder = 246;
        if (sharedSparkMat != null) pr.sharedMaterial = sharedSparkMat;

        child.SetActive(true);
        return ps;
    }

    private ParticleSystem CreateShatterBurstSystem()
    {
        GameObject child = new GameObject("SealShatterBurst");
        child.SetActive(false);
        child.transform.SetParent(transform, false);

        ParticleSystem ps = child.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.6f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.28f, 0.52f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
        main.gravityModifier = 0.25f;
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(0.98f, 0.96f, 0.92f, 0.9f),
            new Color(0.82f, 0.80f, 0.76f, 0.85f));
        main.maxParticles = 40;

        var em = ps.emission;
        em.enabled = false;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(0.3f, VisualHeight * 0.65f, 0.1f);

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1.1f),
            new Keyframe(1f, 0f)));

        ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.sortingOrder = 515;
        if (sharedSparkMat != null) pr.sharedMaterial = sharedSparkMat;

        child.SetActive(true);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static void EnsureSharedAssets()
    {
        if (sharedZeroFrictionMat == null)
        {
            sharedZeroFrictionMat = new PhysicsMaterial2D("TutorialBarrierZeroFriction")
            {
                friction = 0f,
                bounciness = 0f,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        if (sharedPixelTex == null)
        {
            sharedPixelTex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            sharedPixelTex.SetPixels32(new[]
            {
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255),
                new Color32(255, 255, 255, 255)
            });
            sharedPixelTex.Apply(false, true);
        }

        if (sharedDiamondTex == null)
        {
            const int size = 7;
            sharedDiamondTex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            Color32[] px = new Color32[size * size];
            int c = size / 2;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int dist = Mathf.Abs(x - c) + Mathf.Abs(y - c);
                    byte a = dist <= 1 ? (byte)255 : (dist <= c ? (byte)195 : (byte)0);
                    px[y * size + x] = new Color32(255, 255, 255, a);
                }
            }
            sharedDiamondTex.SetPixels32(px);
            sharedDiamondTex.Apply(false, true);
        }

        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                        ?? Shader.Find("Sprites/Default")
                        ?? Shader.Find("Particles/Standard Unlit");

        if (shader != null)
        {
            if (sharedLineMat == null)
            {
                sharedLineMat = new Material(shader)
                {
                    name = "TutorialBarrier_LineMat",
                    mainTexture = sharedPixelTex,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
            if (sharedSparkMat == null)
            {
                sharedSparkMat = new Material(shader)
                {
                    name = "TutorialBarrier_SparkMat",
                    mainTexture = sharedDiamondTex,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }
        }
    }
}
