using System;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;

public class EnemyStatus : MonoBehaviour, IDamageable, IStunnable
{
    #region Settings & Variables
    public enum EnemyElement { Red, Green, Blue, None }

    [Header("적 체력 설정")]
    [SerializeField] private int maxHP = 10; // 기본 체력, 적마다 인스펙터창에서 설정
    private int currentHP;

    [Header("사망 연출 설정")]
    [SerializeField] private float dieAnimationLength = 1f; // 사망 애니메이션 길이에 맞춰 설정 
    private Animator anim;
    private bool isDeath;
    private float slowMotionTimer;

    [Header("상태 이상")]
    public bool isStunned { get; private set; }

    [Header("속성 설정")]
    [SerializeField] private EnemyElement element = EnemyElement.None;
    [SerializeField] private float weaknessMultiplier = 1.5f; // 약점 배율
    [SerializeField] private float resistMultiplier = 0.5f; // 감소 배율

    public event Action OnEnemyDeath; // 사망 시 보고 받을 리스너

    [Header("보스 설정")]
    [SerializeField] private bool isBoss = false; // 보스인지 판별
    [SerializeField] private string bossName; // 보스 이름 (미입력 시 속성에 따라 Red/Green/Blue Boss로 자동 설정)
    [SerializeField] private Color bossNameColor = Color.clear; // 보스 이름 색상 (미지정시 속성에 맞는 기본 색상 설정)

    [Header("보스 컷씬 타이밍")]
    [Tooltip("체크하면 기본 컷씬 시간(0.6 / 1.1 / 0.6초) 대신 이 보스 전용 컷씬 시간을 사용합니다.")]
    [SerializeField] private bool overrideCutsceneTiming = false;
    [Tooltip("플레이어에서 보스 위치로 카메라가 이동하며 줌인하는 시간(초)")]
    [SerializeField] private float cutscenePanToBossDuration = 0.6f;
    [Tooltip("보스 포커스 및 보스 이름 배너를 화면에 유지하는 시간(초)")]
    [SerializeField] private float cutsceneHoldOnBossDuration = 1.1f;
    [Tooltip("보스에서 플레이어 위치로 카메라가 복귀하며 레터박스가 닫히는 시간(초)")]
    [SerializeField] private float cutscenePanToPlayerDuration = 0.6f;

    public bool IsDead { get; private set; } // 사망 여부 플래그
    public bool IsBoss => isBoss;
    public string BossName => bossName;
    public Color BossNameColor => bossNameColor;
    public bool OverrideCutsceneTiming => overrideCutsceneTiming;
    public float CutscenePanToBossDuration => cutscenePanToBossDuration;
    public float CutsceneHoldOnBossDuration => cutsceneHoldOnBossDuration;
    public float CutscenePanToPlayerDuration => cutscenePanToPlayerDuration;
    public bool SuppressAutoBossBarOnStart { get; set; }

    private string effectName = "Light_Death_Effect";

    private GameObject cachedPortalVisual;
    private PlayerStatus cachedPlayer;
    private MonsterShockParticles shockParticles;
    private Coroutine stunCoroutine;
    private Coroutine flashCoroutine;
    private Animator[] cachedAnimators;
    private float[] savedAnimatorSpeeds;
    private ParryingShieldEnemy parryingShieldEnemy;
    private int lastBlockedFrame = -1;
    private int suppressHitParticleFrame = -1;
    private bool hasRestoredHP = false;
    private bool hasAwoken = false;
    public EnemyElement CurrentElement => element;
    public int CurrentHP => currentHP;
    public int MaxHP => maxHP;
    public bool HasAwoken => hasAwoken;
    public bool WasBlockedThisFrame => lastBlockedFrame == Time.frameCount;

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        hasAwoken = true;
        anim = GetComponentInChildren<Animator>();
        cachedAnimators = GetComponentsInChildren<Animator>(true);
        savedAnimatorSpeeds = new float[cachedAnimators.Length];
        for (int i = 0; i < cachedAnimators.Length; i++)
        {
            savedAnimatorSpeeds[i] = cachedAnimators[i] != null && cachedAnimators[i].speed > 0f
                ? cachedAnimators[i].speed
                : 1f;
        }
        parryingShieldEnemy = GetComponent<ParryingShieldEnemy>();
        cachedPlayer = GameObject.FindWithTag("Player")?.GetComponent<PlayerStatus>();
        if (!hasRestoredHP)
        {
            currentHP = maxHP;
        }
        isDeath = false;
        slowMotionTimer = 0.1f;

        if (isBoss)
        {
            if (string.IsNullOrEmpty(bossName))
            {
                if (gameObject.name.ToUpper().Contains("RGB"))
                {
                    bossName = "ECLIPSE";
                }
                else
                {
                    switch (element)
                    {
                        case EnemyElement.Red:
                            bossName = "Red Boss";
                            break;
                        case EnemyElement.Green:
                            bossName = "Green Boss";
                            break;
                        case EnemyElement.Blue:
                            bossName = "Blue Boss";
                            break;
                        default:
                            bossName = gameObject.name;
                            break;
                    }
                }
            }

            if (bossNameColor == Color.clear) // 텍스트 색을 따로 지정하지 않았을 시 기본값
            {
                if (gameObject.name.ToUpper().Contains("RGB"))
                {
                    bossNameColor = new Color(0.85f, 0.25f, 0.85f); // Soft Magenta
                }
                else
                {
                    switch (element)
                    {
                        case EnemyElement.Red:
                            bossNameColor = new Color(0.9f, 0.25f, 0.25f); // Soft Red
                            break;
                        case EnemyElement.Green:
                            bossNameColor = new Color(0.25f, 0.85f, 0.35f); // Soft Green
                            break;
                        case EnemyElement.Blue:
                            bossNameColor = new Color(0.25f, 0.55f, 0.95f); // Soft Blue
                            break;
                        default:
                            bossNameColor = Color.white;
                            break;
                    }
                }
            }
        }
    }
    private IEnumerator Start()
    {
        if (isBoss)
        {
            CachePortal();

            // UI.Instance가 초기화될 때까지 대기
            float elapsed = 0f;
            while (UI.Instance == null && elapsed < 1f)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            if (UI.Instance != null && !SuppressAutoBossBarOnStart)
            {
                Debug.Log($"[EnemyStatus] 보스 '{bossName}'가 활성화되었습니다. 보스 체력바를 활성화합니다. 비율: {GetHPRatio()}");
                UI.Instance.ShowBossHPBar(bossName, bossNameColor, GetHPRatio());
            }
            else if (UI.Instance == null)
            {
                Debug.LogError($"[EnemyStatus] 보스 '{bossName}'가 활성화되었지만 UI.Instance가 null입니다!");
            }
        }
    }

    void FixedUpdate()
    {
        //보스 사망 시 연출
        if (isDeath)
        {
            if (slowMotionTimer == 0.1f)
            {
                AudioManager.instance.PlayBGM(false);
                AudioManager.instance.PlaySFX(AudioManager.SFX.BossHpZero);
                DeathParticle(20);
            }
            if (!GameManager.instance.isSetting && Time.timeScale != 0.1f)
                Time.timeScale = 0.1f;


            DeathRoutine();
        }
    }

    public void SetElement(EnemyElement newElement)
    {
        element = newElement;
        Debug.Log($"{gameObject.name} 속성 변경 : {element}");
    }
    #endregion

    #region HP Getters & Utility

    public float GetHPRatio() // 보스 페이즈 판별용 체력 비율 반환
    {
        if (maxHP <= 0)
        {
            return 0f;
        }
        return (float)currentHP / maxHP;
    }

    public void RestoreFromSave(int savedHp, bool isActive, bool hasPos, Vector3 pos)
    {
        hasRestoredHP = true;
        currentHP = Mathf.Clamp(savedHp, 1, Mathf.Max(1, maxHP));
        if (hasPos)
        {
            transform.position = pos;
        }
        if (gameObject.activeSelf != isActive)
        {
            gameObject.SetActive(isActive);
        }
    }

    // 애니메이터에 특정 파라미터가 등록되어 있는지 체크하는 안전 장치 함수
    private bool HasParameter(string paramName)
    {
        if (anim == null || anim.runtimeAnimatorController == null)
        {
            return false;
        }
        foreach (AnimatorControllerParameter param in anim.parameters)
        {
            if (param.name == paramName)
            {
                return true;
            }
        }
        return false;
    }

    #endregion

    #region Damage & Healing Logic

    public void SuppressNextHitParticle()
    {
        suppressHitParticleFrame = Time.frameCount;
    }

    public void TakeDamage(int damage) // IDamageable 인터페이스 구현
    {
        bool suppressHitParticle = suppressHitParticleFrame == Time.frameCount;
        suppressHitParticleFrame = -1;

        if (currentHP <= 0) // 이미 사망한 적은 추가 피해 없음
        {
            return;
        }

        IHitReaction hitReaction = GetComponent<IHitReaction>();

        if (hitReaction != null)
        {
            // 피격 직전 데미지 경감/무효 조건 체크 (예: 방패병 패링 등)
            bool blocked = hitReaction.OnBeforeTakeDamage(this, damage);

            if (blocked)
            {
                lastBlockedFrame = Time.frameCount;
                return;
            }
        }
        damage = ApplyElementalDamage(damage);
        CameraShake.instance.Impulse();

        // 피격 효과음 재생
        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.EnemyHurt);
        }
        if (!suppressHitParticle)
        {
            PlayerStatus.Stance hitStance = PlayerStatus.Stance.White;
            if (Player.instance != null && Player.instance.status != null)
            {
                hitStance = Player.instance.status.currentStance;
            }
            else if (cachedPlayer != null)
            {
                hitStance = cachedPlayer.currentStance;
            }
            EnemyHitParticles.Play(transform, hitStance);
        }

        bool willSurvive = currentHP - damage > 0;
        if (anim != null && willSurvive)
        {
            if (HasParameter("Hurt"))
            {
                anim.SetTrigger("Hurt");
            }
            else
            {
                if (flashCoroutine != null)
                {
                    StopCoroutine(flashCoroutine);
                }
                flashCoroutine = StartCoroutine(FlashRoutine()); // Hurt 애니메이션이 없으면 메테리얼 깜빡임으로 대체
            }
        }

        currentHP -= damage;
        SaveManager.MarkDirty();
        Debug.Log($"{gameObject.name}이 피해를 {damage}만큼 입음. 남은 HP : {currentHP}/{maxHP}");

        if (isBoss && UI.Instance != null)
        {
            Debug.Log($"[EnemyStatus] 보스 '{gameObject.name}' 피격. 체력바 갱신: {currentHP}/{maxHP}");
            UI.Instance.UpdateBossHPBar(currentHP, maxHP);
        }

        if (hitReaction != null)
        {
            hitReaction.OnAfterTakeDamage(this, damage);
        }

        if (currentHP <= 0)
        {
            if (isBoss)
            {
                if (!isDeath)
                {
                    isDeath = true;
                    StartBossDeathSequence();
                }
            }
            else
            {
                Die();
            }
        }
    }
    private int ApplyElementalDamage(int damage)
    {
        if (cachedPlayer == null) return damage;
        PlayerStatus.Stance stance = cachedPlayer.currentStance;

        bool isWeakness =
            (element == EnemyElement.Green && stance == PlayerStatus.Stance.Red) ||
            (element == EnemyElement.Blue && stance == PlayerStatus.Stance.Green) ||
            (element == EnemyElement.Red && stance == PlayerStatus.Stance.Blue);

        bool isResist =
         (element == EnemyElement.Red && stance == PlayerStatus.Stance.Green) ||
         (element == EnemyElement.Green && stance == PlayerStatus.Stance.Blue) ||
         (element == EnemyElement.Blue && stance == PlayerStatus.Stance.Red);

        if (isWeakness)
        {
            Debug.Log($"[EnemyStatus] 약점! {damage} → {Mathf.RoundToInt(damage * weaknessMultiplier)}");
            return Mathf.RoundToInt(damage * weaknessMultiplier);
        }
        if (isResist)
        {
            Debug.Log($"[EnemyStatus] 저항! {damage} → {Mathf.RoundToInt(damage * resistMultiplier)}");
            return Mathf.RoundToInt(damage * resistMultiplier);
        }

        return damage;
    }
    public void Heal(int amount)
    {
        if (currentHP <= 0)
        {
            return; // 이미 죽은 적은 회복 불가
        }
        currentHP = Mathf.Min(currentHP + amount, maxHP);
        SaveManager.MarkDirty();

        if (isBoss && UI.Instance != null)
        {
            Debug.Log($"[EnemyStatus] 보스 '{gameObject.name}' 회복. 체력바 갱신: {currentHP}/{maxHP}");
            UI.Instance.UpdateBossHPBar(currentHP, maxHP);
        }
    }

    #endregion

    #region Stun Logic

    public void ApplyStun(float duration)
    {
        if (isBoss || currentHP <= 0 || isStunned)
        {
            return;
        }

        // 패링 성공/카운터 중이거나 직전 프레임에 공격을 막아낸 경우 스턴 무시
        if (lastBlockedFrame == Time.frameCount ||
            (parryingShieldEnemy != null && parryingShieldEnemy.IsStunImmune))
        {
            return;
        }

        stunCoroutine = StartCoroutine(StunRoutine(duration));
    }

    private IEnumerator StunRoutine(float duration)
    {
        isStunned = true;
        SetAnimatorsPaused(true);

        if (shockParticles == null)
        {
            shockParticles = MonsterShockParticles.GetOrCreate(this);
        }
        shockParticles?.PlayShock();

        yield return new WaitForSeconds(duration);

        isStunned = false;
        stunCoroutine = null;
        SetAnimatorsPaused(false);
        shockParticles?.StopShock(clearImmediately: false);
    }

    private void ClearStunState(bool clearVfxImmediately)
    {
        if (stunCoroutine != null)
        {
            StopCoroutine(stunCoroutine);
            stunCoroutine = null;
        }
        isStunned = false;
        SetAnimatorsPaused(false);
        shockParticles?.StopShock(clearImmediately: clearVfxImmediately);
    }

    private void SetAnimatorsPaused(bool paused)
    {
        if (cachedAnimators == null) return;

        for (int i = 0; i < cachedAnimators.Length; i++)
        {
            Animator animator = cachedAnimators[i];
            if (animator == null) continue;

            if (paused)
            {
                if (animator.speed > 0f)
                {
                    savedAnimatorSpeeds[i] = animator.speed;
                }
                animator.speed = 0f;
            }
            else
            {
                animator.speed = savedAnimatorSpeeds != null && i < savedAnimatorSpeeds.Length && savedAnimatorSpeeds[i] > 0f
                    ? savedAnimatorSpeeds[i]
                    : 1f;
            }
        }
    }

    private void OnDisable()
    {
        ClearStunState(clearVfxImmediately: true);
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }
        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>(true);
        if (sr != null)
        {
            sr.enabled = true;
        }
    }

    public void ResetForPool()
    {
        ClearStunState(clearVfxImmediately: true);
        if (flashCoroutine != null)
        {
            StopCoroutine(flashCoroutine);
            flashCoroutine = null;
        }

        currentHP = maxHP;
        IsDead = false;
        isDeath = false;
        slowMotionTimer = 0.1f;
        lastBlockedFrame = -1;
        suppressHitParticleFrame = -1;

        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>(true);
        if (sr != null)
        {
            sr.enabled = true;
        }
    }

    #endregion

    #region Death Sequence 

    private void DeathRoutine()
    {
        if (!GameManager.instance.isSetting)
        {
            slowMotionTimer -= Time.fixedDeltaTime;
            if (slowMotionTimer <= 0)
            {
                isDeath = false;
                Time.timeScale = 1f;
                Die();
                slowMotionTimer = 0.1f;
            }
        }
    }

    private void DeathParticle(int amount)
    {
        GameObject effect = PoolingManager.Instance.Get(effectName, this.transform.position, this.transform.rotation);
        effect.gameObject.transform.localScale = new Vector3(amount, amount, amount);

        Color currentColor;
        currentColor = Color.white;
        switch (Player.instance.status.currentStance)
        {
            case PlayerStatus.Stance.White:
                currentColor = Color.white;
                break;
            case PlayerStatus.Stance.Red:
                currentColor = Color.red;
                break;
            case PlayerStatus.Stance.Green:
                currentColor = Color.green;
                break;
            case PlayerStatus.Stance.Blue:
                currentColor = Color.blue;
                break;
        }
        effect.GetComponent<SpriteRenderer>().color = currentColor;
    }

    private void Die()
    {
        // 정령 오브젝트는 자폭 처리되므로 여기서 일반 사망 로직 진행 안 함
        if (GetComponent<BossSpirit>() != null)
        {
            return;
        }

        if (!isBoss)
        {
            ClearStunState(clearVfxImmediately: true);
            IsDead = true; // 사망 상태 설정
            SaveManager.NotifyEnemyDied(this);
            OnEnemyDeath?.Invoke(); // 사망 이벤트 발행
        }

        if (isBoss)
        {

            // 레드 보스 사망 효과음 재생
            if (GetComponent<RedBossAttack>() != null)
            {
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySFX(AudioManager.SFX.RedBossDie);
                }
            }

            // 블루 보스 사망 효과음 재생
            if (GetComponent<BossController>() != null)
            {
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySFX(AudioManager.SFX.BlueBossDie);
                }
            }

            if (UI.Instance != null)
            {
                UI.Instance.HideBossHPBar();
            }
            if (cachedPortalVisual != null) // 포탈 활성화
            {
                cachedPortalVisual.SetActive(true);
            }
        }

        bool waitForDeathClip = false;
        if (anim != null)
        {
            if (HasParameter("Death"))
            {
                if (HasParameter("Hurt"))
                {
                    anim.ResetTrigger("Hurt");
                }
                anim.SetTrigger("Death");
                waitForDeathClip = true;
            }
            else
            {
                StartCoroutine(FadeRoutine()); // Death 애니메이션이 없으면 페이드 아웃으로 대체
            }
        }

        if (!isBoss)
        {
            DeathParticle(5);
            if (TryGetComponent(out Collider2D col))
            {
                col.enabled = false;
            }

            if (TryGetComponent(out Rigidbody2D rb))
            {
                rb.linearVelocity = Vector2.zero;
                rb.bodyType = RigidbodyType2D.Kinematic;
            }

            // 본인을 제외한 모든 스크립트 비활성화
            MonoBehaviour[] scripts = GetComponents<MonoBehaviour>();
            foreach (MonoBehaviour script in scripts)
            {
                if (script != null && script != this)
                {
                    script.enabled = false;
                }
            }
        }

        if (waitForDeathClip)
        {
            StartCoroutine(DestroyAfterDeathAnimationRoutine());
        }
        else
        {
            Destroy(gameObject, dieAnimationLength); // 페이드 아웃 대기 후 파괴
        }
    }

    private IEnumerator DestroyAfterDeathAnimationRoutine()
    {
        if (anim == null)
        {
            Destroy(gameObject, dieAnimationLength);
            yield break;
        }

        int initialStateHash = anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
        bool enteredDeathState = false;
        int deathStateHash = 0;
        float elapsed = 0f;
        float entryTimeout = Mathf.Max(dieAnimationLength, 0.1f);
        float maxFallbackTimeout = Mathf.Max(entryTimeout, 5f);

        while (true)
        {
            yield return null;
            elapsed += Time.deltaTime;

            if (anim == null)
            {
                break;
            }

            AnimatorStateInfo current = anim.GetCurrentAnimatorStateInfo(0);
            bool inTransition = anim.IsInTransition(0);

            if (!enteredDeathState)
            {
                if (!inTransition && current.fullPathHash != initialStateHash && !IsNonDeathFallbackState(current))
                {
                    enteredDeathState = true;
                    deathStateHash = current.fullPathHash;
                    if (current.normalizedTime >= 1f)
                    {
                        break;
                    }
                }
                else if (elapsed >= entryTimeout)
                {
                    break;
                }
            }
            else
            {
                if (inTransition || current.fullPathHash != deathStateHash || current.normalizedTime >= 1f || elapsed >= maxFallbackTimeout)
                {
                    break;
                }
            }
        }

        Destroy(gameObject);
    }

    private static bool IsNonDeathFallbackState(AnimatorStateInfo state)
    {
        return state.IsName("Idle") || state.IsName("idle")
            || state.IsName("Walk") || state.IsName("Move")
            || state.IsName("Hurt") || state.IsName("Backstep")
            || state.IsName("Attack") || state.IsName("Attack1");
    }

    private void StartBossDeathSequence()
    {
        IsDead = true; // 즉시 사망 처리
        SaveManager.NotifyBossDefeated(this);

        // 사망 이벤트 즉시 발행 (보스 행동 정지 및 코루틴 정지)
        OnEnemyDeath?.Invoke();

        // 피격 판정 차단
        if (TryGetComponent(out Collider2D col))
        {
            col.enabled = false;
        }

        // 물리 및 속도 초기화 (순간이동/이동 방지)
        if (TryGetComponent(out Rigidbody2D rb))
        {
            rb.linearVelocity = Vector2.zero;
            rb.bodyType = RigidbodyType2D.Kinematic;
        }

        // 스크립트 모두 비활성화
        MonoBehaviour[] scripts = GetComponents<MonoBehaviour>();
        foreach (MonoBehaviour script in scripts)
        {
            if (script != null && script != this && !(script is BossDeathEvent))
            {
                script.enabled = false;
            }
        }

        // 필드에 생성된 보스의 오브젝트들을 비활성화
        ClearBossProjectiles();
    }

    private void SafeDeactivate<T>() where T : Component
    {
        try
        {
            if (PoolingManager.Instance != null)
            {
                PoolingManager.Instance.ReturnActiveObjectsOfType<T>();
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[EnemyStatus] Error clearing {typeof(T).Name}: {ex.Message}");
        }
    }

    public void ClearBossProjectiles()
    {
        // Red Boss 패턴 제거
        SafeDeactivate<FireArrow>();
        SafeDeactivate<MagicOrb>();
        SafeDeactivate<Meteor>();
        SafeDeactivate<LaserCross>();
        SafeDeactivate<RedBossClone>();

        // Green Boss 패턴 제거
        SafeDeactivate<Bird>();
        SafeDeactivate<Wind>();
        SafeDeactivate<Frog>();
        SafeDeactivate<FlowerTrap>();

        // Blue Boss 패턴 제거
        SafeDeactivate<BlueLaser>();
        SafeDeactivate<WaterSpout>();
        SafeDeactivate<BlueBossWarningLine>();

        // RGB Boss 패턴 제거
        BossAttackDisappearHelper.ClearRgbBossFieldAttacks(includeFinalPhase: true);
    }
    private void CachePortal()
    {
        GameObject portalParent = GameObject.FindWithTag("Portal");

        if (portalParent != null)
        {
            if (portalParent.transform.childCount > 0)
            {
                cachedPortalVisual = portalParent.transform.GetChild(0).gameObject;
            }
        }
        else
        {
            Debug.LogWarning("Portal 태그 없음");
        }
    }

    #endregion

    #region VFX Routines

    private IEnumerator FlashRoutine()
    {
        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>();
        if (sr == null)
        {
            yield break;
        }

        for (int i = 0; i < 3; i++)
        {
            sr.enabled = false;
            yield return new WaitForSeconds(0.05f);
            sr.enabled = true;
            yield return new WaitForSeconds(0.05f);
        }

        sr.enabled = true;
        flashCoroutine = null;
    }

    private IEnumerator FadeRoutine()
    {
        SpriteRenderer sr = GetComponentInChildren<SpriteRenderer>();
        if (sr == null)
        {
            yield break;
        }

        float elapsed = 0f;
        Color original = sr.color;

        while (elapsed < dieAnimationLength)
        {
            elapsed += Time.deltaTime;
            float alpha = Mathf.Lerp(1f, 0f, elapsed / dieAnimationLength);
            sr.color = new Color(original.r, original.g, original.b, alpha);
            yield return null;
        }
    }

    #endregion
}