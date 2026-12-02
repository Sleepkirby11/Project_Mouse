using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using static UnityEngine.GraphicsBuffer;


/*
 * class Player: 플레이어의 기본 시스템
 * 플레이어의 이동, 점프, 체력 등을 구현
 * 이동 방향에 따라 sprite 반전
 * 점프: 이단 점프 가능, 땅을 밟으면 카운트 초기화
 * 키 입력 시간에 따라 점프 높이 조절 가능
 * 이동은 linearVelocity
 * 공격, 스킬은 Cursor에서
 * 발판 생성은 groundCursor
 * 스킬 발동 여부는 함수에서 구분
 * 
 */
public class Player : MonoBehaviour
{
    public static Player instance;
    [HideInInspector] public PlayerStatus status;

    public GameObject cam;

    [Header("공격")]
    public GameObject cursorObject;
    [HideInInspector] public Paint cursor;

    [Header("발판")]
    public GameObject groundLine;
    [HideInInspector] public Paint groundCursor;

    [Header("공격 표시 커서")]
    public GameObject attackCursor;

    [Header("캔버스")]
    public GameObject canvas;
    public GameObject settingPanel;
    public GameObject BlackBG;


    //유니티 컴포넌트
    [HideInInspector] public Rigidbody2D rigid;
    BoxCollider2D col;
    [HideInInspector] public Animator anim;
    SpriteRenderer sprite;
    LineRenderer dashLine;
    [HideInInspector] public ParticleSystem particle;
    private PlayerSkillParticles skillParticles;
    private PlayerInput playerInput;

    //이동값 변수
    [HideInInspector] public float speed;
    [HideInInspector] public Vector2 inputVec;
    [HideInInspector] public bool isCanMove;

    //점프 횟수
    public int jumpCount;

    //대시 준비 여부
    [HideInInspector] public bool isDashReady;
    public GameObject dashParticle;

    private bool isChargeInk;
    private bool isChargeSpecial;

    // 발소리 타이머 관련 변수
    private float footstepTimer;
    [SerializeField] private float footstepInterval = 0.35f;

    //가이드라인
    public GameObject guideLine;

    //마우스
    [HideInInspector] public Transform mouse;
    Vector2 mouseDist;
    public float maxDist;
    public bool isSkill;

    [HideInInspector] public IInteractable interactable;

    public bool IsFacingRight => sprite == null || !sprite.flipX;
    public Vector3 LastGroundedPosition { get; private set; }
    public bool HasLastGroundedPosition { get; private set; }
    public float ColliderHalfHeight => col != null ? (col.size.y * 0.5f * Mathf.Abs(transform.lossyScale.y)) : 0.9f;

    float usedInk;

    //씬 이동 시 초기화 방지
    void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
            if (cursorObject != null)
                DontDestroyOnLoad(cursorObject);
            if (groundLine != null)
                DontDestroyOnLoad(groundLine);
            if (attackCursor != null)
                DontDestroyOnLoad(attackCursor);
            if (cam != null)
                DontDestroyOnLoad(cam);
            if (canvas != null)
                DontDestroyOnLoad(canvas);
        }
        else
        {
            if (cursorObject != null) Destroy(cursorObject);
            if (groundLine != null) Destroy(groundLine);
            if (attackCursor != null) Destroy(attackCursor);
            if (cam != null) Destroy(cam);
            if (canvas != null) Destroy(canvas);

            Destroy(gameObject);
            return;
        }

        status = GetComponent<PlayerStatus>();
        rigid = GetComponent<Rigidbody2D>();
        col = GetComponent<BoxCollider2D>();
        anim = GetComponentInChildren<Animator>();
        sprite = GetComponentInChildren<SpriteRenderer>();
        dashLine = GetComponentInChildren<LineRenderer>();
        particle = GetComponentInChildren<ParticleSystem>();
        playerInput = GetComponent<PlayerInput>();
        KeyBindingManager.ApplyTo(playerInput);

        skillParticles = GetComponent<PlayerSkillParticles>();
        if (skillParticles == null)
        {
            skillParticles = gameObject.AddComponent<PlayerSkillParticles>();
        }
        skillParticles.Initialize(particle);

        attackCursor.GetComponent<AttackCursor>().target = transform;
        cursor = cursorObject.GetComponent<Paint>();
        groundCursor = groundLine.GetComponent<Paint>();
    }

    private void OnDestroy()
    {
        if (instance == this)
        {
            instance = null;
        }
    }

    //초기화
    private void Start()
    {
        jumpCount = 0;
        speed = status.speed;
        mouse = attackCursor.gameObject.transform;

        isSkill = false;
        isDashReady = false;
        LastGroundedPosition = transform.position;
        HasLastGroundedPosition = true;
    }


    private void FixedUpdate()
    {
        if (IsGrounded() && !BossIntroCutscene.IsPlaying)
        {
            LastGroundedPosition = transform.position;
            HasLastGroundedPosition = true;
        }

        //linearVelocity 기반 이동
        if (isCanMove && status.CanMove) //status 스크립트에서 움직임 가능 여부 받아오게 수정
        {
            Move();
            if (anim != null && !status.IsKnockbacked && !status.IsBound)
            {
                anim.SetBool("IsWalk", Mathf.Abs(inputVec.x) > 0.01f);
            }
        }
        else if(!isCanMove && status.CanMove)
        {
            if(rigid.linearVelocityX < speed
            && rigid.linearVelocityX > -speed)
                isCanMove = true;
        }
        else if (!status.CanMove && !status.IsPossessed && !status.IsKnockbacked && !status.IsBound)
        {
            rigid.linearVelocityX = 0;
        }
        if (cursor.isMove == true)
            Attack(cursor);
        if (groundCursor.isMove == true)
            Attack(groundCursor);

        if (isDashReady && jumpCount == 1)
            DashLine();
        GroundCheck();

        // 발소리 처리
        if (isCanMove && status.CanMove && anim.GetBool("IsWalk") && jumpCount == 2 && Mathf.Abs(rigid.linearVelocityX) > 0.1f)
        {
            footstepTimer += Time.fixedDeltaTime;
            if (footstepTimer >= footstepInterval)
            {
                footstepTimer = 0f;
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySFX(AudioManager.SFX.PlayerWalk);
                }
            }
        }
        else
        {
            footstepTimer = footstepInterval;
        }
    }

    public void SetFacingRight(bool facingRight)
    {
        if (sprite != null)
        {
            sprite.flipX = !facingRight;
        }
    }

    public void SpriteFlip()
    {
        //플레이어 이동 방향에 따른 스프라이트 반전
        if (rigid.linearVelocityX > 0)
        {
            sprite.flipX = false;
        }
        else if (rigid.linearVelocityX < 0)
        {
            sprite.flipX = true;
        }
    }

    //스프라이트 Order 변경
    public void SpriteOrder(int order)
    {
        sprite.sortingOrder = order;
    }

    //Dash 방향 미리보기 표시
    public void DashLine()
    {
        dashLine.enabled = isDashReady;
        if (jumpCount != 1)
        {
            dashLine.enabled = false;
            return;
        }
        if (isDashReady)
        {
            Vector3[] positions = new Vector3[2];
            positions[0] = transform.position;
            positions[1] = mouse.position;
            dashLine.SetPositions(positions);
        }
    }

    public bool IsGrounded()
    {
        if (col == null) return false;
        return Physics2D.BoxCast
            (transform.position, col.size, 0f, Vector2.down, 0.25f, LayerMask.GetMask("Ground", "PlayerGround"));
    }

    //착지 판정 검사
    void GroundCheck()
    {
        if (status.IsBound || status.IsStunned || status.IsPossessed) return;

        bool isGround = IsGrounded();

        if (!status.CanMove)
        {
            if (isGround)
            {
                anim.SetBool("IsFalling", false);
            }
            else if (!anim.GetBool("IsJump"))
            {
                anim.SetBool("IsFalling", true);
            }
            return;
        }

        //낙하중 + BoxCast로 착지 판정 검사
        if (rigid.linearVelocityY <= 0)
        {
            if (isGround)
            {
                //이동 가능 + input 값 이어서 받기
                if (!status.IsKnockbacked)
                    rigid.linearVelocityX = inputVec.x;
                jumpCount = 2;
                isCanMove = true;
                JumpAnimUpdate(false);
                anim.SetBool("IsFalling", false);
                DashParticleEnd();
                DashLine();
                return;
            }
            else if (jumpCount == 2) //Falling 상태 중 점프 카운트 조정
            {
                jumpCount = 1;
                JumpAnimUpdate(false);
                anim.SetBool("IsFalling", true);
                return;
            }

            JumpAnimUpdate(false);
            anim.SetBool("IsFalling", true);
        }
        else if (!isGround && !anim.GetBool("IsJump"))
        {
            // 피격 등으로 IsJump가 꺼진 채 상승 중일 때도 히트 모션 종료 직후 바로 PlayerDown으로 연결
            anim.SetBool("IsFalling", true);
        }
    }

    //매개변수 상태와 무적 판정에 따른 Animation 전환
    public void JumpAnimUpdate(bool isUpdate)
    {
        if (!status.IsInvincible)
        {
            anim.SetBool("IsJump", isUpdate);
        }
    }


    //잉크 소모량 계산 및 공격 발동
    void Attack(Paint cursor)
    {
        bool isGround = (cursor == groundCursor);
        bool isSkillAttack = !isGround && isSkill;

        if (cursor.isMove && usedInk != cursor.lastLength)
        {
            float costScale = status.drawInkCostMultiplier;

            // 우클릭(발판) / 좌클릭 스킬 / 좌클릭 일반 공격을 명확히 분리
            if (isGround)
                status.specialInk -= cursor.lastLength * costScale;
            else if (isSkillAttack)
                status.specialInk -= cursor.lastLength * 0.25f * costScale;
            else
                status.ink -= cursor.lastLength * costScale;

            InkUIUpdate();
            usedInk = 0;
            cursor.lastLength = 0;
        }

        if (isGround || isSkillAttack)
        {
            if (status.specialInk <= 0)
            {
                status.specialInk = 0;
                ActiveAttack(cursor);
                return;
            }
        }
        else
        {
            if (status.ink <= 0)
            {
                status.ink = 0;
                ActiveAttack(cursor);
                return;
            }
        }
    }

    //매개변수 상태에 따른 particle, isSkill 변환
    public void SkillBool(bool Skill)
    {
        isSkill = Skill;
        RefreshSkillParticle(playActivationBurst: Skill);
    }

    public void RefreshSkillParticle(bool playActivationBurst = false)
    {
        if (skillParticles == null || status == null) return;
        skillParticles.Refresh(isSkill, status.currentStance, playActivationBurst);
    }

    public void ResetSkillParticle()
    {
        if (skillParticles == null) return;
        skillParticles.ResetParticles();
    }

    //공격 발동
    public void ActiveAttack(Paint cursor)
    {
        if(cursor == this.cursor && !cursor.isMove || 
        cursor == groundCursor && !cursor.isMove)
        {
            return;
        }

        bool isGroundCursor = (cursor == groundCursor) || cursor.gameObject.CompareTag("Ground");

        //발동, Collider 입히기
        cursor.isMove = false;
        cursor.lifeTime = 0.5f;
        cursor.isSkill = !isGroundCursor && isSkill;

        //isTrigger = 여기선 공격인가에 대한 여부
        if (cursor.gameObject.GetComponent<EdgeCollider2D>().isTrigger == true)
        {
            DamageCalculate(cursor);
        }

        cursor.SetColliderPointsFromTrail();


        //후처리 (스킬은 좌클릭 공격 선을 발동했을 때만 소모)
        if (!isGroundCursor && isSkill)
        {
            status.currentCoolTime = 0;
            SkillBool(false);
            StatusImage.instance.ChangeImage((int)status.currentStance, isSkill);
        }
    }

    //공격 | 스킬의 대미지 계산 함수
    void DamageCalculate(Paint cursor)
    {
        float nowDamage = status.damage;
        float calculateNum = 1f;
        float inkBonus;
        if (isSkill)
        {
            Debug.Log("스킬 발동");
            if (status.currentStance == PlayerStatus.Stance.Red)
            {
                calculateNum += 1;
            }
            //잉크 소모량에 비례한 공격 보너스 계산
            inkBonus = status.specialInk / status.maxSpecialInk;
            switch (inkBonus)
            {
                case float f when f <= 1f && f > 0.8f:    //ink 잔여량 100%
                    inkBonus = 0.1f;
                    break;
                case float f when f <= 0.8f && f > 0.6f:
                    inkBonus = 0.2f;
                    break;
                case float f when f <= 0.6f && f > 0.4f:
                    inkBonus = 0.35f;
                    break;
                case float f when f <= 0.4f && f > 0.2f:
                    inkBonus = 0.5f;
                    break;
                case float f when f <= 0.2f && f > 0:
                    inkBonus = 0.7f;
                    break;
                case float f when f <= 0:
                    inkBonus = 1;
                    break;
            }
            calculateNum += inkBonus;
            nowDamage = nowDamage * calculateNum;
        }
        cursor.damage = (int)nowDamage;
    }

    //외부 참조가 가능하게 한 선 그리기 및 행동 캔슬
    public void CancleCursor()
    {
        if (cursor.isMove == true)
            ActiveAttack(cursor);
        if (groundCursor.isMove == true)
            ActiveAttack(groundCursor);
        dashLine.enabled = false;
        isDashReady = false;

        if (UI.Instance != null)
        {
            UI.Instance.ActivePal(false);
        }
    }

    //Ink UI를 업데이트하는 함수
    public void InkUIUpdate()
    {
        if (UI.Instance != null)
        {
            UI.Instance.UpdateInkBar();
            UI.Instance.UpdateSpedialInkBar();
        }
    }


    //이동 함수
    void Move()
    {
        if (status.IsKnockbacked) return;
        if (status.IsBound) return;

        rigid.linearVelocityX = inputVec.x;
        SpriteFlip();
    }

    public void CloseSetting()
    {
        inputVec = Vector2.zero;
        anim.SetBool("IsWalk", false);
        CancleCursor();
        if (canvas != null)
        {
            GameStarting gameStarting = canvas.GetComponent<GameStarting>();
            if (gameStarting != null)
            {
                if (gameStarting.licensePanel != null) gameStarting.licensePanel.SetActive(false);
                if (gameStarting.GuidePanel != null) gameStarting.GuidePanel.SetActive(false);
            }
        }
    }

    //넉백 상태 종료 후 처리 함수
    public void OnKnockbackEnd()
    {
        SyncMoveInput();
    }

    public void SyncMoveInput()
    {
        // 인풋 시스템에서 현재 이동 입력 값을 직접 읽어옴 (WASD, 방향키, 패드 등 모두 지원)
        if (playerInput != null)
        {
            var moveAction = playerInput.actions["Move"];
            if (moveAction != null)
            {
                Vector2 moveVal = moveAction.ReadValue<Vector2>();
                inputVec.x = moveVal.x * speed;
            }
        }
        else
        {
            // 현재 키가 눌려있으면 그 값 그대로 복원, 안눌려있으면 0 (폴백, 사용자 키 설정 반영)
            inputVec.x = (KeyBindingManager.IsPressed(KeyBindSlot.MoveRight) ? speed : 0)
                + (KeyBindingManager.IsPressed(KeyBindSlot.MoveLeft) ? -speed : 0);
        }

        if (sprite != null)
        {
            if (inputVec.x > 0)
            {
                sprite.flipX = false;
            }
            else if (inputVec.x < 0)
            {
                sprite.flipX = true;
            }
        }

        if (anim != null && status != null && status.CanMove)
        {
            anim.SetBool("IsWalk", Mathf.Abs(inputVec.x) > 0.01f);
        }
    }

    public void ResetStateOnSceneLoad()
    {
        isCanMove = true;
        jumpCount = 2;
        isDashReady = false;
        isSkill = false;
        DashLine();

        if (dashParticle != null)
        {
            DashParticleEnd();
            dashParticle.SetActive(false);
        }

        if (cursor != null) cursor.isMove = false;
        if (groundCursor != null) groundCursor.isMove = false;
        if (UI.Instance != null) UI.Instance.ActivePal(false);

        if (anim != null)
        {
            anim.ResetTrigger("Hit");
            anim.ResetTrigger("Dead");
            anim.SetBool("IsJump", false);
            anim.SetBool("IsFalling", false);
            anim.SetBool("IsWalk", false);
        }

        SyncMoveInput();
    }


    //점프 후 착지 판정 보완
    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (!status.CanMove) //추가함
        {
            return;
        }

        if (collision.gameObject.CompareTag("Ground"))
        {
            foreach (ContactPoint2D contact in collision.contacts)
            {
                if (contact.normal.y > 0.5f) //접촉 지점의 노멀 벡터가 위쪽을 향할 때만 착지 판정
                {
                    anim.SetBool("IsFalling", false);
                    anim.SetBool("IsJump", false);
                    DashParticleEnd();

                    //이동 가능 + input 값 이어서 받기
                    if (!status.IsKnockbacked)
                        rigid.linearVelocityX = inputVec.x;
                    SpriteFlip();
                    if (jumpCount < 2)
                    {
                        jumpCount = 2;
                    }
                    isCanMove = true;
                    DashLine();
                    break;
                }
            }
        }
    }

    void DashParticleEnd()
    {
        var main = dashParticle.GetComponent<ParticleSystem>().main;
        main.loop = false;
        if(dashParticle.GetComponentInChildren<TrailRenderer>()is TrailRenderer trail)
        {
            trail.gameObject.SetActive(false);
        }
    }

    //레버 상호작용 감지
    void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.transform.parent != null)
        {
            GameObject parentObj = collision.transform.parent.gameObject;

            if (parentObj.CompareTag("Interactable"))
            {
                interactable = parentObj.GetComponent<IInteractable>();
            }
        }
    }

    void OnTriggerExit2D(Collider2D collision)
    {
        if (collision.transform.parent != null)
        {
            GameObject parentObj = collision.transform.parent.gameObject;

            if (parentObj.CompareTag("Interactable"))
            {
                interactable = null;
            }
        }
    }
}
