using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 적 일반 선 피격 시 360도 전방위로 불규칙하게 잉크를 흩뿌리고,
/// 튄 잉크가 화면에 탁 묻어 잠시 머물다 서서히 사라지는 비회전(0°) 32비트 도트 스플래터 이펙트입니다.
/// 모든 입자는 화면 X/Y 격자에 수직·수평 정렬된 직사각형/도트 블록으로 렌더링됩니다.
/// </summary>
public class EnemyHitParticles : MonoBehaviour
{
    private const float CleanupDelay = 1.28f;
    private const int DefaultEnemySortingOrder = 250;

    private sealed class PoolHost : MonoBehaviour
    {
        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ReturnAllActive();
        }
    }

    private static PoolHost host;
    private static readonly Queue<EnemyHitParticles> pool = new Queue<EnemyHitParticles>();
    private static readonly List<EnemyHitParticles> activeInstances = new List<EnemyHitParticles>();

    private static Texture2D sharedSplatAtlasTex;
    private static Texture2D sharedRectTex;
    private static Texture2D sharedDropletTex;
    private static Texture2D sharedSpeckTex;

    private static Material sharedSplatMat;
    private static Material sharedRectMat;
    private static Material sharedDropletMat;
    private static Material sharedSpeckMat;

    private ParticleSystem blotPS;
    private ParticleSystem rectPS;
    private ParticleSystem dropletPS;
    private ParticleSystem speckPS;

    private Coroutine returnRoutine;
    private bool built;

    public static void Play(
        Transform target,
        PlayerStatus.Stance stance = PlayerStatus.Stance.White,
        SpriteRenderer targetSprite = null)
    {
        if (target == null)
        {
            return;
        }

        Collider2D col = ResolveTargetCollider(target);
        SpriteRenderer sr = targetSprite != null ? targetSprite : ResolveTargetSprite(target);
        Vector3 center = ResolveTargetCenter(target, col, sr);
        float extent = ResolveTargetExtent(col, sr);

        int layerId = sr != null ? sr.sortingLayerID : 0;
        int enemyOrder = sr != null ? sr.sortingOrder : DefaultEnemySortingOrder;

        PlayInternalStatic(center, extent, stance, layerId, enemyOrder);
    }

    public static void PlayAt(
        Vector3 worldCenter,
        float targetRadius = 0.7f,
        PlayerStatus.Stance stance = PlayerStatus.Stance.White,
        int sortingLayerId = 0,
        int baseSortingOrder = 256)
    {
        PlayInternalStatic(worldCenter, targetRadius, stance, sortingLayerId, baseSortingOrder);
    }

    private static void PlayInternalStatic(
        Vector3 worldCenter,
        float targetExtent,
        PlayerStatus.Stance stance,
        int sortingLayerId,
        int baseSortingOrder)
    {
        EnsureHostAndAssets();
        EnemyHitParticles inst = AcquireInstance();
        if (inst == null)
        {
            return;
        }

        inst.PlayInternal(worldCenter, targetExtent, stance, sortingLayerId, baseSortingOrder);
    }

    private static Collider2D ResolveTargetCollider(Transform target)
    {
        Collider2D rootCol = target.GetComponent<Collider2D>();
        if (rootCol != null && rootCol.enabled)
        {
            return rootCol;
        }

        Collider2D[] cols = target.GetComponentsInChildren<Collider2D>(false);
        for (int i = 0; i < cols.Length; i++)
        {
            if (cols[i] != null && cols[i].enabled)
            {
                return cols[i];
            }
        }
        return rootCol;
    }

    private static SpriteRenderer ResolveTargetSprite(Transform target)
    {
        SpriteRenderer[] renderers = target.GetComponentsInChildren<SpriteRenderer>(false);
        SpriteRenderer lowest = null;
        int lowestOrder = int.MaxValue;

        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr == null || !sr.enabled) continue;

            if (lowest == null || sr.sortingOrder < lowestOrder)
            {
                lowest = sr;
                lowestOrder = sr.sortingOrder;
            }
        }
        return lowest;
    }

    private static Vector3 ResolveTargetCenter(Transform target, Collider2D col, SpriteRenderer sr)
    {
        if (col != null && col.enabled)
        {
            return col.bounds.center;
        }
        if (sr != null)
        {
            return sr.bounds.center;
        }
        return target.position;
    }

    private static float ResolveTargetExtent(Collider2D col, SpriteRenderer sr)
    {
        if (col != null && col.enabled)
        {
            Bounds b = col.bounds;
            return Mathf.Max(b.extents.x, b.extents.y);
        }
        if (sr != null)
        {
            Bounds b = sr.bounds;
            return Mathf.Max(b.extents.x, b.extents.y);
        }
        return 0.7f;
    }

    private void PlayInternal(
        Vector3 worldCenter,
        float targetExtent,
        PlayerStatus.Stance stance,
        int sortingLayerId,
        int baseSortingOrder)
    {
        EnsureBuilt();
        StopAllSystems();

        if (returnRoutine != null)
        {
            StopCoroutine(returnRoutine);
            returnRoutine = null;
        }

        transform.position = worldCenter;

        float scale = Mathf.Clamp(targetExtent * 0.92f, 0.95f, 1.65f);
        GetInkPalette(stance, out Color accent, out Color primary, out Color deep);
        ApplyAppearance(scale, accent, primary, deep, sortingLayerId, baseSortingOrder);

        if (!activeInstances.Contains(this))
        {
            activeInstances.Add(this);
        }

        if (blotPS != null)
        {
            blotPS.Play(false);
            blotPS.Emit(4);
        }
        if (rectPS != null)
        {
            rectPS.Play(false);
            rectPS.Emit(16);
        }
        if (dropletPS != null)
        {
            dropletPS.Play(false);
            dropletPS.Emit(14);
        }
        if (speckPS != null)
        {
            speckPS.Play(false);
            speckPS.Emit(18);
        }

        returnRoutine = StartCoroutine(ReturnAfterDelay());
    }

    private void ApplyAppearance(
        float scale,
        Color accent,
        Color primary,
        Color deep,
        int sortingLayerId,
        int baseSortingOrder)
    {
        int orderBase = baseSortingOrder - 4;
        float sizeScale = scale * 1.5f;
        float spreadScale = scale * 1.15f;
        Color deepFade = new Color(deep.r, deep.g, deep.b, 0f);

        if (blotPS != null)
        {
            var main = blotPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f * spreadScale, 5.2f * spreadScale);
            main.startSize = new ParticleSystem.MinMaxCurve(1.45f * sizeScale, 2.25f * sizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(accent, primary);

            var shape = blotPS.shape;
            shape.radius = 0.25f * spreadScale;

            var col = blotPS.colorOverLifetime;
            col.color = BuildStainGradient(accent, primary, deepFade);

            ApplySorting(blotPS, sortingLayerId, orderBase + 1);
        }

        if (rectPS != null)
        {
            var main = rectPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(6.8f * spreadScale, 14.2f * spreadScale);
            main.startSize3D = true;
            main.startSizeX = new ParticleSystem.MinMaxCurve(0.24f * sizeScale, 0.72f * sizeScale);
            main.startSizeY = new ParticleSystem.MinMaxCurve(0.18f * sizeScale, 0.54f * sizeScale);
            main.startSizeZ = 1f;
            main.startColor = new ParticleSystem.MinMaxGradient(accent, primary);

            var shape = rectPS.shape;
            shape.radius = 0.20f * spreadScale;

            var col = rectPS.colorOverLifetime;
            col.color = BuildBurstGradient(accent, primary, deepFade);

            ApplySorting(rectPS, sortingLayerId, orderBase + 3);
        }

        if (dropletPS != null)
        {
            var main = dropletPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f * spreadScale, 9.2f * spreadScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.30f * sizeScale, 0.54f * sizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(primary, deep);

            var shape = dropletPS.shape;
            shape.radius = 0.24f * spreadScale;

            var col = dropletPS.colorOverLifetime;
            col.color = BuildStainGradient(primary, deep, deepFade);

            ApplySorting(dropletPS, sortingLayerId, orderBase + 2);
        }

        if (speckPS != null)
        {
            var main = speckPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(5.2f * spreadScale, 12.5f * spreadScale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f * sizeScale, 0.32f * sizeScale);
            main.startColor = new ParticleSystem.MinMaxGradient(accent, primary);

            var shape = speckPS.shape;
            shape.radius = 0.22f * spreadScale;

            var col = speckPS.colorOverLifetime;
            col.color = BuildStainGradient(accent, primary, deepFade);

            ApplySorting(speckPS, sortingLayerId, orderBase);
        }
    }

    private static void GetInkPalette(
        PlayerStatus.Stance stance,
        out Color accent,
        out Color primary,
        out Color deep)
    {
        switch (stance)
        {
            case PlayerStatus.Stance.Red:
                accent = new Color(1.00f, 0.48f, 0.38f, 1f);
                primary = new Color(0.95f, 0.14f, 0.22f, 1f);
                deep = new Color(0.54f, 0.03f, 0.10f, 1f);
                break;

            case PlayerStatus.Stance.Green:
                accent = new Color(0.62f, 1.00f, 0.72f, 1f);
                primary = new Color(0.14f, 0.86f, 0.42f, 1f);
                deep = new Color(0.04f, 0.44f, 0.20f, 1f);
                break;

            case PlayerStatus.Stance.Blue:
                accent = new Color(0.56f, 0.90f, 1.00f, 1f);
                primary = new Color(0.16f, 0.56f, 1.00f, 1f);
                deep = new Color(0.06f, 0.20f, 0.68f, 1f);
                break;

            case PlayerStatus.Stance.White:
            default:
                accent = Color.white;
                primary = new Color(0.92f, 0.96f, 1.00f, 1f);
                deep = new Color(0.60f, 0.68f, 0.78f, 1f);
                break;
        }
    }

    private IEnumerator ReturnAfterDelay()
    {
        yield return new WaitForSeconds(CleanupDelay);
        returnRoutine = null;
        ForceReturnNow();
    }

    private void ForceReturnNow()
    {
        if (returnRoutine != null)
        {
            StopCoroutine(returnRoutine);
            returnRoutine = null;
        }
        StopAllSystems();
        ReleaseInstance(this);
    }

    private void StopAllSystems()
    {
        if (blotPS != null) blotPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (rectPS != null) rectPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (dropletPS != null) dropletPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (speckPS != null) speckPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void EnsureBuilt()
    {
        if (built) return;

        EnsureHostAndAssets();

        blotPS = CreateBlotSystem();
        rectPS = CreateRectBurstSystem();
        dropletPS = CreateDropletSystem();
        speckPS = CreateSpeckSystem();

        built = true;
    }

    /// <summary>
    /// 회전(0°) 없이 4가지 축 정렬 도트 잉크 얼룩 중 하나가 360도로 튀어 화면에 묻어 서서히 사라지는 레이어.
    /// </summary>
    private ParticleSystem CreateBlotSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitInkBlot", sharedSplatMat, DefaultEnemySortingOrder - 3);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.72f, 1.12f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.6f, 5.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(1.45f, 2.25f);
        main.startRotation = 0f;
        main.gravityModifier = 0.04f;
        main.maxParticles = 8;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.25f;
        shape.radiusThickness = 1f;

        ConfigureRandomSheetTile(ps, 4, 1);

        var limitVel = ps.limitVelocityOverLifetime;
        limitVel.enabled = true;
        limitVel.limit = 0.04f;
        limitVel.dampen = 0.58f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.42f),
            new Keyframe(0.10f, 1.12f),
            new Keyframe(0.60f, 1.04f),
            new Keyframe(1f, 0.90f)));

        return ps;
    }

    /// <summary>
    /// 회전(0°) 없는 직사각형 도트 입자들이 360도 전방위로 불규칙하게 흩뿌려지는 레이어.
    /// </summary>
    private ParticleSystem CreateRectBurstSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitInkRects", sharedRectMat, DefaultEnemySortingOrder - 1);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(6.8f, 14.2f);
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(0.24f, 0.72f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(0.18f, 0.54f);
        main.startSizeZ = 1f;
        main.startRotation = 0f;
        main.gravityModifier = 0.85f;
        main.maxParticles = 28;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.20f;
        shape.radiusThickness = 1f;

        var limitVel = ps.limitVelocityOverLifetime;
        limitVel.enabled = true;
        limitVel.limit = 1.4f;
        limitVel.dampen = 0.28f;

        var noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.45f;
        noise.frequency = 1.8f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1.08f),
            new Keyframe(0.35f, 0.92f),
            new Keyframe(1f, 0.10f)));

        return ps;
    }

    /// <summary>
    /// 회전(0°) 없는 도트 잉크 방울이 화면에 묻어 아주 천천히 아래로 흐르며 사라지는 레이어.
    /// </summary>
    private ParticleSystem CreateDropletSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitInkDroplets", sharedDropletMat, DefaultEnemySortingOrder - 2);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.75f, 1.18f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(3.6f, 9.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.54f);
        main.startRotation = 0f;
        main.gravityModifier = 0.14f;
        main.maxParticles = 24;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.24f;
        shape.radiusThickness = 1f;

        var limitVel = ps.limitVelocityOverLifetime;
        limitVel.enabled = true;
        limitVel.limit = 0.08f;
        limitVel.dampen = 0.50f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.70f),
            new Keyframe(0.12f, 1.05f),
            new Keyframe(0.65f, 0.96f),
            new Keyframe(1f, 0.78f)));

        return ps;
    }

    /// <summary>
    /// 회전(0°) 없는 미세 정사각형 도트가 넓은 반경으로 흩뿌려져 화면에 묻은 채 서서히 사라지는 레이어.
    /// </summary>
    private ParticleSystem CreateSpeckSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitInkSpecks", sharedSpeckMat, DefaultEnemySortingOrder - 4);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.68f, 1.08f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(5.2f, 12.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.32f);
        main.startRotation = 0f;
        main.gravityModifier = 0.05f;
        main.maxParticles = 28;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.22f;
        shape.radiusThickness = 1f;

        var limitVel = ps.limitVelocityOverLifetime;
        limitVel.enabled = true;
        limitVel.limit = 0.04f;
        limitVel.dampen = 0.56f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.90f),
            new Keyframe(0.15f, 1.05f),
            new Keyframe(0.65f, 0.95f),
            new Keyframe(1f, 0.70f)));

        return ps;
    }

    private static void ConfigureRandomSheetTile(ParticleSystem ps, int tilesX, int tilesY)
    {
        var tsa = ps.textureSheetAnimation;
        tsa.enabled = true;
        tsa.mode = ParticleSystemAnimationMode.Grid;
        tsa.numTilesX = tilesX;
        tsa.numTilesY = tilesY;
        tsa.animation = ParticleSystemAnimationType.WholeSheet;
        tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
        tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
        tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        tsa.cycleCount = 1;
    }

    private ParticleSystem CreateBaseSystem(string childName, Material mat, int sortingOrder)
    {
        GameObject child = new GameObject(childName);
        child.SetActive(false);
        child.transform.SetParent(transform, false);

        ParticleSystem ps = child.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1.2f;
        main.stopAction = ParticleSystemStopAction.None;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startRotation = 0f;

        var em = ps.emission;
        em.enabled = false;

        var shape = ps.shape;
        shape.enabled = false;

        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sortingOrder = sortingOrder;
        if (mat != null)
        {
            r.sharedMaterial = mat;
        }

        child.SetActive(true);
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        return ps;
    }

    private static void ApplySorting(ParticleSystem ps, int layerId, int order)
    {
        if (ps == null) return;
        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        if (r == null) return;
        r.sortingLayerID = layerId;
        r.sortingOrder = order;
    }

    private static ParticleSystem.MinMaxGradient BuildStainGradient(Color start, Color mid, Color end)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(start, 0f),
                new GradientColorKey(mid, 0.35f),
                new GradientColorKey(end, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.96f, 0f),
                new GradientAlphaKey(0.94f, 0.52f),
                new GradientAlphaKey(0.55f, 0.80f),
                new GradientAlphaKey(0f, 1f)
            });
        return new ParticleSystem.MinMaxGradient(grad);
    }

    private static ParticleSystem.MinMaxGradient BuildBurstGradient(Color start, Color mid, Color end)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(start, 0f),
                new GradientColorKey(mid, 0.40f),
                new GradientColorKey(end, 1f)
            },
            new[]
            {
                new GradientAlphaKey(1f, 0f),
                new GradientAlphaKey(0.92f, 0.48f),
                new GradientAlphaKey(0f, 1f)
            });
        return new ParticleSystem.MinMaxGradient(grad);
    }

    private static EnemyHitParticles AcquireInstance()
    {
        while (pool.Count > 0)
        {
            EnemyHitParticles pooled = pool.Dequeue();
            if (pooled != null)
            {
                pooled.gameObject.SetActive(true);
                return pooled;
            }
        }

        if (host == null) return null;

        GameObject go = new GameObject("EnemyHitVfxInstance");
        go.transform.SetParent(host.transform, false);
        EnemyHitParticles inst = go.AddComponent<EnemyHitParticles>();
        inst.EnsureBuilt();
        return inst;
    }

    private static void ReleaseInstance(EnemyHitParticles inst)
    {
        if (inst == null) return;

        activeInstances.Remove(inst);
        if (host != null && inst.transform.parent != host.transform)
        {
            inst.transform.SetParent(host.transform, false);
        }

        inst.gameObject.SetActive(false);
        if (!pool.Contains(inst))
        {
            pool.Enqueue(inst);
        }
    }

    private static void ReturnAllActive()
    {
        for (int i = activeInstances.Count - 1; i >= 0; i--)
        {
            EnemyHitParticles inst = activeInstances[i];
            if (inst != null)
            {
                inst.ForceReturnNow();
            }
        }
        activeInstances.Clear();
    }

    private static void EnsureHostAndAssets()
    {
        if (host == null)
        {
            GameObject hostGo = new GameObject("EnemyHitVfxPoolHost");
            DontDestroyOnLoad(hostGo);
            host = hostGo.AddComponent<PoolHost>();
        }

        if (sharedSplatAtlasTex == null) sharedSplatAtlasTex = CreateBlockySplatAtlasTexture();
        if (sharedRectTex == null) sharedRectTex = CreateSolidPixelRectTexture();
        if (sharedDropletTex == null) sharedDropletTex = CreateInkDropletTexture();
        if (sharedSpeckTex == null) sharedSpeckTex = CreateInkSpeckTexture();

        if (sharedSplatMat == null) sharedSplatMat = CreateMat("EnemyHit_InkSplatMat", sharedSplatAtlasTex);
        if (sharedRectMat == null) sharedRectMat = CreateMat("EnemyHit_InkRectMat", sharedRectTex);
        if (sharedDropletMat == null) sharedDropletMat = CreateMat("EnemyHit_InkDropletMat", sharedDropletTex);
        if (sharedSpeckMat == null) sharedSpeckMat = CreateMat("EnemyHit_InkSpeckMat", sharedSpeckTex);
    }

    /// <summary>
    /// 4프레임(48x12, 타일당 12x12) 비회전 축 정렬 저해상도 픽셀 잉크 얼룩 아틀라스.
    /// 회전 없이도 4가지 서로 다른 불규칙 도트 잉크 얼룩이 랜덤으로 찍힙니다.
    /// </summary>
    private static Texture2D CreateBlockySplatAtlasTexture()
    {
        const int tileSize = 12;
        const int tileCount = 4;
        int w = tileSize * tileCount;
        int h = tileSize;
        Texture2D tex = NewPointTexture(w, h, "EnemyHit_InkSplatAtlasTex");
        Color32[] px = new Color32[w * h];

        float[] phaseA = { 0.4f, 1.9f, 3.3f, 4.8f };
        float[] phaseB = { -0.6f, 0.9f, 2.2f, -1.7f };
        Vector2Int[,] satellites =
        {
            { new Vector2Int(10, 9), new Vector2Int(1, 8), new Vector2Int(9, 1) },
            { new Vector2Int(2, 10), new Vector2Int(10, 4), new Vector2Int(3, 1) },
            { new Vector2Int(9, 10), new Vector2Int(1, 3), new Vector2Int(10, 2) },
            { new Vector2Int(1, 9), new Vector2Int(10, 7), new Vector2Int(5, 0) }
        };

        float c = (tileSize - 1) * 0.5f;
        for (int t = 0; t < tileCount; t++)
        {
            int xOff = t * tileSize;
            for (int y = 0; y < tileSize; y++)
            {
                for (int x = 0; x < tileSize; x++)
                {
                    float dx = x - c;
                    float dy = y - c;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);

                    float lobe = 2.9f
                        + Mathf.Sin(ang * 3f + phaseA[t]) * 0.75f
                        + Mathf.Cos(ang * 5f + phaseB[t]) * 0.55f;

                    byte a = r <= lobe ? (byte)255 : (byte)0;
                    if (a == 0)
                    {
                        for (int s = 0; s < 3; s++)
                        {
                            Vector2Int sat = satellites[t, s];
                            if (x == sat.x && y == sat.y)
                            {
                                a = 245;
                                break;
                            }
                        }
                    }

                    px[y * w + (xOff + x)] = new Color32(255, 255, 255, a);
                }
            }
        }

        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 4x4 완전 축 정렬 직사각형 도트 텍스처 (startSize3D와 조합해 가로/세로 직사각형 도트 표현).
    /// </summary>
    private static Texture2D CreateSolidPixelRectTexture()
    {
        const int size = 4;
        Texture2D tex = NewPointTexture(size, size, "EnemyHit_InkRectTex");
        Color32[] px = new Color32[size * size];
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = new Color32(255, 255, 255, 255);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 6x6 비회전 둥근 도트 잉크 방울 텍스처 (모서리 1px만 제거해 레트로 도트감 유지).
    /// </summary>
    private static Texture2D CreateInkDropletTexture()
    {
        const int size = 6;
        Texture2D tex = NewPointTexture(size, size, "EnemyHit_InkDropletTex");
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
        return tex;
    }

    /// <summary>
    /// 4x4 미세 정사각형 도트 텍스처.
    /// </summary>
    private static Texture2D CreateInkSpeckTexture()
    {
        const int size = 4;
        Texture2D tex = NewPointTexture(size, size, "EnemyHit_InkSpeckTex");
        Color32[] px = new Color32[size * size];
        for (int i = 0; i < px.Length; i++)
        {
            px[i] = new Color32(255, 255, 255, 255);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D NewPointTexture(int width, int height, string texName)
    {
        return new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
            name = texName
        };
    }

    private static Material CreateMat(string matName, Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                        ?? Shader.Find("Sprites/Default")
                        ?? Shader.Find("Particles/Standard Unlit");
        if (shader == null) return null;

        return new Material(shader)
        {
            name = matName,
            mainTexture = tex,
            hideFlags = HideFlags.HideAndDontSave
        };
    }
}
