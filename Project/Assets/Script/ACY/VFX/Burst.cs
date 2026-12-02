using UnityEngine;

public class Burst : MonoBehaviour, IBossAttackDisappearable
{
    [Header("대미지 설정")]
    [SerializeField] private int explosionDamage = 10;

    private string myPoolName;
    private Collider2D burstCollider;
    private Animator anim;
    private SpriteRenderer[] srs;
    private bool isDisposing;

    private void Awake()
    {
        burstCollider = GetComponent<Collider2D>();
        anim = GetComponentInChildren<Animator>();
        srs = GetComponentsInChildren<SpriteRenderer>(true);
    }

    private void OnEnable()
    {
        isDisposing = false;
        if (burstCollider != null) burstCollider.enabled = true;
        if (anim != null) anim.enabled = true;
        BossAttackDisappearHelper.ResetSpriteAlphas(srs);

        // 오브젝트 풀 생성 시(초기화) 사운드 재생 방지
        if (transform.parent != null && transform.parent.GetComponent<PoolingManager>() != null)
        {
            return;
        }

        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.RGB_explosion);
        }
    }

    public void InitializeBurst(string poolName)
    {
        myPoolName = poolName;
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Player"))
        {
            PlayerStatus pStatus = collision.GetComponent<PlayerStatus>();
            bool playerHitEffective = pStatus == null || (!pStatus.IsInvincible && pStatus.HP > 0);
            Bounds playerBounds = collision.bounds;

            IDamageable damageable = collision.GetComponent<IDamageable>();
            if (damageable != null)
            {
                if (playerHitEffective && pStatus != null)
                {
                    pStatus.SuppressNextHitParticle();
                }
                damageable.TakeDamage(explosionDamage);
            }

            if (playerHitEffective)
            {
                float radius = Mathf.Max(playerBounds.extents.x, playerBounds.extents.y);
                SkillHitParticles.SpawnRedPowerHit(playerBounds.center, radius);
            }
        }
    }

    public void ForceDisappear()
    {
        if (isDisposing || !gameObject.activeInHierarchy) return;
        isDisposing = true;

        if (burstCollider != null) burstCollider.enabled = false;
        if (anim != null) anim.enabled = false;

        StartCoroutine(BossAttackDisappearHelper.FadeOutAndReturnRoutine(
            gameObject, srs, BossAttackDisappearHelper.DefaultFadeDuration, myPoolName));
    }

    // 애니메이션 맨 마지막 프레임에 이벤트로 등록
    public void ReturnToPoolEvent()
    {
        PoolingManager.Instance.Return(myPoolName, gameObject);
    }
}
