using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 플레이어 W 스킬 적중 시 일반 몬스터 및 보스 모두에게
/// 360도 전방위로 불규칙하게 대형 잉크를 흩뿌리고,
/// 튄 잉크가 화면에 탁 묻어 잠시 머물다 서서히 사라지는 비회전(0°) 32비트 도트 타격 이펙트를 재생합니다.
/// </summary>
public static class SkillHitParticles
{
    private sealed class PoolHost : MonoBehaviour
    {
        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            ReturnAllActive();
        }
    }

    private sealed class EffectInstance : MonoBehaviour
    {
        private ParticleSystem mainPs;
        private ParticleSystem subPs;
        private ParticleSystem ringPs;
        private ParticleSystem accentPs;
        private Coroutine routine;

        private struct OrbTrailItem
        {
            public Transform tf;
            public ParticleSystem ps;
            public Vector3 startPos;
            public Vector3 controlOffset;
        }

        private readonly List<OrbTrailItem> drainOrbs = new List<OrbTrailItem>();

        public void EnsureBuilt()
        {
            if (mainPs != null) return;

            mainPs = CreateChildPs("MainInkBurst");
            subPs = CreateChildPs("SubInkRects");
            ringPs = CreateChildPs("InkSplashRing");
            accentPs = CreateChildPs("AccentInkDrops");
        }

        public void PlayRedPowerHit(Vector3 targetCenter, float targetRadius, int sortingLayerId, int enemySortingOrder)
        {
            EnsureBuilt();
            StopRunning();

            float scale = Mathf.Clamp(targetRadius * 1.10f, 1.15f, 1.90f);
            float sizeScale = scale * 1.5f;
            float spreadScale = scale * 1.15f;
            transform.position = targetCenter;
            int orderBase = enemySortingOrder - 4;

            // 1. 비회전(0°) 4종 축 정렬 대형 진홍·주홍 잉크 얼룩
            ConfigureInkBurstPs(
                mainPs,
                inkSplatMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 3,
                minLife: 0.85f, maxLife: 1.30f,
                minSpeed: 2.2f * spreadScale, maxSpeed: 6.8f * spreadScale,
                minSize: 1.95f * sizeScale, maxSize: 3.10f * sizeScale,
                radius: 0.30f * spreadScale,
                gravity: 0.04f,
                upwardVel: 0f,
                noiseStr: 0.15f,
                dampen: 0.56f,
                limitSpeed: 0.04f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: true,
                colorA: new Color(1.00f, 0.46f, 0.30f, 1f),
                colorB: new Color(0.95f, 0.12f, 0.18f, 1f),
                endColor: new Color(0.50f, 0.02f, 0.08f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.42f),
                    new Keyframe(0.10f, 1.15f),
                    new Keyframe(0.62f, 1.05f),
                    new Keyframe(1f, 0.90f)
                )
            );

            // 2. 회전(0°) 없는 진홍 직사각형 도트 파편 대량 비산
            ConfigureInkBurstPs(
                subPs,
                inkRectMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 2,
                minLife: 0.26f, maxLife: 0.48f,
                minSpeed: 8.5f * spreadScale, maxSpeed: 18.0f * spreadScale,
                minSize: 0.32f * sizeScale, maxSize: 0.86f * sizeScale,
                radius: 0.24f * spreadScale,
                gravity: 0.85f,
                upwardVel: 0.25f,
                noiseStr: 0.50f,
                dampen: 0.28f,
                limitSpeed: 1.6f,
                useRect3D: true,
                sheetTilesX: 1,
                stainFade: false,
                colorA: new Color(1.00f, 0.52f, 0.32f, 1f),
                colorB: new Color(0.94f, 0.10f, 0.18f, 1f),
                endColor: new Color(0.45f, 0.02f, 0.08f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 1.1f),
                    new Keyframe(0.35f, 0.95f),
                    new Keyframe(1f, 0.08f)
                )
            );

            // 3. 비회전(0°) 4종 축 정렬 대형 진홍 잉크 파편 링
            ConfigureInkBurstPs(
                ringPs,
                inkSplashRingMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase,
                minLife: 0.26f, maxLife: 0.38f,
                minSpeed: 0f, maxSpeed: 0f,
                minSize: 2.35f * sizeScale, maxSize: 3.15f * sizeScale,
                radius: 0.02f,
                gravity: 0f,
                upwardVel: 0f,
                noiseStr: 0f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: false,
                colorA: new Color(1.00f, 0.44f, 0.28f, 0.98f),
                colorB: new Color(0.90f, 0.10f, 0.16f, 0.95f),
                endColor: new Color(0.48f, 0.02f, 0.08f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.38f),
                    new Keyframe(1f, 2.15f)
                )
            );

            // 4. 비회전(0°) 굵은 검붉은 도트 잉크 방울 (화면에 묻어 서서히 사라짐)
            ConfigureInkBurstPs(
                accentPs,
                inkDropletMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 1,
                minLife: 0.80f, maxLife: 1.25f,
                minSpeed: 4.8f * spreadScale, maxSpeed: 12.2f * spreadScale,
                minSize: 0.36f * sizeScale, maxSize: 0.64f * sizeScale,
                radius: 0.30f * spreadScale,
                gravity: 0.14f,
                upwardVel: 0f,
                noiseStr: 0.20f,
                dampen: 0.52f,
                limitSpeed: 0.07f,
                useRect3D: false,
                sheetTilesX: 1,
                stainFade: true,
                colorA: new Color(0.98f, 0.20f, 0.22f, 1f),
                colorB: new Color(0.68f, 0.05f, 0.12f, 1f),
                endColor: new Color(0.38f, 0.02f, 0.06f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.72f),
                    new Keyframe(0.12f, 1.08f),
                    new Keyframe(0.65f, 0.96f),
                    new Keyframe(1f, 0.80f)
                )
            );

            mainPs.Play(false);
            mainPs.Emit(6);
            subPs.Play(false);
            subPs.Emit(30);
            ringPs.Play(false);
            ringPs.Emit(2);
            accentPs.Play(false);
            accentPs.Emit(24);

            routine = StartCoroutine(ReturnAfterDelay(1.40f));
        }

        public void PlayGreenHealHit(Vector3 targetCenter, float targetRadius, Transform playerTransform, int sortingLayerId, int enemySortingOrder)
        {
            EnsureBuilt();
            StopRunning();

            float scale = Mathf.Clamp(targetRadius * 1.05f, 1.10f, 1.80f);
            float sizeScale = scale * 1.5f;
            float spreadScale = scale * 1.15f;
            transform.position = targetCenter;
            int orderBase = enemySortingOrder - 4;

            // 1. 비회전(0°) 4종 축 정렬 에메랄드·민트 잉크 얼룩
            ConfigureInkBurstPs(
                mainPs,
                inkSplatMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 2,
                minLife: 0.80f, maxLife: 1.22f,
                minSpeed: 2.0f * spreadScale, maxSpeed: 6.4f * spreadScale,
                minSize: 1.75f * sizeScale, maxSize: 2.75f * sizeScale,
                radius: 0.30f * spreadScale,
                gravity: 0.04f,
                upwardVel: 0f,
                noiseStr: 0.25f,
                dampen: 0.56f,
                limitSpeed: 0.04f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: true,
                colorA: new Color(0.66f, 1.00f, 0.74f, 1f),
                colorB: new Color(0.14f, 0.90f, 0.44f, 1f),
                endColor: new Color(0.04f, 0.44f, 0.18f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.45f),
                    new Keyframe(0.10f, 1.12f),
                    new Keyframe(0.60f, 1.02f),
                    new Keyframe(1f, 0.88f)
                )
            );
            mainPs.Play(false);
            mainPs.Emit(6);

            // 2. 적 피격 지점의 비회전(0°) 대형 에메랄드 잉크 파편 링
            accentPs.transform.position = targetCenter;
            ConfigureInkBurstPs(
                accentPs,
                inkSplashRingMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 1,
                minLife: 0.24f, maxLife: 0.36f,
                minSpeed: 0f, maxSpeed: 0f,
                minSize: 2.15f * sizeScale, maxSize: 2.95f * sizeScale,
                radius: 0.02f,
                gravity: 0f,
                upwardVel: 0f,
                noiseStr: 0f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: false,
                colorA: new Color(0.72f, 1.00f, 0.78f, 1f),
                colorB: new Color(0.16f, 0.92f, 0.46f, 0.95f),
                endColor: new Color(0.05f, 0.48f, 0.20f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.40f),
                    new Keyframe(1f, 2.05f)
                )
            );
            accentPs.Play(false);
            accentPs.Emit(2);

            // 3. 회복 대상 주변 피회복 '+' 도트 & 에메랄드 파편 링
            if (playerTransform != null)
            {
                Vector3 healCenter = ResolveTargetCenter(playerTransform);
                subPs.transform.position = healCenter;
                ConfigureInkBurstPs(
                    subPs,
                    plusMat,
                    sortingLayerId: 0,
                    sortingOrder: 523,
                    minLife: 0.44f, maxLife: 0.72f,
                    minSpeed: 0.4f, maxSpeed: 1.4f,
                    minSize: 0.42f, maxSize: 0.62f,
                    radius: 0.65f,
                    gravity: -0.35f,
                    upwardVel: 1.95f,
                    noiseStr: 0.30f,
                    dampen: 0f,
                    limitSpeed: 0f,
                    useRect3D: false,
                    sheetTilesX: 1,
                    stainFade: false,
                    colorA: new Color(0.86f, 1f, 0.88f, 1f),
                    colorB: new Color(0.18f, 0.94f, 0.44f, 1f),
                    endColor: new Color(0.06f, 0.55f, 0.22f, 0f),
                    sizeCurve: new AnimationCurve(
                        new Keyframe(0f, 0.7f),
                        new Keyframe(0.25f, 1.15f),
                        new Keyframe(1f, 0.3f)
                    )
                );

                ringPs.transform.position = healCenter;
                ConfigureInkBurstPs(
                    ringPs,
                    inkSplashRingMat,
                    sortingLayerId: 0,
                    sortingOrder: 520,
                    minLife: 0.28f, maxLife: 0.40f,
                    minSpeed: 0f, maxSpeed: 0f,
                    minSize: 1.65f, maxSize: 2.15f,
                    radius: 0.02f,
                    gravity: 0f,
                    upwardVel: 0f,
                    noiseStr: 0f,
                    dampen: 0f,
                    limitSpeed: 0f,
                    useRect3D: false,
                    sheetTilesX: 4,
                    stainFade: false,
                    colorA: new Color(0.76f, 1f, 0.80f, 0.95f),
                    colorB: new Color(0.18f, 0.92f, 0.44f, 0.92f),
                    endColor: new Color(0.05f, 0.48f, 0.20f, 0f),
                    sizeCurve: new AnimationCurve(
                        new Keyframe(0f, 0.42f),
                        new Keyframe(1f, 1.85f)
                    )
                );

                subPs.Play(false);
                subPs.Emit(12);
                ringPs.Play(false);
                ringPs.Emit(2);
            }

            routine = StartCoroutine(GreenDrainRoutine(targetCenter, playerTransform));
        }

        public void PlayBlueShockHit(Vector3 targetCenter, float targetRadius, int sortingLayerId, int enemySortingOrder)
        {
            EnsureBuilt();
            StopRunning();

            float scale = Mathf.Clamp(targetRadius * 1.08f, 1.10f, 1.85f);
            float sizeScale = scale * 1.5f;
            float spreadScale = scale * 1.15f;
            transform.position = targetCenter;
            int orderBase = enemySortingOrder - 4;

            // 1. 비회전(0°) 4종 축 정렬 코발트·시안 감전 잉크 얼룩
            ConfigureInkBurstPs(
                mainPs,
                inkSplatMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 3,
                minLife: 0.82f, maxLife: 1.25f,
                minSpeed: 2.0f * spreadScale, maxSpeed: 6.4f * spreadScale,
                minSize: 1.85f * sizeScale, maxSize: 2.95f * sizeScale,
                radius: 0.28f * spreadScale,
                gravity: 0.03f,
                upwardVel: 0f,
                noiseStr: 0.45f,
                dampen: 0.56f,
                limitSpeed: 0.04f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: true,
                colorA: new Color(0.70f, 0.96f, 1.00f, 1f),
                colorB: new Color(0.16f, 0.58f, 1.00f, 1f),
                endColor: new Color(0.06f, 0.22f, 0.76f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.42f),
                    new Keyframe(0.10f, 1.15f),
                    new Keyframe(0.60f, 1.04f),
                    new Keyframe(1f, 0.88f)
                )
            );

            // 2. 회전(0°) 없이 지직거리며 튀는 시안·코발트 직사각형 도트 파편
            ConfigureInkBurstPs(
                subPs,
                inkRectMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 2,
                minLife: 0.26f, maxLife: 0.46f,
                minSpeed: 8.0f * spreadScale, maxSpeed: 16.5f * spreadScale,
                minSize: 0.30f * sizeScale, maxSize: 0.80f * sizeScale,
                radius: 0.24f * spreadScale,
                gravity: 0.70f,
                upwardVel: 0.15f,
                noiseStr: 1.55f,
                dampen: 0.28f,
                limitSpeed: 1.6f,
                useRect3D: true,
                sheetTilesX: 1,
                stainFade: false,
                colorA: new Color(0.76f, 0.96f, 1.00f, 1f),
                colorB: new Color(0.18f, 0.62f, 1.00f, 1f),
                endColor: new Color(0.06f, 0.20f, 0.72f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 1.08f),
                    new Keyframe(0.34f, 0.95f),
                    new Keyframe(1f, 0.08f)
                )
            );

            // 3. 비회전(0°) 감전 잉크 파편 링
            ConfigureInkBurstPs(
                ringPs,
                inkSplashRingMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase,
                minLife: 0.24f, maxLife: 0.36f,
                minSpeed: 0f, maxSpeed: 0f,
                minSize: 2.30f * sizeScale, maxSize: 3.05f * sizeScale,
                radius: 0.02f,
                gravity: 0f,
                upwardVel: 0f,
                noiseStr: 0f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: false,
                colorA: new Color(0.76f, 0.97f, 1.00f, 1f),
                colorB: new Color(0.20f, 0.66f, 1.00f, 0.96f),
                endColor: new Color(0.06f, 0.24f, 0.78f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.36f),
                    new Keyframe(1f, 2.10f)
                )
            );

            // 4. 비회전(0°) 감전 도트 잉크 방울 (화면에 묻어 서서히 사라짐)
            ConfigureInkBurstPs(
                accentPs,
                inkDropletMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 1,
                minLife: 0.78f, maxLife: 1.20f,
                minSpeed: 4.5f * spreadScale, maxSpeed: 11.5f * spreadScale,
                minSize: 0.32f * sizeScale, maxSize: 0.56f * sizeScale,
                radius: 0.30f * spreadScale,
                gravity: 0.10f,
                upwardVel: 0f,
                noiseStr: 0.75f,
                dampen: 0.52f,
                limitSpeed: 0.06f,
                useRect3D: false,
                sheetTilesX: 1,
                stainFade: true,
                colorA: Color.white,
                colorB: new Color(0.32f, 0.82f, 1.00f, 1f),
                endColor: new Color(0.08f, 0.28f, 0.85f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.75f),
                    new Keyframe(0.14f, 1.06f),
                    new Keyframe(0.65f, 0.95f),
                    new Keyframe(1f, 0.75f)
                )
            );

            mainPs.Play(false);
            mainPs.Emit(6);
            subPs.Play(false);
            subPs.Emit(28);
            ringPs.Play(false);
            ringPs.Emit(2);
            accentPs.Play(false);
            accentPs.Emit(24);

            routine = StartCoroutine(ReturnAfterDelay(1.38f));
        }

        public void PlayWhiteSkillHit(Vector3 targetCenter, float targetRadius, int sortingLayerId, int enemySortingOrder)
        {
            EnsureBuilt();
            StopRunning();

            float scale = Mathf.Clamp(targetRadius * 1.08f, 1.10f, 1.85f);
            float sizeScale = scale * 1.5f;
            float spreadScale = scale * 1.15f;
            transform.position = targetCenter;
            int orderBase = enemySortingOrder - 4;

            // 1. 비회전(0°) 4종 축 정렬 대형 순백 잉크 얼룩
            ConfigureInkBurstPs(
                mainPs,
                inkSplatMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 3,
                minLife: 0.82f, maxLife: 1.25f,
                minSpeed: 2.0f * spreadScale, maxSpeed: 6.4f * spreadScale,
                minSize: 1.85f * sizeScale, maxSize: 2.95f * sizeScale,
                radius: 0.28f * spreadScale,
                gravity: 0.04f,
                upwardVel: 0f,
                noiseStr: 0.15f,
                dampen: 0.56f,
                limitSpeed: 0.04f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: true,
                colorA: Color.white,
                colorB: new Color(0.92f, 0.96f, 1.00f, 1f),
                endColor: new Color(0.62f, 0.70f, 0.82f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.42f),
                    new Keyframe(0.10f, 1.15f),
                    new Keyframe(0.62f, 1.04f),
                    new Keyframe(1f, 0.88f)
                )
            );

            // 2. 회전(0°) 없는 순백 직사각형 도트 파편 대량 비산
            ConfigureInkBurstPs(
                subPs,
                inkRectMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 2,
                minLife: 0.26f, maxLife: 0.46f,
                minSpeed: 8.0f * spreadScale, maxSpeed: 16.2f * spreadScale,
                minSize: 0.30f * sizeScale, maxSize: 0.80f * sizeScale,
                radius: 0.24f * spreadScale,
                gravity: 0.80f,
                upwardVel: 0.2f,
                noiseStr: 0.45f,
                dampen: 0.28f,
                limitSpeed: 1.6f,
                useRect3D: true,
                sheetTilesX: 1,
                stainFade: false,
                colorA: Color.white,
                colorB: new Color(0.88f, 0.93f, 1.00f, 1f),
                endColor: new Color(0.56f, 0.64f, 0.76f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 1.08f),
                    new Keyframe(0.34f, 0.92f),
                    new Keyframe(1f, 0.08f)
                )
            );

            // 3. 비회전(0°) 순백 잉크 파편 링
            ConfigureInkBurstPs(
                ringPs,
                inkSplashRingMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase,
                minLife: 0.24f, maxLife: 0.36f,
                minSpeed: 0f, maxSpeed: 0f,
                minSize: 2.25f * sizeScale, maxSize: 3.00f * sizeScale,
                radius: 0.02f,
                gravity: 0f,
                upwardVel: 0f,
                noiseStr: 0f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: false,
                colorA: Color.white,
                colorB: new Color(0.90f, 0.95f, 1.00f, 0.95f),
                endColor: new Color(0.60f, 0.68f, 0.80f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.36f),
                    new Keyframe(1f, 2.10f)
                )
            );

            // 4. 비회전(0°) 순백·은회색 도트 잉크 방울 (화면에 묻어 서서히 사라짐)
            ConfigureInkBurstPs(
                accentPs,
                inkDropletMat,
                sortingLayerId: sortingLayerId,
                sortingOrder: orderBase + 1,
                minLife: 0.78f, maxLife: 1.22f,
                minSpeed: 4.4f * spreadScale, maxSpeed: 11.2f * spreadScale,
                minSize: 0.34f * sizeScale, maxSize: 0.58f * sizeScale,
                radius: 0.28f * spreadScale,
                gravity: 0.14f,
                upwardVel: 0f,
                noiseStr: 0.18f,
                dampen: 0.52f,
                limitSpeed: 0.07f,
                useRect3D: false,
                sheetTilesX: 1,
                stainFade: true,
                colorA: Color.white,
                colorB: new Color(0.78f, 0.84f, 0.92f, 1f),
                endColor: new Color(0.52f, 0.60f, 0.72f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.72f),
                    new Keyframe(0.12f, 1.06f),
                    new Keyframe(0.65f, 0.95f),
                    new Keyframe(1f, 0.78f)
                )
            );

            mainPs.Play(false);
            mainPs.Emit(6);
            subPs.Play(false);
            subPs.Emit(28);
            ringPs.Play(false);
            ringPs.Emit(2);
            accentPs.Play(false);
            accentPs.Emit(22);

            routine = StartCoroutine(ReturnAfterDelay(1.38f));
        }

        public void PlaySpiritHealBurst(Vector3 bossCenter, float bossRadius, Color spiritAccent)
        {
            EnsureBuilt();
            StopRunning();

            float scale = Mathf.Clamp(bossRadius * 0.85f, 0.8f, 2.0f);
            transform.position = bossCenter;

            // 1. 나비가 흡수되며 흩어지는 정령 가루 입자
            ConfigureInkBurstPs(
                mainPs,
                inkDropletMat,
                sortingLayerId: 0,
                sortingOrder: 261,
                minLife: 0.28f, maxLife: 0.54f,
                minSpeed: 1.6f * scale, maxSpeed: 4.4f * scale,
                minSize: 0.18f, maxSize: 0.36f,
                radius: 0.45f * scale,
                gravity: -0.15f,
                upwardVel: 0.65f,
                noiseStr: 0.95f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 1,
                stainFade: false,
                colorA: Color.Lerp(spiritAccent, Color.white, 0.45f),
                colorB: spiritAccent,
                endColor: new Color(0.06f, 0.48f, 0.20f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.7f),
                    new Keyframe(0.25f, 1.15f),
                    new Keyframe(1f, 0f)
                )
            );

            // 2. 보스 몸체 주변으로 피어오르는 '+' 회복 십자 파티클
            ConfigureInkBurstPs(
                subPs,
                plusMat,
                sortingLayerId: 0,
                sortingOrder: 262,
                minLife: 0.40f, maxLife: 0.68f,
                minSpeed: 0.35f, maxSpeed: 1.1f,
                minSize: 0.30f, maxSize: 0.48f,
                radius: 0.65f * scale,
                gravity: -0.18f,
                upwardVel: 0.9f,
                noiseStr: 0.35f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 1,
                stainFade: false,
                colorA: new Color(0.90f, 1f, 0.90f, 1f),
                colorB: new Color(0.22f, 0.96f, 0.46f, 1f),
                endColor: new Color(0.08f, 0.60f, 0.24f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.65f),
                    new Keyframe(0.28f, 1.1f),
                    new Keyframe(1f, 0.3f)
                )
            );

            // 3. 회복 파동 링
            ConfigureInkBurstPs(
                ringPs,
                inkSplashRingMat,
                sortingLayerId: 0,
                sortingOrder: 260,
                minLife: 0.28f, maxLife: 0.38f,
                minSpeed: 0f, maxSpeed: 0f,
                minSize: 1.2f * scale, maxSize: 1.6f * scale,
                radius: 0.02f,
                gravity: 0f,
                upwardVel: 0f,
                noiseStr: 0f,
                dampen: 0f,
                limitSpeed: 0f,
                useRect3D: false,
                sheetTilesX: 4,
                stainFade: false,
                colorA: Color.Lerp(spiritAccent, Color.white, 0.35f),
                colorB: new Color(0.20f, 0.95f, 0.44f, 0.9f),
                endColor: new Color(0.06f, 0.55f, 0.24f, 0f),
                sizeCurve: new AnimationCurve(
                    new Keyframe(0f, 0.4f),
                    new Keyframe(1f, 1.5f)
                )
            );

            mainPs.Play(false);
            mainPs.Emit(20);
            subPs.Play(false);
            subPs.Emit(9);
            ringPs.Play(false);
            ringPs.Emit(2);

            routine = StartCoroutine(ReturnAfterDelay(0.75f));
        }

        private static Vector3 ResolveTargetCenter(Transform target)
        {
            if (target == null) return Vector3.zero;
            if (target.TryGetComponent<Collider2D>(out var col) && col.enabled)
            {
                return col.bounds.center;
            }
            return target.position + Vector3.up * 0.3f;
        }

        public void ForceReturnNow()
        {
            StopRunning();
            ClearAllSystems();
            ReleaseInstance(this);
        }

        private IEnumerator GreenDrainRoutine(Vector3 startCenter, Transform playerTransform)
        {
            const int orbCount = 7;
            const float travelDuration = 0.28f;

            if (playerTransform == null)
            {
                yield return new WaitForSeconds(1.30f);
                routine = null;
                ClearAllSystems();
                ReleaseInstance(this);
                yield break;
            }

            EnsureDrainOrbs(orbCount);

            for (int i = 0; i < orbCount; i++)
            {
                OrbTrailItem item = drainOrbs[i];
                float angle = (i / (float)orbCount) * Mathf.PI * 2f + Random.Range(-0.35f, 0.35f);
                item.startPos = startCenter + new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) * 0.35f;
                item.controlOffset = new Vector3(Random.Range(-1.4f, 1.4f), Random.Range(0.8f, 2.2f), 0f);
                item.tf.position = item.startPos;
                item.tf.gameObject.SetActive(true);
                item.ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                item.ps.Play(false);
                item.ps.Emit(3);
                drainOrbs[i] = item;
            }

            float elapsed = 0f;
            while (elapsed < travelDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / travelDuration);
                float eased = t * t * (3f - 2f * t);
                Vector3 targetPos = playerTransform != null ? ResolveTargetCenter(playerTransform) : startCenter;

                for (int i = 0; i < orbCount; i++)
                {
                    OrbTrailItem item = drainOrbs[i];
                    Vector3 mid = Vector3.Lerp(item.startPos, targetPos, 0.5f) + item.controlOffset;
                    Vector3 a = Vector3.Lerp(item.startPos, mid, eased);
                    Vector3 b = Vector3.Lerp(mid, targetPos, eased);
                    item.tf.position = Vector3.Lerp(a, b, eased);
                }

                yield return null;
            }

            if (playerTransform != null && subPs != null)
            {
                subPs.transform.position = ResolveTargetCenter(playerTransform);
                subPs.Emit(6);
            }

            for (int i = 0; i < orbCount; i++)
            {
                drainOrbs[i].ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            yield return new WaitForSeconds(1.05f);

            for (int i = 0; i < orbCount; i++)
            {
                drainOrbs[i].tf.gameObject.SetActive(false);
            }

            routine = null;
            ClearAllSystems();
            ReleaseInstance(this);
        }

        private void EnsureDrainOrbs(int count)
        {
            while (drainOrbs.Count < count)
            {
                GameObject go = new GameObject($"InkDrainOrb_{drainOrbs.Count}");
                go.SetActive(false);
                go.transform.SetParent(transform, false);

                ParticleSystem ps = go.AddComponent<ParticleSystem>();
                var main = ps.main;
                main.stopAction = ParticleSystemStopAction.None;
                main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
                main.duration = 1f;
                main.loop = true;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.30f, 0.46f);
                main.startRotation = 0f;
                main.startColor = new ParticleSystem.MinMaxGradient(
                    new Color(0.68f, 1f, 0.76f, 1f),
                    new Color(0.14f, 0.90f, 0.42f, 1f)
                );
                main.maxParticles = 24;

                var emission = ps.emission;
                emission.enabled = true;
                emission.rateOverTime = 38f;

                var shape = ps.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Circle;
                shape.radius = 0.08f;

                var col = ps.colorOverLifetime;
                col.enabled = true;
                col.color = BuildColorGradient(
                    new Color(0.76f, 1f, 0.82f, 1f),
                    new Color(0.14f, 0.90f, 0.42f, 0.95f),
                    new Color(0.04f, 0.45f, 0.18f, 0f)
                );

                var sol = ps.sizeOverLifetime;
                sol.enabled = true;
                sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

                ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                if (pr != null)
                {
                    pr.renderMode = ParticleSystemRenderMode.Billboard;
                    pr.sortingOrder = 522;
                    if (inkDropletMat != null) pr.sharedMaterial = inkDropletMat;
                }

                drainOrbs.Add(new OrbTrailItem { tf = go.transform, ps = ps });
            }
        }

        private IEnumerator ReturnAfterDelay(float delay)
        {
            yield return new WaitForSeconds(delay);
            routine = null;
            ClearAllSystems();
            ReleaseInstance(this);
        }

        private void StopRunning()
        {
            if (routine != null)
            {
                StopCoroutine(routine);
                routine = null;
            }
            for (int i = 0; i < drainOrbs.Count; i++)
            {
                if (drainOrbs[i].tf != null)
                {
                    drainOrbs[i].ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    drainOrbs[i].tf.gameObject.SetActive(false);
                }
            }
        }

        private void ClearAllSystems()
        {
            if (mainPs != null)
            {
                mainPs.transform.localPosition = Vector3.zero;
                mainPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (subPs != null)
            {
                subPs.transform.localPosition = Vector3.zero;
                subPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (ringPs != null)
            {
                ringPs.transform.localPosition = Vector3.zero;
                ringPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            if (accentPs != null)
            {
                accentPs.transform.localPosition = Vector3.zero;
                accentPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private ParticleSystem CreateChildPs(string childName)
        {
            GameObject go = new GameObject(childName);
            go.SetActive(false);
            go.transform.SetParent(transform, false);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.stopAction = ParticleSystemStopAction.None;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1.4f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation = 0f;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            go.SetActive(true);
            return ps;
        }

        private static void ConfigureInkBurstPs(
            ParticleSystem ps,
            Material mat,
            int sortingLayerId,
            int sortingOrder,
            float minLife, float maxLife,
            float minSpeed, float maxSpeed,
            float minSize, float maxSize,
            float radius,
            float gravity,
            float upwardVel,
            float noiseStr,
            float dampen,
            float limitSpeed,
            bool useRect3D,
            int sheetTilesX,
            bool stainFade,
            Color colorA,
            Color colorB,
            Color endColor,
            AnimationCurve sizeCurve)
        {
            if (ps == null) return;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(minLife, maxLife);
            main.startSpeed = new ParticleSystem.MinMaxCurve(minSpeed, maxSpeed);
            main.startRotation = 0f;
            main.gravityModifier = gravity;
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.maxParticles = 44;

            if (useRect3D)
            {
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(minSize, maxSize);
                main.startSizeY = new ParticleSystem.MinMaxCurve(minSize * 0.72f, maxSize * 0.78f);
                main.startSizeZ = 1f;
            }
            else
            {
                main.startSize3D = false;
                main.startSize = new ParticleSystem.MinMaxCurve(minSize, maxSize);
            }

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = Mathf.Max(0.02f, radius);
            shape.radiusThickness = 1f;
            shape.arc = 360f;
            shape.rotation = Vector3.zero;

            var tsa = ps.textureSheetAnimation;
            if (sheetTilesX > 1)
            {
                tsa.enabled = true;
                tsa.mode = ParticleSystemAnimationMode.Grid;
                tsa.numTilesX = sheetTilesX;
                tsa.numTilesY = 1;
                tsa.animation = ParticleSystemAnimationType.WholeSheet;
                tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
                tsa.frameOverTime = new ParticleSystem.MinMaxCurve(0f);
                tsa.startFrame = new ParticleSystem.MinMaxCurve(0f, 0.999f);
                tsa.cycleCount = 1;
            }
            else
            {
                tsa.enabled = false;
            }

            var vel = ps.velocityOverLifetime;
            vel.enabled = Mathf.Abs(upwardVel) > 0.001f;
            if (vel.enabled)
            {
                vel.space = ParticleSystemSimulationSpace.World;
                vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                vel.y = new ParticleSystem.MinMaxCurve(upwardVel * 0.65f, upwardVel * 1.25f);
                vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            }

            var limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = dampen > 0.001f;
            if (limitVel.enabled)
            {
                limitVel.limit = Mathf.Max(0.02f, limitSpeed);
                limitVel.dampen = dampen;
            }

            var noise = ps.noise;
            noise.enabled = noiseStr > 0.01f;
            if (noise.enabled)
            {
                noise.strength = noiseStr;
                noise.frequency = 2.0f;
                noise.scrollSpeed = 1.2f;
            }

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Color midColor = Color.Lerp(colorA, colorB, 0.5f);
            col.color = stainFade
                ? BuildStainGradient(colorA, midColor, endColor)
                : BuildColorGradient(colorA, midColor, endColor);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                pr.renderMode = ParticleSystemRenderMode.Billboard;
                pr.sortingLayerID = sortingLayerId;
                pr.sortingOrder = sortingOrder;
                if (mat != null) pr.sharedMaterial = mat;
            }
        }
    }

    private static PoolHost host;
    private static readonly Queue<EffectInstance> pool = new Queue<EffectInstance>();
    private static readonly List<EffectInstance> activeInstances = new List<EffectInstance>();

    private static Texture2D inkSplatAtlasTex;
    private static Texture2D inkRectTex;
    private static Texture2D inkDropletTex;
    private static Texture2D inkSplashRingAtlasTex;
    private static Texture2D plusTex;

    private static Material inkSplatMat;
    private static Material inkRectMat;
    private static Material inkDropletMat;
    private static Material inkSplashRingMat;
    private static Material plusMat;

    private const int DefaultEnemySortingOrder = 250;

    private static void ResolveTargetSorting(Transform target, out int sortingLayerId, out int enemySortingOrder)
    {
        sortingLayerId = 0;
        enemySortingOrder = DefaultEnemySortingOrder;
        if (target == null) return;

        SpriteRenderer[] renderers = target.GetComponentsInChildren<SpriteRenderer>(false);
        int lowestOrder = int.MaxValue;
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr == null || !sr.enabled) continue;
            if (sr.sortingOrder < lowestOrder)
            {
                lowestOrder = sr.sortingOrder;
                sortingLayerId = sr.sortingLayerID;
                enemySortingOrder = sr.sortingOrder;
            }
        }
    }

    public static void SpawnRedPowerHit(Vector3 targetCenter, float targetRadius, Transform targetTransform = null)
    {
        EnsureHostAndAssets();
        EffectInstance inst = AcquireInstance();
        if (inst == null) return;

        ResolveTargetSorting(targetTransform, out int layerId, out int enemyOrder);
        inst.gameObject.SetActive(true);
        activeInstances.Add(inst);
        inst.PlayRedPowerHit(targetCenter, targetRadius, layerId, enemyOrder);
    }

    public static void SpawnGreenHealHit(Vector3 targetCenter, float targetRadius, Transform playerTransform, Transform targetTransform = null)
    {
        EnsureHostAndAssets();
        EffectInstance inst = AcquireInstance();
        if (inst == null) return;

        ResolveTargetSorting(targetTransform, out int layerId, out int enemyOrder);
        inst.gameObject.SetActive(true);
        activeInstances.Add(inst);
        inst.PlayGreenHealHit(targetCenter, targetRadius, playerTransform, layerId, enemyOrder);
    }

    public static void SpawnBlueShockHit(Vector3 targetCenter, float targetRadius, Transform targetTransform = null)
    {
        EnsureHostAndAssets();
        EffectInstance inst = AcquireInstance();
        if (inst == null) return;

        ResolveTargetSorting(targetTransform, out int layerId, out int enemyOrder);
        inst.gameObject.SetActive(true);
        activeInstances.Add(inst);
        inst.PlayBlueShockHit(targetCenter, targetRadius, layerId, enemyOrder);
    }

    public static void SpawnWhiteSkillHit(Vector3 targetCenter, float targetRadius, Transform targetTransform = null)
    {
        EnsureHostAndAssets();
        EffectInstance inst = AcquireInstance();
        if (inst == null) return;

        ResolveTargetSorting(targetTransform, out int layerId, out int enemyOrder);
        inst.gameObject.SetActive(true);
        activeInstances.Add(inst);
        inst.PlayWhiteSkillHit(targetCenter, targetRadius, layerId, enemyOrder);
    }

    public static void SpawnSpiritHealBurst(Vector3 bossCenter, float bossRadius, Color spiritAccent)
    {
        EnsureHostAndAssets();
        EffectInstance inst = AcquireInstance();
        if (inst == null) return;

        inst.gameObject.SetActive(true);
        activeInstances.Add(inst);
        inst.PlaySpiritHealBurst(bossCenter, bossRadius, spiritAccent);
    }

    private static void EnsureHostAndAssets()
    {
        if (host == null)
        {
            GameObject hostGo = new GameObject("SkillHitParticlesHost");
            Object.DontDestroyOnLoad(hostGo);
            host = hostGo.AddComponent<PoolHost>();
        }

        if (inkSplatAtlasTex == null) inkSplatAtlasTex = CreateBlockySplatAtlasTexture();
        if (inkRectTex == null) inkRectTex = CreateSolidPixelRectTexture();
        if (inkDropletTex == null) inkDropletTex = CreateInkDropletTexture();
        if (inkSplashRingAtlasTex == null) inkSplashRingAtlasTex = CreateBlockySplashRingAtlasTexture();
        if (plusTex == null) plusTex = CreatePlusTexture();

        if (inkSplatMat == null) inkSplatMat = CreateMat("SkillHit_InkSplatMat", inkSplatAtlasTex);
        if (inkRectMat == null) inkRectMat = CreateMat("SkillHit_InkRectMat", inkRectTex);
        if (inkDropletMat == null) inkDropletMat = CreateMat("SkillHit_InkDropletMat", inkDropletTex);
        if (inkSplashRingMat == null) inkSplashRingMat = CreateMat("SkillHit_InkSplashRingMat", inkSplashRingAtlasTex);
        if (plusMat == null) plusMat = CreateMat("SkillHit_PlusMat", plusTex);
    }

    private static EffectInstance AcquireInstance()
    {
        while (pool.Count > 0)
        {
            EffectInstance pooled = pool.Dequeue();
            if (pooled != null) return pooled;
        }

        if (host == null) return null;

        GameObject go = new GameObject("SkillHitEffectInstance");
        go.SetActive(false);
        go.transform.SetParent(host.transform, false);
        EffectInstance inst = go.AddComponent<EffectInstance>();
        inst.EnsureBuilt();
        return inst;
    }

    private static void ReleaseInstance(EffectInstance inst)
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
            if (activeInstances[i] != null)
            {
                activeInstances[i].ForceReturnNow();
            }
        }
        activeInstances.Clear();
    }

    private static Gradient BuildStainGradient(Color start, Color mid, Color end)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(start, 0f),
                new GradientColorKey(mid, 0.36f),
                new GradientColorKey(end, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0.96f, 0f),
                new GradientAlphaKey(0.94f, 0.54f),
                new GradientAlphaKey(0.52f, 0.82f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    private static Gradient BuildColorGradient(Color start, Color mid, Color end)
    {
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(start, 0f),
                new GradientColorKey(mid, 0.42f),
                new GradientColorKey(end, 1f)
            },
            new[]
            {
                new GradientAlphaKey(start.a, 0f),
                new GradientAlphaKey(mid.a * 0.92f, 0.48f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        return grad;
    }

    /// <summary>
    /// 4프레임(48x12, 타일당 12x12) 비회전 축 정렬 저해상도 픽셀 잉크 얼룩 아틀라스.
    /// </summary>
    private static Texture2D CreateBlockySplatAtlasTexture()
    {
        const int tileSize = 12;
        const int tileCount = 4;
        int w = tileSize * tileCount;
        int h = tileSize;
        Texture2D tex = NewPointTexture(w, h);
        Color32[] pixels = new Color32[w * h];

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

                    float lobe = 3.0f
                        + Mathf.Sin(ang * 3f + phaseA[t]) * 0.80f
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

                    pixels[y * w + (xOff + x)] = new Color32(255, 255, 255, a);
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 4x4 완전 축 정렬 직사각형 도트 텍스처.
    /// </summary>
    private static Texture2D CreateSolidPixelRectTexture()
    {
        const int size = 4;
        Texture2D tex = NewPointTexture(size, size);
        Color32[] pixels = new Color32[size * size];
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Color32(255, 255, 255, 255);
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 6x6 비회전 도트 잉크 방울 텍스처.
    /// </summary>
    private static Texture2D CreateInkDropletTexture()
    {
        const int size = 6;
        Texture2D tex = NewPointTexture(size, size);
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool corner = (x == 0 || x == size - 1) && (y == 0 || y == size - 1);
                pixels[y * size + x] = new Color32(255, 255, 255, corner ? (byte)0 : (byte)255);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    /// <summary>
    /// 4프레임(64x16, 타일당 16x16) 비회전 축 정렬 저해상도 잉크 파편 링 아틀라스.
    /// </summary>
    private static Texture2D CreateBlockySplashRingAtlasTexture()
    {
        const int tileSize = 16;
        const int tileCount = 4;
        int w = tileSize * tileCount;
        int h = tileSize;
        Texture2D tex = NewPointTexture(w, h);
        Color32[] pixels = new Color32[w * h];
        float c = (tileSize - 1) * 0.5f;

        float[] phases = { 0.3f, 1.7f, 3.1f, 4.6f };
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

                    float ringCenter = 5.6f + Mathf.Sin(ang * 5f + phases[t]) * 0.75f;
                    float gapWave = Mathf.Sin(ang * 6f + phases[t]) + Mathf.Cos(ang * 10f - phases[t]) * 0.5f;
                    bool inBand = Mathf.Abs(r - ringCenter) <= 0.95f && gapWave > -0.35f;

                    pixels[y * w + (xOff + x)] = new Color32(255, 255, 255, inBand ? (byte)255 : (byte)0);
                }
            }
        }

        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D CreatePlusTexture()
    {
        const int size = 9;
        Texture2D tex = NewPointTexture(size, size);
        int c = size / 2;
        Color32[] pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int ax = Mathf.Abs(x - c);
                int ay = Mathf.Abs(y - c);
                bool isPlus = (ax <= 1 && ay <= 3) || (ay <= 1 && ax <= 3);
                pixels[y * size + x] = new Color32(255, 255, 255, isPlus ? (byte)255 : (byte)0);
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return tex;
    }

    private static Texture2D NewPointTexture(int width, int height)
    {
        return new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave
        };
    }

    private static Material CreateMat(string matName, Texture2D tex)
    {
        Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }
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
