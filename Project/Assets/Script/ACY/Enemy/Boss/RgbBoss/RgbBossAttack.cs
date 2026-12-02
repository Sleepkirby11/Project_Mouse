using System.Collections;
using System.Collections.Generic;
using UnityEngine;
/*
 * 보스는 현재 자신의 상태에 따라 외관이 변함
Red Blue Green None 총 4가지로 나뉘며
현재 상태에 따라 사용하는 공격 패턴이 달라짐
Red 전용 패턴 
1. 불 톱니바퀴 : 플레이어 밑에서 톱니가 나타나 위로 이동
히트 시 플레이어는 속박당하며 톱니바퀴에 끌려가며 지속대미지
2. 폭발 : 플레이어 주변 범위에 3개의 폭발을 일으킴

Blue 전용 패턴
1. 얼음망치 : 플레이어 왼쪽에 얼음 망치를 생성
얼음 망치가 땅에 닿을 시 바닥에 얼음 기둥 생성
만약 땅에 닿기 전에 "그린"으로 공격 시 망치는 사라짐

Green 전용 패턴
1. 독버섯 : 플레이어 주변 땅에 3개의 독버섯을 생성
독버섯은 일정 시간이 경과하면 터짐
터질 시 바닥에 독장판 생성
만약 터지기 전에 "레드"상태로 공격 시 버섯은 사라짐

공용 패턴 (이 패턴은 모든 상태에서 사용되며 상태에 따라 효과나 스프라이트가 바뀜)
1. 탄환 : 플레이어에게 일직선으로 이동하는 탄환 발사
탄환 이동 후 명중하지 않을 시 잠깐의 경직을 가진 후 플레이어에게 다시 이동함
총 5회에 걸쳐 이동하며 플레이어가 강점인 색으로 공격 시 탄환은 사라짐
색 별 효과: Green 체력 회복, Blue 스턴, Red 강한 대미지

2. 번개 : 보스는  플레이어 방향으로 번개를 쏨
번개는 플레이어의 이전 위치를 추적하여 2회 연속으로 공격함
색 별 효과: Green 회복, Blue 스턴, Red 강한 대미지

3. 소용돌이 : 보스 앞에 소용돌이를 소환하여 플레이어 쪽으로 발사
색 별 효과: Green 회복, Blue 위로 날려보냄, Red 강한 대미지

10% 패턴
상태가 None 으로 바뀌며 마젠타 색으로 변하게 됨
보스는 무적 상태가 되며
미리 지정해두었던 위치에 블랙홀이 생기고 플레이어를 빨아들임
블랙홀은 점점 크기가 커지며 흡입력도 강해짐
블랙홀 근처와 내부에는 폭발 파티클이 생기며 플레이어가 닿으면 대미지를 입음
일정 시간이 끝나면 패턴 종료 후 기존 rgb 사이클로 회귀
*/

public enum BossAttackType
{
    Burst,
    FireGear,
    MushRoom,
    IceHammer,
    Hurricane,
    Bullet,
    Lightning
}

public class RgbBossAttack : MonoBehaviour, IHitReaction
{
    #region Inspector Fields
    [Header("회복량 설정")]
    [SerializeField] private int healAmount = 5;

    [Header("FireGear Spawn")]
    [SerializeField] private float spawnOffsetY = -1f;

    [Header("Hurricane 설정")]
    [SerializeField] private float spawnOffsetX = 1.5f;
    [SerializeField] private float hurricaneOffsetY = 0f;

    [Header("속성별 탄환 풀 키 설정")]
    [SerializeField] private string redBulletPoolKey = "RedBullet";
    [SerializeField] private string greenBulletPoolKey = "GreenBullet";
    [SerializeField] private string blueBulletPoolKey = "BlueBullet";

    [Header("Burst 패턴 설정")]
    [SerializeField] private string redBurstPoolKey = "Burst";
    [SerializeField] private float burstSpawnRadius = 3.5f;

    [Header("독버섯 패턴 설정 (Green)")]
    [SerializeField] private string mushroomPoolKey = "Mushroom";
    [SerializeField] private int mushroomSpawnCount = 3;
    [SerializeField] private float spawnRangeX = 5f;
    [SerializeField] private float mushroomOffsetY = 0f;
    [SerializeField] private LayerMask groundLayer;

    [Header("번개 패턴 설정")]
    [SerializeField] private string redLightningPoolKey = "RedLightning";
    [SerializeField] private string greenLightningPoolKey = "GreenLightning";
    [SerializeField] private string blueLightningPoolKey = "BlueLightning";
    [SerializeField] private int lightningCount = 3;
    [SerializeField] private float lightningInterval = 0.3f;
    [SerializeField] private float posRecordInterval = 0.5f;

    [Header("FirePoint")]
    [SerializeField] private Transform firePoint;
    [SerializeField] private Transform bulletFirePoint;

    [Header("얼음 망치 설정")]
    [SerializeField] private float hammerOffsetX = 0f;
    [SerializeField] private float hammerOffsetY = 0f;

    [Header("10%패턴 (블랙홀) 설정")]
    [SerializeField] private string blackHolePoolKey = "BlackHole";
    [SerializeField] private Transform[] blackHoleSpawnPoints;
    [SerializeField] private float finalPhaseDuration = 10f;
    [SerializeField] private float finalPhaseRestDuration = 2f;

    [Header("VFX 풀 키 설정")]
    [SerializeField] private string hurricanePoolKey = "Hurricane";
    [SerializeField] private string fireGearPoolKey = "FireGear";
    [SerializeField] private string iceHammerPoolKey = "IceHammer";

    [Header("생성 경고 설정")]
    [SerializeField] private float hurricaneWarningDuration = 0.7f;
    [SerializeField] private float iceHammerWarningDuration = 0.75f;
    #endregion

    #region Private Fields
    private Vector3 lastPlayerPos;
    private Transform player;
    private EnemyStatus enemyStatus;
    private SpriteRenderer bossSpriteRenderer;
    private Animator animator;
    private RgbBossMove bossMove;
    private RgbColorCycle colorCycle;

    private BossAttackType lastAttackType = (BossAttackType)(-1);
    private bool isFinalPhaseActive = false;

    private bool isFinalPhaseTriggered = false;
    private bool isInvincible = false;
    private List<BlackHole> activeBlackHoles = new List<BlackHole>();
    private readonly List<RgbSpawnTelegraph> activeTelegraphs = new List<RgbSpawnTelegraph>();

    private Coroutine attackCoroutine;
    private Coroutine lightningCoroutine;

    private static readonly int ShootTrigger = Animator.StringToHash("Shoot");
    private static readonly int CastingTrigger = Animator.StringToHash("Casting");
    private static readonly int LightningTrigger = Animator.StringToHash("LightningAttack");
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        enemyStatus = GetComponent<EnemyStatus>();
        bossSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
        animator = GetComponentInChildren<Animator>();
        bossMove = GetComponent<RgbBossMove>();
        colorCycle = GetComponent<RgbColorCycle>();
    }

    private void Start()
    {
        GameObject playerObj = GameObject.FindWithTag("Player");
        if (playerObj != null)
            player = playerObj.transform;

        if (enemyStatus != null)
        {
            enemyStatus.OnEnemyDeath += HandleDeath;
        }

        StartCoroutine(RecordPlayerPosition());
        attackCoroutine = StartCoroutine(AttackRoutine());
    }

    private void HandleDeath()
    {
        ClearActiveTelegraphs();
        StopAllCoroutines();
    }

    private void OnDisable()
    {
        ClearActiveTelegraphs();
    }

    private void OnDestroy()
    {
        if (enemyStatus != null)
        {
            enemyStatus.OnEnemyDeath -= HandleDeath;
        }
    }

    private void Update()
    {
        if (BossIntroCutscene.IsPlaying)
        {
            return;
        }

        // 체력이 10% 이하이고, 아직 발악 패턴에 진입하지 않았다면 실행
        if (!isFinalPhaseTriggered && enemyStatus.GetHPRatio() <= 0.1f)
        {
            isFinalPhaseTriggered = true;
            StartCoroutine(FinalPhaseRoutine());
        }
    }
    #endregion

    #region IHitReaction Implementation
    public bool OnBeforeTakeDamage(EnemyStatus status, int damage)
    {
        if (isInvincible)
        {
            return true;
        }
        return false;
    }

    public void OnAfterTakeDamage(EnemyStatus status, int damage) { }
    #endregion

    #region Attack Loop & Selection
    private static bool hasShownRgbStartTip = false;

    private IEnumerator AttackRoutine()
    {
        while (BossIntroCutscene.IsPlaying || (colorCycle != null && colorCycle.IsTransitioningOrPending))
        {
            yield return null;
        }

        if (!hasShownRgbStartTip)
        {
            hasShownRgbStartTip = true;
            TutorialManager.ShowTip("[TIP]", "유리한 스탠스로 변경하며 \n보스의 공격을 파훼하세요.", 4.0f);
        }

        yield return new WaitForSeconds(colorCycle != null && colorCycle.UsedIntroTransition ? 0.8f : 2f);

        while (true)
        {
            while (BossIntroCutscene.IsPlaying)
            {
                yield return null;
            }
            if (isFinalPhaseActive)
            {
                yield return null;
                continue;
            }

            int attackCount = Random.Range(1, 3);

            for (int i = 0; i < attackCount; i++)
            {
                if (isFinalPhaseActive)
                    break;

                BossAttackType chosenAttack = GetRandomAttack();
                yield return StartCoroutine(ExecuteAttack(chosenAttack));
            }

            if (!isFinalPhaseActive)
            {
                // 이전 공격 애니메이션이 완전히 끝나고 Idle 상태로 돌아올 때까지 대기
                if (animator != null)
                {
                    while (animator.IsInTransition(0) || !animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"))
                    {
                        yield return null;
                    }
                }

                if (colorCycle != null)
                {
                    colorCycle.ChangeElementRandom();
                }
                yield return new WaitForSeconds(1.5f);
            }
        }
    }

    private BossAttackType GetRandomAttack()
    {
        List<BossAttackType> availableAttacks = new List<BossAttackType>();

        switch (enemyStatus.CurrentElement)
        {
            case EnemyStatus.EnemyElement.Red:
                availableAttacks.Add(BossAttackType.Burst);
                availableAttacks.Add(BossAttackType.FireGear);
                break;
            case EnemyStatus.EnemyElement.Green:
                availableAttacks.Add(BossAttackType.MushRoom);
                break;
            case EnemyStatus.EnemyElement.Blue:
                availableAttacks.Add(BossAttackType.IceHammer);
                break;
        }

        availableAttacks.Add(BossAttackType.Hurricane);
        availableAttacks.Add(BossAttackType.Bullet);
        availableAttacks.Add(BossAttackType.Lightning);

        if (availableAttacks.Count > 1)
        {
            availableAttacks.Remove(lastAttackType);
        }

        BossAttackType chosen = availableAttacks[Random.Range(0, availableAttacks.Count)];
        lastAttackType = chosen;
        return chosen;
    }

    private IEnumerator ExecuteAttack(BossAttackType attack)
    {
        switch (attack)
        {
            case BossAttackType.Burst:
                SpawnBurstPattern();
                yield return new WaitForSeconds(3f);
                break;
            case BossAttackType.FireGear:
                SpawnFireGears();
                yield return new WaitForSeconds(3f);
                break;
            case BossAttackType.MushRoom:
                SpawnPoisonMushrooms();
                yield return new WaitForSeconds(3f);
                break;
            case BossAttackType.IceHammer:
                yield return StartCoroutine(SpawnIceHammerWithWarning());
                break;
            case BossAttackType.Hurricane:
                yield return StartCoroutine(SpawnHurricaneWithWarning());
                break;
            case BossAttackType.Bullet:
                ShootBullet();
                yield return new WaitForSeconds(2f);
                break;
            case BossAttackType.Lightning:
                if (animator != null)
                {
                    animator.SetTrigger(LightningTrigger);
                }
                float waitTime = (lightningCount * lightningInterval) + 1.5f;
                yield return new WaitForSeconds(waitTime);
                break;
        }
    }
    #endregion

    #region Red Pattern (Burst, FireGear)
    private void SpawnBurstPattern()
    {
        if (player == null) return;

        for (int i = 0; i < 3; i++)
        {
            Vector2 randomCircle = Random.insideUnitCircle * burstSpawnRadius;
            Vector3 spawnPos = player.position + new Vector3(randomCircle.x, randomCircle.y, 0f);

            GameObject burstObj = PoolingManager.Instance.Get(
                redBurstPoolKey,
                spawnPos,
                Quaternion.identity);

            if (burstObj != null)
            {
                Burst burst = burstObj.GetComponent<Burst>();
                burst?.InitializeBurst(redBurstPoolKey);
            }
        }
    }

    private void SpawnFireGears()
    {
        if (player == null) return;

        Vector3 spawnPos = new Vector3(
            player.position.x,
            player.position.y + spawnOffsetY,
            0f);

        PoolingManager.Instance.Get(fireGearPoolKey, spawnPos, Quaternion.identity);
    }
    #endregion

    #region Green Pattern (Mushroom)
    private void SpawnPoisonMushrooms()
    {
        if (player == null) return;

        int successfulSpawns = 0;
        int attempts = 0;
        int maxAttempts = mushroomSpawnCount * 3;

        while (successfulSpawns < mushroomSpawnCount && attempts < maxAttempts)
        {
            attempts++;

            float randomX = Random.Range(-spawnRangeX, spawnRangeX);
            Vector3 rayStartPos = player.position + new Vector3(randomX, 5f, 0f);
            RaycastHit2D hit = Physics2D.Raycast(rayStartPos, Vector2.down, 15f, groundLayer);

            if (hit.collider != null)
            {
                Vector3 spawnPos = (Vector3)hit.point + new Vector3(0f, mushroomOffsetY, 0f);
                PoolingManager.Instance.Get(mushroomPoolKey, spawnPos, Quaternion.identity);
                successfulSpawns++;
            }
        }
    }
    #endregion

    #region Blue Pattern (IceHammer)
    private IEnumerator SpawnIceHammerWithWarning()
    {
        if (!TryGetIceHammerSpawnPosition(out Vector3 spawnPos))
        {
            yield break;
        }

        if (iceHammerWarningDuration > 0f)
        {
            RgbSpawnTelegraph telegraph = RgbSpawnTelegraph.SpawnIceHammerTelegraph(
                spawnPos,
                iceHammerWarningDuration,
                UnregisterTelegraph);
            activeTelegraphs.Add(telegraph);
            yield return new WaitForSeconds(iceHammerWarningDuration);
        }

        SpawnIceHammerAt(spawnPos);
        yield return new WaitForSeconds(Mathf.Max(0.5f, 3f - iceHammerWarningDuration));
    }

    public void SpawnIceHammer()
    {
        if (TryGetIceHammerSpawnPosition(out Vector3 spawnPos))
        {
            SpawnIceHammerAt(spawnPos);
        }
    }

    private bool TryGetIceHammerSpawnPosition(out Vector3 spawnPos)
    {
        spawnPos = Vector3.zero;
        if (player == null)
            return false;

        Vector3 rayStart = player.position + new Vector3(hammerOffsetX, 5f, 0f);
        RaycastHit2D hit = Physics2D.Raycast(
            rayStart,
            Vector2.down,
            15f,
            groundLayer);

        if (hit.collider == null)
            return false;

        spawnPos = (Vector3)hit.point + new Vector3(0f, hammerOffsetY, 0f);
        return true;
    }

    private void SpawnIceHammerAt(Vector3 spawnPos)
    {
        PoolingManager.Instance.Get(
            iceHammerPoolKey,
            spawnPos,
            Quaternion.identity);
    }
    #endregion

    #region Common Pattern (Hurricane, Bullet, Lightning)
    private IEnumerator SpawnHurricaneWithWarning()
    {
        Vector3 spawnDirection = bossMove != null && bossMove.isFacingRight ? Vector3.right : Vector3.left;
        Vector3 spawnPos = ComputeHurricaneSpawnPosition(spawnDirection);
        EnemyStatus.EnemyElement spawnElement = enemyStatus != null
            ? enemyStatus.CurrentElement
            : EnemyStatus.EnemyElement.Blue;

        if (hurricaneWarningDuration > 0f)
        {
            RgbSpawnTelegraph telegraph = RgbSpawnTelegraph.SpawnHurricaneTelegraph(
                spawnPos,
                spawnElement,
                hurricaneWarningDuration,
                UnregisterTelegraph);
            activeTelegraphs.Add(telegraph);
            yield return new WaitForSeconds(hurricaneWarningDuration);
        }

        SpawnHurricaneAt(spawnPos, spawnDirection, spawnElement);
        yield return new WaitForSeconds(Mathf.Max(0.5f, 3f - hurricaneWarningDuration));
    }

    private void SpawnHurricane()
    {
        Vector3 spawnDirection = bossMove != null && bossMove.isFacingRight ? Vector3.right : Vector3.left;
        Vector3 spawnPos = ComputeHurricaneSpawnPosition(spawnDirection);
        EnemyStatus.EnemyElement spawnElement = enemyStatus != null
            ? enemyStatus.CurrentElement
            : EnemyStatus.EnemyElement.Blue;

        SpawnHurricaneAt(spawnPos, spawnDirection, spawnElement);
    }

    private Vector3 ComputeHurricaneSpawnPosition(Vector3 spawnDirection)
    {
        Vector3 rayStart = transform.position + (spawnDirection * spawnOffsetX) + Vector3.up * 5f;
        RaycastHit2D hit = Physics2D.Raycast(rayStart, Vector2.down, 50f, groundLayer);

        if (hit.collider != null)
        {
            return (Vector3)hit.point + new Vector3(0f, hurricaneOffsetY, 0f);
        }

        return transform.position +
               (spawnDirection * spawnOffsetX) +
               (Vector3.up * spawnOffsetY);
    }

    private void SpawnHurricaneAt(Vector3 spawnPos, Vector3 spawnDirection, EnemyStatus.EnemyElement spawnElement)
    {
        GameObject hurricaneObj = PoolingManager.Instance.Get(
            hurricanePoolKey,
            spawnPos,
            Quaternion.identity);

        if (hurricaneObj != null)
        {
            Hurricane hurricane = hurricaneObj.GetComponent<Hurricane>();
            hurricane.Initialize(spawnElement, spawnDirection);

            if (spawnElement == EnemyStatus.EnemyElement.Green)
                hurricane.onHitPlayer = HandleGreenLifeDrainHit;
            else
                hurricane.onHitPlayer = null;
        }
    }

    private void UnregisterTelegraph(RgbSpawnTelegraph telegraph)
    {
        activeTelegraphs.Remove(telegraph);
    }

    private void ClearActiveTelegraphs()
    {
        for (int i = activeTelegraphs.Count - 1; i >= 0; i--)
        {
            if (activeTelegraphs[i] != null)
            {
                activeTelegraphs[i].CancelAndDestroy();
            }
        }
        activeTelegraphs.Clear();
    }

    public void ShootBullet()
    {
        if (animator == null)
            return;

        animator.SetTrigger(ShootTrigger);
    }

    public void SpawnBossBullet()
    {
        if (BossIntroCutscene.IsPlaying || !enabled)
            return;

        if (player == null || bulletFirePoint == null)
            return;

        string targetPoolKey = enemyStatus.CurrentElement switch
        {
            EnemyStatus.EnemyElement.Red => redBulletPoolKey,
            EnemyStatus.EnemyElement.Green => greenBulletPoolKey,
            EnemyStatus.EnemyElement.Blue => blueBulletPoolKey,
            _ => ""
        };

        if (string.IsNullOrEmpty(targetPoolKey))
            return;

        GameObject bulletObj = PoolingManager.Instance.Get(
            targetPoolKey,
            bulletFirePoint.position,
            Quaternion.identity);

        if (bulletObj != null)
        {
            RgbBullet bullet = bulletObj.GetComponent<RgbBullet>();

            if (bullet != null)
            {
                bullet.Initialize(player, targetPoolKey);

                if (enemyStatus.CurrentElement == EnemyStatus.EnemyElement.Green)
                    bullet.onHitPlayer = HandleGreenLifeDrainHit;
                else
                    bullet.onHitPlayer = null;
            }
        }
    }

    public void SpawnLightning()
    {
        if (BossIntroCutscene.IsPlaying || !enabled)
            return;

        if (lightningCoroutine != null)
        {
            StopCoroutine(lightningCoroutine);
        }
        lightningCoroutine = StartCoroutine(SpawnLightningBurst());
    }

    private string GetLightningPoolKey()
    {
        return enemyStatus.CurrentElement switch
        {
            EnemyStatus.EnemyElement.Red => redLightningPoolKey,
            EnemyStatus.EnemyElement.Green => greenLightningPoolKey,
            EnemyStatus.EnemyElement.Blue => blueLightningPoolKey,
            _ => redLightningPoolKey
        };
    }

    private IEnumerator SpawnLightningBurst()
    {
        if (firePoint == null) yield break;

        string poolKey = GetLightningPoolKey();

        for (int i = 0; i < lightningCount; i++)
        {
            Vector2 dir = (lastPlayerPos - firePoint.position).normalized;

            GameObject obj = PoolingManager.Instance.Get(
                poolKey,
                firePoint.position,
                Quaternion.identity);

            if (obj != null)
            {
                LightningBolt bolt = obj.GetComponent<LightningBolt>();
                if (bolt != null)
                {
                    bolt.Initialize(poolKey, dir, enemyStatus.CurrentElement);

                    if (enemyStatus.CurrentElement == EnemyStatus.EnemyElement.Green)
                        bolt.onHitPlayer = HandleGreenLifeDrainHit;
                    else
                        bolt.onHitPlayer = null;
                }
            }

            yield return new WaitForSeconds(lightningInterval);
        }
    }

    private void HandleGreenLifeDrainHit()
    {
        if (enemyStatus != null)
        {
            enemyStatus.Heal(healAmount);
        }

        if (player != null)
        {
            Vector3 drainPos = player.position + Vector3.up * 0.3f;
            float drainRadius = 0.6f;
            if (player.TryGetComponent<Collider2D>(out var playerCol) && playerCol.enabled)
            {
                drainPos = playerCol.bounds.center;
                drainRadius = Mathf.Max(playerCol.bounds.extents.x, playerCol.bounds.extents.y);
            }
            SkillHitParticles.SpawnGreenHealHit(drainPos, drainRadius, transform);
        }
    }

    private IEnumerator RecordPlayerPosition()
    {
        while (true)
        {
            lastPlayerPos = player.position;
            yield return new WaitForSeconds(posRecordInterval);
        }
    }
    #endregion

    #region Final Phase (10% HP Pattern)
    private IEnumerator FinalPhaseRoutine()
    {
        isFinalPhaseActive = true;
        isInvincible = true;
        ClearActiveTelegraphs();
        BossAttackDisappearHelper.ClearRgbBossFieldAttacks(includeFinalPhase: false);

        if (attackCoroutine != null)
        {
            StopCoroutine(attackCoroutine);
            attackCoroutine = null;
        }
        if (lightningCoroutine != null)
        {
            StopCoroutine(lightningCoroutine);
            lightningCoroutine = null;
        }

        if (colorCycle != null) colorCycle.EnterFinalPhase();

        if (AudioManager.instance != null)
        {
            AudioManager.instance.PauseBGM();
        }

        SpawnBlackHoles();

        yield return new WaitForSeconds(finalPhaseDuration);

        foreach (BlackHole bh in activeBlackHoles)
        {
            if (bh != null) bh.ReturnToPool();
        }
        activeBlackHoles.Clear();

        isInvincible = false;
        if (colorCycle != null)
        {
            colorCycle.ExitFinalPhase();
        }

        if (AudioManager.instance != null)
        {
            AudioManager.instance.ResumeBGM();
        }

        yield return new WaitForSeconds(finalPhaseRestDuration);

        isFinalPhaseActive = false;
        attackCoroutine = StartCoroutine(AttackRoutine());
    }

    private void SpawnBlackHoles()
    {
        activeBlackHoles.Clear();

        if (player == null || blackHoleSpawnPoints == null) return;

        foreach (Transform spawnPoint in blackHoleSpawnPoints)
        {
            GameObject bhObj = PoolingManager.Instance.Get(
                blackHolePoolKey,
                spawnPoint.position,
                Quaternion.identity
            );

            if (bhObj != null)
            {
                BlackHole blackHole = bhObj.GetComponent<BlackHole>();
                if (blackHole != null)
                {
                    blackHole.Initialize(blackHolePoolKey, player);
                    activeBlackHoles.Add(blackHole);
                }
            }
        }
    }
    #endregion
}