using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/*
 * 행동패턴 
 * 1. 좌우배회 (Patrol)
 * 2. 플레이어를 인식하면 플레이어 방향으로 이동 (Tracking)
 * 3. 인식 후 일정 시간마다 패링 시도 (Parrying) 패링중엔 멈춤
 * 
 * 공격패턴
 * 1. 일반 접촉 : 플레이어에게 데미지 + 약한 넉백(공중으로 살짝)
 * 2. 카운터 히트(패링): 패링 중 피격 시 돌진 → 높은 공중부양 + 스턴
 * 
 * IHittable  : 일반 접촉 데미지·넉백 전달
 * IStunnable : 카운터 히트 시 스턴 전달
 * OnHitByPlayer() : 플레이어 공격 스크립트에서 직접 호출 예정
 */

[RequireComponent(typeof(Rigidbody2D))]
public class ParryingShieldEnemy : MonoBehaviour, IHitReaction
{
    #region Settings & Variables

    [Header("이동")]
    [SerializeField] private float moveSpeed = 3f;
    [SerializeField] private float patrolDistance = 4f;   // 배회 반경
    [SerializeField] private float stopDistance = 0.8f;     // 플레이어와 최소 유지 거리 (진동 방지)

    [Header("감지")]
    [SerializeField] private float detectRange = 6f;
    [SerializeField] private LayerMask playerLayer;

    [Header("벽 감지")]
    [SerializeField] private float wallCheckDistance = 0.2f; // 앞쪽 벽 감지 거리
    [SerializeField] private LayerMask wallLayer;            // 벽으로 인식할 레이어 (미설정 시 Ground, Wall)

    [Header("패링")]
    [SerializeField] private float parryDuration = 1.2f;  // 패링 판정 유지 시간
    [SerializeField] private float parryInterval = 1f;    // 패링 시도 주기

    [Header("일반 접촉 공격")]
    [SerializeField] private int contactDamage = 1;
    [SerializeField] private float contactKnockbackX = 6f;   // 옆으로 밀려나는 힘
    [SerializeField] private float contactKnockbackY = 5f;   // 약하게 뜨는 힘
    [SerializeField] private float contactCooldown = 0.8f;   // 재접촉 무적 시간

    [Header("카운터 공격")]
    [SerializeField] private float counterDashForce = 22f;  // 돌진 힘
    [SerializeField] private float counterDashTime = 0.6f;  // 돌진 유지 시간
    [SerializeField] private int counterDamage = 3;
    [SerializeField] private float counterLaunchY = 18f;    // 카운터 히트 공중부양 힘
    [SerializeField] private float counterStunTime = 1.5f;  // 스턴 지속 시간
    [SerializeField] private float counterRecoverTime = 0.3f;

    [Header("타겟 설정")]
    [SerializeField] private Transform playerTransform;
    public bool isFacingRight = true;

    private enum State { Patrol, Tracking, Parrying, Countering, Recovering } 

    private Rigidbody2D rb;
    private Collider2D col;
    private Animator anim;
    private Transform target;
    private State state = State.Patrol; // 초기 상태는 배회
    private EnemyStatus enemyStatus;

    private Vector2 patrolOrigin; // 배회 시작 위치
    private float patrolDir = 1f; // 배회 방향 (1: 오른쪽, -1: 왼쪽)
    private float lastWallTurnTime = -1f;

    public bool IsStunImmune => state == State.Parrying || state == State.Countering;

    // 접촉 공격 쿨다운
    private float lastContactTime = -99f;

    // 캐싱
    private WaitForSeconds parryWait;
    private WaitForSeconds parryIntervalWait;
    private ContactFilter2D contactFilter;
    private readonly List<Collider2D> overlapBuffer = new List<Collider2D>(1);

    // 코루틴 추적
    private Coroutine counterRoutine;

    // 스턴 중 플레이어 물리 충돌 무시용 캐시
    private Collider2D[] enemyColliders;
    private Collider2D[] cachedPlayerColliders;
    private PlayerStatus cachedPlayerStatus;
    private bool wasPlayerCollisionIgnored;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        if (rb != null)
        {
            rb.constraints = RigidbodyConstraints2D.FreezeRotation;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }
        col = GetComponent<Collider2D>();
        anim = GetComponentInChildren<Animator>();
        enemyStatus = GetComponent<EnemyStatus>();
        enemyColliders = GetComponentsInChildren<Collider2D>(true);

        if (wallLayer.value == 0)
        {
            wallLayer = LayerMask.GetMask("Ground", "Wall");
        }

        // 패링 타이머 캐싱
        parryWait = new WaitForSeconds(parryDuration);
        parryIntervalWait = new WaitForSeconds(parryInterval);

        // 접촉 감지 필터 설정
        contactFilter.useLayerMask = true;
        contactFilter.layerMask = playerLayer;

        // 배회 원점 설정
        patrolOrigin = transform.position;
    }

    private void Start()
    {
        if (playerTransform == null)
        {
            GameObject playerObj = GameObject.FindWithTag("Player");
            if (playerObj != null)
            {
                playerTransform = playerObj.transform;
            }
        }
        StartCoroutine(ParryRoutine()); // 패링 루틴 시작
    }

    private void Update()
    {
        CancelParryIfFalling();

        if (enemyStatus != null && enemyStatus.isStunned)
        {
            SetPlayerCollisionIgnored(true);
            wasPlayerCollisionIgnored = true;
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(0, rb.linearVelocity.y);
            }
            if (anim != null)
            {
                anim.SetBool("IsMoving", false);
            }
            UpdateAnimator(); // 스턴 중에도 애니메이터 상태 업데이트 (패링 자세 풀림 반영 등)
            return;
        }

        if (wasPlayerCollisionIgnored)
        {
            SetPlayerCollisionIgnored(false);
            wasPlayerCollisionIgnored = false;
        }

        FlipToTarget();

        if (state == State.Parrying || state == State.Recovering)
        {
            if (rb != null)
            {
                rb.linearVelocity = new Vector2(0, rb.linearVelocity.y); // 물리 충돌로 밀리지 않도록 고정
            }
            UpdateAnimator();
            return;
        }

        if (state == State.Countering)
        {
            return;
        }

        DetectPlayer();

        if (state == State.Tracking && target != null)
        {
            MoveToward(target.position);
        }
        else
        {
            Patrol();
        }

        UpdateAnimator();
    }

    #endregion

    #region Player Detection & Movement

    private void DetectPlayer()
    {
        if (target != null)
        {
            // 범위 이탈 시 추적 해제 범위는 2f 정도 더 여유롭게
            float loseRange = detectRange + 2.0f;
            float sqrDist = (target.position - transform.position).sqrMagnitude;
            if (sqrDist > loseRange * loseRange)
            {
                target = null;
                state = State.Patrol;
                patrolOrigin = transform.position; // 현재 위치를 배회 기준점으로 설정
            }
        }
        else
        {
            if (Physics2D.OverlapCircle(transform.position, detectRange, contactFilter, overlapBuffer) > 0) // 플레이어 감지 시 추적 시작
            {
                if (overlapBuffer.Count > 0 && overlapBuffer[0] != null)
                {
                    target = overlapBuffer[0].transform; // 가장 가까운 콜라이더의 위치를 타겟으로 설정
                    state = State.Tracking; // 추적 상태로 전환
                }
            }
        }
    }

    private void MoveToward(Vector3 destination) // 플레이어 방향으로 이동
    {
        if (rb == null)
        {
            return;
        }
        float xDistance = Mathf.Abs(destination.x - transform.position.x);
        if (xDistance <= stopDistance)
        {
            rb.linearVelocity = new Vector2(0, rb.linearVelocity.y); // 너무 가까우면 X축 이동 정지 (떨림 방지)
            return;
        }
        float dirX = destination.x > transform.position.x ? 1f : -1f; // 이동 방향 계산
        if (IsWallAhead(dirX))
        {
            rb.linearVelocity = new Vector2(0, rb.linearVelocity.y); // 앞쪽에 벽이 있으면 비비지 않고 정지
            return;
        }
        rb.linearVelocity = new Vector2(dirX * moveSpeed, rb.linearVelocity.y);
    }

    private void Patrol()
    {
        if (rb == null)
        {
            return;
        }
        // 배회 중 앞쪽 벽 감지 시 방향 전환
        if (Time.time - lastWallTurnTime >= 0.2f && IsWallAhead(patrolDir))
        {
            lastWallTurnTime = Time.time;
            patrolDir = -patrolDir;
            Flip();
            rb.linearVelocity = new Vector2(0, rb.linearVelocity.y);
            return;
        }
        // 배회 반경 도달 시 방향 전환
        float distFromOrigin = transform.position.x - patrolOrigin.x;
        if (distFromOrigin > patrolDistance && patrolDir == 1f)
        {
            patrolDir = -1f;
            Flip();
        }
        if (distFromOrigin < -patrolDistance && patrolDir == -1f)
        {
            patrolDir = 1f;
            Flip();
        }

        rb.linearVelocity = new Vector2(patrolDir * moveSpeed * 0.6f, rb.linearVelocity.y);
    }

    #endregion

    #region Parrying & Counter System

    private IEnumerator ParryRoutine() // 일정 간격으로 패링 시도
    {
        while (true)
        {
            yield return parryIntervalWait;

            // 플레이어를 추적 중이고 낙하 중이 아닐 때만 패링 시도
            if (target != null && state == State.Tracking && !IsFalling())
            {
                if (enemyStatus != null && enemyStatus.isStunned)
                {
                    continue;
                }
                state = State.Parrying;
                if (rb != null)
                {
                    rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                }

                float elapsed = 0f;
                while (elapsed < parryDuration && state == State.Parrying)
                {
                    if (IsFalling())
                    {
                        state = target != null ? State.Tracking : State.Patrol;
                        break;
                    }
                    elapsed += Time.deltaTime;
                    yield return null;
                }

                // 카운터가 발동되지 않았다면 추적으로 복귀
                if (state == State.Parrying)
                {
                    state = State.Tracking;
                }
            }
        }
    }

    public bool OnHitByPlayer()
    {
        if (enemyStatus != null && enemyStatus.isStunned)
        {
            return false;
        }
        if (IsFalling() || state != State.Parrying || target == null)
        {
            return false;
        }
        if (counterRoutine != null)
        {
            StopCoroutine(counterRoutine);
        }

        // 카운터(패링 성공) 효과음 재생
        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.ParryingCounter);
        }

        counterRoutine = StartCoroutine(CounterRoutine());
        return true;
    }

    private IEnumerator CounterRoutine() // 카운터 돌진
    {
        state = State.Countering;
        if (anim != null)
        {
            anim.SetBool("IsParrying", false); // 패링 해제
            anim.SetTrigger("Counter");
        }
        // 플레이어 방향으로 즉각 돌진
        Vector2 dashDir = ((Vector2)(target.position - transform.position)).normalized;

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
            rb.AddForce(dashDir * counterDashForce, ForceMode2D.Impulse);
        }

        yield return new WaitForSeconds(counterDashTime);

        if (rb != null)
        {
            rb.linearVelocity = Vector2.zero;
        }
        if (state == State.Countering)
        {
            // 허공에 헛스윙으로 끝났을 때도 회복 루틴 실행
            StartCoroutine(CounterRecoverRoutine());
        }
        counterRoutine = null;
    }

    private IEnumerator CounterRecoverRoutine()
    {
        // 중력이 적용될 때까지 물리 프레임 하나 대기
        yield return new WaitForFixedUpdate();

        // 공중에 떠서 낙하 중이라면 회복 모션을 생략하고 바로 추적(Fall -> Walk) 상태로 복귀
        if (rb != null && rb.linearVelocity.y < -0.05f)
        {
            state = State.Tracking;
            yield break;
        }

        state = State.Recovering;
        if (anim != null)
        {
            anim.SetTrigger("Recover");
        }

        yield return new WaitForSeconds(counterRecoverTime);

        state = State.Tracking;
    }

    #endregion

    #region Collision Handler

    private void OnCollisionEnter2D(Collision2D collision) // 충돌처리
    {
        if (enemyStatus != null && enemyStatus.isStunned)
        {
            return;
        }

        if (collision == null || collision.gameObject == null)
        {
            return;
        }

        if (!collision.gameObject.CompareTag("Player"))
        {
            return;
        }

        if (state == State.Countering)
        {
            if (rb != null)
            {
                rb.linearVelocity = Vector2.zero; // 충돌 시 제동력 부여
            }

            if (counterRoutine != null)
            {
                StopCoroutine(counterRoutine);
                counterRoutine = null; // 중복 실행 방지

                ApplyCounterHit(collision.gameObject);
                StartCoroutine(CounterRecoverRoutine());
            }
        }
        else if (Time.time - lastContactTime > contactCooldown)
        {
            ApplyContactHit(collision.gameObject);
        }
    }

    private void OnCollisionStay2D(Collision2D collision)
    {
        if (enemyStatus != null && enemyStatus.isStunned) return;
        if (collision == null || collision.gameObject == null) return;
        if (!collision.gameObject.CompareTag("Player")) return;
        if (state == State.Countering) return;

        // 패링 중이거나 회복 중일 때는 일반 접촉 공격을 하지 않음
        if (state != State.Parrying && state != State.Recovering)
        {
            if (Time.time - lastContactTime > contactCooldown)
            {
                ApplyContactHit(collision.gameObject);
            }
        }

        // 캐릭터 겹침/올라타기 상황 방지를 위한 슬라이드 밀어내기
        HandleSlideOff(collision);
    }

    private void HandleSlideOff(Collision2D collision)
    {
        foreach (ContactPoint2D contact in collision.contacts)
        {
            if (Mathf.Abs(contact.normal.y) > 0.5f)
            {
                float slideDir = (collision.transform.position.x >= transform.position.x) ? 1f : -1f;

                Rigidbody2D playerRb = collision.gameObject.GetComponent<Rigidbody2D>();
                if (playerRb != null)
                {
                    playerRb.linearVelocityX = slideDir * 4f;
                }

                // 패링이나 회복 중일 때는 적이 밀리지 않도록 고정
                if (rb != null && state != State.Parrying && state != State.Recovering)
                {
                    rb.linearVelocityX = -slideDir * 4f;
                    
                    Vector3 enemyPos = transform.position;
                    enemyPos.x -= slideDir * 0.02f;
                    transform.position = enemyPos;
                }

                Vector3 playerPos = collision.transform.position;
                playerPos.x += slideDir * 0.02f;
                collision.transform.position = playerPos;
                
                break;
            }
        }
    }

    private void ApplyContactHit(GameObject playerObj)
    {
        lastContactTime = Time.time;

        if (anim != null)
        {
            anim.SetTrigger("Attack");
        }

        // 검 공격 효과음 재생
        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.ParryingShield_attackSword);
        }

        float dirX = playerObj.transform.position.x > transform.position.x ? 1f : -1f;
        Vector2 knockback = new Vector2(dirX * contactKnockbackX, contactKnockbackY);

        // 대미지 적용 
        if (playerObj.TryGetComponent(out IDamageable damageable))
        {
            damageable.TakeDamage(contactDamage);
        }

        // 넉백 적용
        if (playerObj.TryGetComponent(out IHittable hittable))
        {
            hittable.TakeHit(knockback);
        }
    }
 
    private void ApplyCounterHit(GameObject playerObj) // 카운터 성공 시 호출
    {
        float dirX = playerObj.transform.position.x > transform.position.x ? 1f : -1f;
        Vector2 launchForce = new Vector2(dirX * contactKnockbackX, counterLaunchY);

        // 카운터 공격 성공 시 대미지 + 넉백 + 스턴
        if (playerObj.TryGetComponent(out IDamageable damageable))
        {
            damageable.TakeDamage(counterDamage);
        }

        if (playerObj.TryGetComponent(out IHittable hittable))
        {
            hittable.TakeHit(launchForce);
        }

        if (playerObj.TryGetComponent(out PlayerStatus playerStatus))
        {
            playerStatus.ApplyStun(counterStunTime, playShockVfx: false);
        }
        else if (playerObj.TryGetComponent(out IStunnable stunnable))
        {
            stunnable.ApplyStun(counterStunTime);
        }
    }

    #endregion

    #region Combat Callbacks

    public bool OnBeforeTakeDamage(EnemyStatus enemy, int damage)
    {
        return OnHitByPlayer(); // 패링 성공 시 데미지 무효화
    }

    public void OnAfterTakeDamage(EnemyStatus enemy, int damage)
    {
        // 방패병은 데미지 받은 뒤 피격 반응 없음
    }

    #endregion

    #region Utility Methods

    private bool IsFalling()
    {
        return rb != null && rb.linearVelocity.y < -0.1f;
    }

    private void CancelParryIfFalling()
    {
        if (state == State.Parrying && IsFalling())
        {
            state = target != null ? State.Tracking : State.Patrol;
        }
    }

    private void UpdateAnimator()
    {
        if (anim == null)
        {
            return;
        }
        if (state == State.Countering)
        {
            return;
        }
        anim.SetBool("IsParrying", state == State.Parrying);
        
        // 실제 이동 중일 때만 IsMoving을 true로 설정
        bool isMoving = rb != null && Mathf.Abs(rb.linearVelocity.x) > 0.1f;
        anim.SetBool("IsMoving", isMoving);

        if (rb != null)
        {
            anim.SetBool("IsFalling", IsFalling());
        }
    }

    private void OnDisable()
    {
        if (wasPlayerCollisionIgnored)
        {
            SetPlayerCollisionIgnored(false);
            wasPlayerCollisionIgnored = false;
        }
    }

    private void SetPlayerCollisionIgnored(bool ignore)
    {
        if (!ignore && cachedPlayerStatus != null && cachedPlayerStatus.IsInvincible)
        {
            return;
        }

        if (enemyColliders == null || enemyColliders.Length == 0)
        {
            enemyColliders = GetComponentsInChildren<Collider2D>(true);
        }

        if (cachedPlayerColliders == null || cachedPlayerColliders.Length == 0)
        {
            Transform pTf = playerTransform;
            if (pTf == null)
            {
                GameObject playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    pTf = playerObj.transform;
                    playerTransform = pTf;
                }
            }
            if (pTf != null)
            {
                cachedPlayerColliders = pTf.GetComponentsInChildren<Collider2D>(true);
                cachedPlayerStatus = pTf.GetComponent<PlayerStatus>();
            }
        }

        if (enemyColliders == null || cachedPlayerColliders == null) return;

        for (int i = 0; i < enemyColliders.Length; i++)
        {
            Collider2D enemyCol = enemyColliders[i];
            if (enemyCol == null || enemyCol.isTrigger) continue;

            for (int j = 0; j < cachedPlayerColliders.Length; j++)
            {
                Collider2D playerCol = cachedPlayerColliders[j];
                if (playerCol == null || playerCol.isTrigger) continue;

                Physics2D.IgnoreCollision(enemyCol, playerCol, ignore);
            }
        }
    }

    private void FlipToTarget()
    {
        // Patrol 중엔 움직이는 방향 기준
        if (state == State.Patrol)
        {
            if (patrolDir > 0 && !isFacingRight)
            {
                Flip();
            }
            else if (patrolDir < 0 && isFacingRight)
            {
                Flip();
            }

            return;
        }

        // 추적, 패링, 카운터 중엔 실제 감지된 target 기준
        Transform activeTarget = target ?? playerTransform;
        if (activeTarget == null)
        {
            return;
        }

        float direction = activeTarget.position.x - transform.position.x;
        if (Mathf.Abs(direction) < 0.1f) // 너무가까우면 Flip 안함
        {
            return;
        }
        if (direction > 0 && !isFacingRight)
        {
            Flip();
        }
        else if (direction < 0 && isFacingRight)
        {
            Flip();
        }
    }

    private void Flip()
    {
        isFacingRight = !isFacingRight;

        Vector3 scale = transform.localScale;
        scale.x *= -1;
        transform.localScale = scale;
    }

    private bool IsWallAhead(float dirX)
    {
        if (wallLayer.value == 0)
        {
            return false;
        }

        if (col != null)
        {
            Vector2 origin = (Vector2)col.bounds.center + Vector2.right * (dirX * col.bounds.extents.x);
            Vector2 boxSize = new Vector2(0.1f, col.bounds.size.y * 0.6f);
            RaycastHit2D hit = Physics2D.BoxCast(origin, boxSize, 0f, Vector2.right * dirX, wallCheckDistance, wallLayer);
            return hit.collider != null;
        }

        return Physics2D.Raycast(transform.position, Vector2.right * dirX, 0.5f + wallCheckDistance, wallLayer).collider != null;
    }

    private void OnDrawGizmosSelected()
    {
        // 감지 범위
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, detectRange);

        // 배회 범위
        Gizmos.color = Color.cyan;
        Vector3 origin = Application.isPlaying ? (Vector3)patrolOrigin : transform.position;
        Gizmos.DrawLine(origin + Vector3.left * patrolDistance, origin + Vector3.right * patrolDistance);

        // 앞쪽 벽 감지 범위
        float dirX = isFacingRight ? 1f : -1f;
        Collider2D gizmoCol = col != null ? col : GetComponent<Collider2D>();
        if (gizmoCol != null)
        {
            Vector3 wallOrigin = gizmoCol.bounds.center + Vector3.right * (dirX * gizmoCol.bounds.extents.x);
            Vector3 center = wallOrigin + Vector3.right * (dirX * wallCheckDistance * 0.5f);
            Vector3 size = new Vector3(0.1f + wallCheckDistance, gizmoCol.bounds.size.y * 0.6f, 0.01f);
            Gizmos.color = Color.red;
            Gizmos.DrawWireCube(center, size);
        }
    }

    #endregion
}