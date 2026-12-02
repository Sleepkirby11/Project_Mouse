using System.Collections;
using UnityEngine;

public class LightningBolt : MonoBehaviour, IBossAttackDisappearable
{
    [SerializeField] private int damage = 10;
    [SerializeField] private float stunDuration = 1f;

    public System.Action onHitPlayer;
    private string poolName;
    private EnemyStatus.EnemyElement currentElement;
    private Animator animator;
    private Collider2D boltCollider;
    private SpriteRenderer[] srs;
    private Coroutine playRoutine;
    private bool isDisposing;
    private BossProjectileTrail trailVfx;

    private void Awake()
    {
        animator = GetComponent<Animator>();
        boltCollider = GetComponent<Collider2D>();
        srs = GetComponentsInChildren<SpriteRenderer>(true);
        trailVfx = BossProjectileTrail.Attach(gameObject, BossProjectileTrail.TrailStyle.ElementalBlue, 102);
    }

    public void Initialize(string pool, Vector2 dir, EnemyStatus.EnemyElement element)
    {
        isDisposing = false;
        poolName = pool;
        currentElement = element;
        onHitPlayer = null;
        if (boltCollider != null) boltCollider.enabled = true;
        if (animator != null) animator.enabled = true;
        BossAttackDisappearHelper.ResetSpriteAlphas(srs);

        float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
        transform.rotation = Quaternion.Euler(0f, 0f, angle);

        if (trailVfx != null)
        {
            trailVfx.Configure(BossProjectileTrail.StyleFromElement(element), 102);
            trailVfx.SetActive(false, true, clearBefore: true);
            trailVfx.EmitBurst(18);
        }

        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.RGB_Lightning);
        }

        if (playRoutine != null) StopCoroutine(playRoutine);
        playRoutine = StartCoroutine(PlayAndReturn());
    }

    public void ForceDisappear()
    {
        if (isDisposing || !gameObject.activeInHierarchy) return;
        isDisposing = true;

        if (playRoutine != null)
        {
            StopCoroutine(playRoutine);
            playRoutine = null;
        }
        if (boltCollider != null) boltCollider.enabled = false;
        if (animator != null) animator.enabled = false;
        trailVfx?.SetActive(false, false);

        StartCoroutine(BossAttackDisappearHelper.FadeOutAndReturnRoutine(
            gameObject, srs, BossAttackDisappearHelper.DefaultFadeDuration, poolName));
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.CompareTag("Player"))
        {
            PlayerStatus pStatus = other.GetComponent<PlayerStatus>();
            bool playerHitEffective = pStatus == null || (!pStatus.IsInvincible && pStatus.HP > 0);
            Bounds playerBounds = other.bounds;

            IDamageable damageable = other.GetComponent<IDamageable>();
            if (playerHitEffective && currentElement == EnemyStatus.EnemyElement.Red && pStatus != null)
            {
                pStatus.SuppressNextHitParticle();
            }
            damageable?.TakeDamage(damage);

            if (playerHitEffective)
            {
                if (currentElement == EnemyStatus.EnemyElement.Red)
                {
                    float radius = Mathf.Max(playerBounds.extents.x, playerBounds.extents.y);
                    SkillHitParticles.SpawnRedPowerHit(playerBounds.center, radius);
                }
                onHitPlayer?.Invoke();
            }

            if (currentElement == EnemyStatus.EnemyElement.Blue)
            {
                if (other.TryGetComponent(out IStunnable stunnable))
                    stunnable.ApplyStun(stunDuration);
            }
        }
    }

    private IEnumerator PlayAndReturn()
    {
        animator.Play(0);
        yield return null;
        yield return new WaitForSeconds(animator.GetCurrentAnimatorStateInfo(0).length);
        PoolingManager.Instance.Return(poolName, gameObject);
    }
}