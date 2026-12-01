using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 적 피격 시 기존 Particle_Hit 프리팹을 대체해
/// 적 크기와 플레이어 스탠스 색상에 맞춰 선명하게 재생되는 픽셀 아트 타격 이펙트입니다.
/// </summary>
public class EnemyHitParticles : MonoBehaviour
{
    private const float CleanupDelay = 0.55f;
    private const int MinOverlaySortingOrder = 520;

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

    private static Texture2D sharedSlashTex;
    private static Texture2D sharedDiamondTex;
    private static Texture2D sharedRingTex;
    private static Texture2D sharedDropletTex;

    private static Material sharedSlashMat;
    private static Material sharedDiamondMat;
    private static Material sharedRingMat;
    private static Material sharedDropletMat;

    private ParticleSystem flashPS;
    private ParticleSystem ringPS;
    private ParticleSystem sparkPS;
    private ParticleSystem dropletPS;

    private Transform followTarget;
    private Collider2D followCollider;
    private SpriteRenderer followSprite;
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
        int baseOrder = sr != null ? Mathf.Max(MinOverlaySortingOrder, sr.sortingOrder + 5) : MinOverlaySortingOrder;

        PlayInternalStatic(center, extent, stance, target, col, sr, layerId, baseOrder);
    }

    public static void PlayAt(
        Vector3 worldCenter,
        float targetRadius = 0.7f,
        PlayerStatus.Stance stance = PlayerStatus.Stance.White,
        int sortingLayerId = 0,
        int baseSortingOrder = 256)
    {
        PlayInternalStatic(worldCenter, targetRadius, stance, null, null, null, sortingLayerId, baseSortingOrder);
    }

    private static void PlayInternalStatic(
        Vector3 worldCenter,
        float targetExtent,
        PlayerStatus.Stance stance,
        Transform target,
        Collider2D targetCollider,
        SpriteRenderer targetSprite,
        int sortingLayerId,
        int baseSortingOrder)
    {
        EnsureHostAndAssets();
        EnemyHitParticles inst = AcquireInstance();
        if (inst == null)
        {
            return;
        }

        inst.PlayInternal(
            worldCenter,
            targetExtent,
            stance,
            target,
            targetCollider,
            targetSprite,
            sortingLayerId,
            baseSortingOrder);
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
        SpriteRenderer best = null;
        int bestOrder = int.MinValue;

        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr == null || !sr.enabled) continue;

            if (best == null || sr.sortingOrder > bestOrder)
            {
                best = sr;
                bestOrder = sr.sortingOrder;
            }
        }
        return best;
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

    private void LateUpdate()
    {
        if (followTarget != null && followTarget.gameObject.activeInHierarchy)
        {
            transform.position = ResolveTargetCenter(followTarget, followCollider, followSprite);
        }
    }

    private void PlayInternal(
        Vector3 worldCenter,
        float targetExtent,
        PlayerStatus.Stance stance,
        Transform target,
        Collider2D targetCollider,
        SpriteRenderer targetSprite,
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

        followTarget = target;
        followCollider = targetCollider;
        followSprite = targetSprite;
        transform.position = worldCenter;

        float scale = Mathf.Clamp(targetExtent * 0.70f, 0.75f, 1.35f);
        GetStancePalette(stance, out Color highlight, out Color core, out Color tail);
        ApplyAppearance(scale, highlight, core, tail, sortingLayerId, baseSortingOrder);

        if (!activeInstances.Contains(this))
        {
            activeInstances.Add(this);
        }

        if (flashPS != null)
        {
            flashPS.Play(false);
            flashPS.Emit(3);
        }
        if (ringPS != null)
        {
            ringPS.Play(false);
            ringPS.Emit(2);
        }
        if (sparkPS != null)
        {
            sparkPS.Play(false);
            sparkPS.Emit(22);
        }
        if (dropletPS != null)
        {
            dropletPS.Play(false);
            dropletPS.Emit(12);
        }

        returnRoutine = StartCoroutine(ReturnAfterDelay());
    }

    private void ApplyAppearance(
        float scale,
        Color highlight,
        Color core,
        Color tail,
        int sortingLayerId,
        int baseSortingOrder)
    {
        int orderBase = Mathf.Max(MinOverlaySortingOrder, baseSortingOrder);

        if (flashPS != null)
        {
            var main = flashPS.main;
            main.startSize = new ParticleSystem.MinMaxCurve(1.35f * scale, 1.85f * scale);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, highlight);

            var col = flashPS.colorOverLifetime;
            col.color = BuildGradient(
                Color.white,
                new Color(highlight.r, highlight.g, highlight.b, 0.96f),
                new Color(core.r, core.g, core.b, 0f));

            ApplySorting(flashPS, sortingLayerId, orderBase + 3);
        }

        if (ringPS != null)
        {
            var main = ringPS.main;
            main.startSize = new ParticleSystem.MinMaxCurve(1.45f * scale, 1.85f * scale);
            main.startColor = new Color(highlight.r, highlight.g, highlight.b, 0.98f);

            var col = ringPS.colorOverLifetime;
            col.color = BuildGradient(
                new Color(Color.white.r, Color.white.g, Color.white.b, 0.98f),
                new Color(core.r, core.g, core.b, 0.85f),
                new Color(tail.r, tail.g, tail.b, 0f));

            ApplySorting(ringPS, sortingLayerId, orderBase + 1);
        }

        if (sparkPS != null)
        {
            var main = sparkPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(4.6f * scale, 9.6f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, core);

            var shape = sparkPS.shape;
            shape.radius = 0.28f * scale;

            var col = sparkPS.colorOverLifetime;
            col.color = BuildGradient(
                Color.white,
                new Color(core.r, core.g, core.b, 0.95f),
                new Color(tail.r, tail.g, tail.b, 0f));

            ApplySorting(sparkPS, sortingLayerId, orderBase + 2);
        }

        if (dropletPS != null)
        {
            var main = dropletPS.main;
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f * scale, 5.4f * scale);
            main.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(highlight.r, highlight.g, highlight.b, 0.98f),
                new Color(core.r, core.g, core.b, 0.98f));

            var shape = dropletPS.shape;
            shape.radius = 0.28f * scale;

            var col = dropletPS.colorOverLifetime;
            col.color = BuildGradient(
                new Color(highlight.r, highlight.g, highlight.b, 0.98f),
                new Color(core.r, core.g, core.b, 0.86f),
                new Color(tail.r, tail.g, tail.b, 0f));

            ApplySorting(dropletPS, sortingLayerId, orderBase);
        }
    }

    private static void GetStancePalette(
        PlayerStatus.Stance stance,
        out Color highlight,
        out Color core,
        out Color tail)
    {
        switch (stance)
        {
            case PlayerStatus.Stance.Red:
                highlight = new Color(1f, 0.90f, 0.82f, 1f);
                core = new Color(1f, 0.28f, 0.24f, 1f);
                tail = new Color(0.72f, 0.06f, 0.14f, 0f);
                break;

            case PlayerStatus.Stance.Green:
                highlight = new Color(0.88f, 1f, 0.90f, 1f);
                core = new Color(0.24f, 0.92f, 0.46f, 1f);
                tail = new Color(0.06f, 0.56f, 0.24f, 0f);
                break;

            case PlayerStatus.Stance.Blue:
                highlight = new Color(0.86f, 0.96f, 1f, 1f);
                core = new Color(0.28f, 0.68f, 1f, 1f);
                tail = new Color(0.08f, 0.28f, 0.82f, 0f);
                break;

            case PlayerStatus.Stance.White:
            default:
                highlight = Color.white;
                core = new Color(0.92f, 0.96f, 1f, 1f);
                tail = new Color(0.68f, 0.76f, 0.88f, 0f);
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
        followTarget = null;
        followCollider = null;
        followSprite = null;
        StopAllSystems();
        ReleaseInstance(this);
    }

    private void StopAllSystems()
    {
        if (flashPS != null) flashPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (ringPS != null) ringPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (sparkPS != null) sparkPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (dropletPS != null) dropletPS.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void EnsureBuilt()
    {
        if (built)
        {
            return;
        }

        EnsureHostAndAssets();

        flashPS = CreateFlashSystem();
        ringPS = CreateRingSystem();
        sparkPS = CreateSparkSystem();
        dropletPS = CreateDropletSystem();

        built = true;
    }

    private ParticleSystem CreateFlashSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitFlash", sharedSlashMat, MinOverlaySortingOrder + 3);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.21f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.35f, 1.85f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI);
        main.maxParticles = 6;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f),
            new Keyframe(0.20f, 1.25f),
            new Keyframe(1f, 0f)));

        return ps;
    }

    private ParticleSystem CreateRingSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitRing", sharedRingMat, MinOverlaySortingOrder + 1);
        var main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.17f, 0.23f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.45f, 1.85f);
        main.maxParticles = 4;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.40f),
            new Keyframe(1f, 1.85f)));

        return ps;
    }

    private ParticleSystem CreateSparkSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitSparks", sharedDiamondMat, MinOverlaySortingOrder + 2);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(4.6f, 9.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.38f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.45f;
        main.maxParticles = 30;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.28f;
        shape.radiusThickness = 1f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f),
            new Keyframe(0.28f, 1.12f),
            new Keyframe(1f, 0f)));

        return ps;
    }

    private ParticleSystem CreateDropletSystem()
    {
        ParticleSystem ps = CreateBaseSystem("EnemyHitDroplets", sharedDropletMat, MinOverlaySortingOrder);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.26f, 0.44f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 5.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.20f, 0.34f);
        main.gravityModifier = 0.85f;
        main.maxParticles = 18;

        var shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.28f;
        shape.radiusThickness = 1f;

        var col = ps.colorOverLifetime;
        col.enabled = true;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.95f),
            new Keyframe(1f, 0.12f)));

        return ps;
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
        main.duration = 0.5f;
        main.stopAction = ParticleSystemStopAction.None;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.simulationSpace = ParticleSystemSimulationSpace.World;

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

    private static ParticleSystem.MinMaxGradient BuildGradient(Color start, Color mid, Color end)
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
                new GradientAlphaKey(start.a, 0f),
                new GradientAlphaKey(mid.a, 0.40f),
                new GradientAlphaKey(end.a, 1f)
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

        if (host == null)
        {
            return null;
        }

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

        if (sharedSlashTex == null) sharedSlashTex = CreateSlashFlashTexture();
        if (sharedDiamondTex == null) sharedDiamondTex = CreateDiamondTexture();
        if (sharedRingTex == null) sharedRingTex = CreateRingTexture();
        if (sharedDropletTex == null) sharedDropletTex = CreateDropletTexture();

        if (sharedSlashMat == null) sharedSlashMat = CreateMat("EnemyHit_SlashMat", sharedSlashTex);
        if (sharedDiamondMat == null) sharedDiamondMat = CreateMat("EnemyHit_DiamondMat", sharedDiamondTex);
        if (sharedRingMat == null) sharedRingMat = CreateMat("EnemyHit_RingMat", sharedRingTex);
        if (sharedDropletMat == null) sharedDropletMat = CreateMat("EnemyHit_DropletMat", sharedDropletTex);
    }

    private static Texture2D CreateSlashFlashTexture()
    {
        const int size = 13;
        Texture2D tex = NewPointTexture(size, "EnemyHit_SlashTex");
        Color32[] px = new Color32[size * size];
        int c = size / 2;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int ax = Mathf.Abs(x - c);
                int ay = Mathf.Abs(y - c);
                bool core = ax + ay <= 2;
                bool mainSlash = Mathf.Abs((x - c) - (y - c)) <= 0 && ax <= 5;
                bool crossRay = (ax == 0 && ay <= c) || (ay == 0 && ax <= 4);
                byte a = (core || mainSlash) ? (byte)255 : (crossRay ? (byte)195 : (byte)0);
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D CreateDiamondTexture()
    {
        const int size = 7;
        Texture2D tex = NewPointTexture(size, "EnemyHit_DiamondTex");
        Color32[] px = new Color32[size * size];
        int c = size / 2;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int dist = Mathf.Abs(x - c) + Mathf.Abs(y - c);
                byte a = dist <= 1 ? (byte)255 : (dist <= c ? (byte)190 : (byte)0);
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D CreateRingTexture()
    {
        const int size = 20;
        Texture2D tex = NewPointTexture(size, "EnemyHit_RingTex");
        Color32[] px = new Color32[size * size];
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = x - c;
                float dy = y - c;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                byte a = (r >= 5.6f && r <= 8.8f) ? (byte)255 : ((r >= 4.8f && r <= 9.5f) ? (byte)135 : (byte)0);
                px[y * size + x] = new Color32(255, 255, 255, a);
            }
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D CreateDropletTexture()
    {
        const int size = 6;
        Texture2D tex = NewPointTexture(size, "EnemyHit_DropletTex");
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

    private static Material CreateMat(string matName, Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default")
                        ?? Shader.Find("Sprites/Default")
                        ?? Shader.Find("Particles/Standard Unlit");
        if (shader == null)
        {
            return null;
        }

        return new Material(shader)
        {
            name = matName,
            mainTexture = tex,
            hideFlags = HideFlags.HideAndDontSave
        };
    }
}
