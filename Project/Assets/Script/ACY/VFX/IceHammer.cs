using System.Collections;
using UnityEngine;

public class IceHammer : MonoBehaviour, IDamageable, IBossAttackDisappearable
{
    #region Inspector Fields
    [Header("Ice Spawn")]
    [SerializeField] private float iceSpacing = 1.5f; // 얼음 기둥 간격
    [SerializeField] private int iceCount = 5; // 얼음 생성 개수
    [SerializeField] private Vector2 iceOffset; // 생성 위치 오프셋

    [Header("Hitbox Setup")]
    [SerializeField] private Collider2D hammerHitbox; // 타격 판정 콜라이더 (플레이어가 닿는 영역)
    [SerializeField] private float fadeDuration = 0.5f; // 페이드아웃 지속 시간

    [Header("Player Collision Setup")]
    [SerializeField] private float stunDuration = 0.5f; // 스턴 지속 시간
    [SerializeField] private Vector2 knockbackForce = new Vector2(15f, 5f); // 오른쪽 밀어내기 힘

    [Header("Pool Settings")]
    [SerializeField] private string poolKey = "IceHammer";
    [SerializeField] private string icePoolKey = "Ice";
    #endregion

    #region Private Fields
    private bool destroyed;
    private PlayerStatus player;
    private Animator anim;
    private SpriteRenderer[] srs;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        player = GameObject.FindWithTag("Player")?.GetComponent<PlayerStatus>();
        anim = GetComponentInChildren<Animator>();
        srs = GetComponentsInChildren<SpriteRenderer>();
        if (hammerHitbox == null)
        {
            hammerHitbox = GetComponentInChildren<Collider2D>();
        }
    }

    private void OnEnable()
    {
        destroyed = false;
        srs = GetComponentsInChildren<SpriteRenderer>();

        if (hammerHitbox != null)
        {
            hammerHitbox.enabled = true;
        }
        if (anim != null) anim.enabled = true;
        ResetAlpha();

        // 오브젝트 풀 생성 시(초기화) 사운드 재생 방지
        if (transform.parent != null && transform.parent.GetComponent<PoolingManager>() != null)
        {
            return;
        }

        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlaySFX(AudioManager.SFX.IceHammer);
        }
    }
    #endregion

    #region IDamageable Implementation
    public void TakeDamage(int damage)
    {
        if (destroyed)
            return;

        if (player == null)
            return;

        // 초록(Green) 스탠스만 얼음망치를 파괴할 수 있음
        if (player.currentStance != PlayerStatus.Stance.Green)
            return;

        destroyed = true;

        Vector3 shatterPos = ResolveHammerVisualCenter();
        DisableHitbox();
        if (anim != null)
        {
            anim.enabled = false; // 파괴 시 애니메이션 재생 즉시 중단
        }
        DisappearVfxHelper.Spawn(DisappearVfxHelper.Style.IceHammerShatterByGreen, shatterPos);
        StartCoroutine(FadeAndReturnRoutine());
    }
    #endregion

    #region Public Utility Methods
    public void ForceDisappear()
    {
        if (destroyed || !gameObject.activeInHierarchy) return;

        destroyed = true;
        StopAllCoroutines();

        DisableHitbox();
        if (anim != null)
        {
            anim.enabled = false;
        }
        StartCoroutine(FadeAndReturnRoutine());
    }

    public void DisableHitbox() // 히트박스 비활성화 (애니메이션 이벤트)
    {
        if (hammerHitbox != null)
        {
            hammerHitbox.enabled = false;
        }
    }
    #endregion

    #region Ice Spawn & Return Routines
    // 애니메이션 이벤트에서 호출 (얼음망치가 바닥을 칠 때)
    public void SpawnIce()
    {
        if (destroyed)
            return;

        destroyed = true;

        StartCoroutine(SpawnIceAndReturn());
    }

    private IEnumerator SpawnIceAndReturn()
    {
        int half = iceCount / 2;

        Vector3 center =
            transform.position +
            (Vector3)iceOffset;

        for (int i = -half; i <= half; i++)
        {
            Vector3 pos =
                center +
                Vector3.right * (i * iceSpacing);

            PoolingManager.Instance.Get(
                icePoolKey,
                pos,
                Quaternion.identity);

            yield return new WaitForSeconds(0.1f);
        }

        PoolingManager.Instance.Return(
            poolKey,
            BossAttackDisappearHelper.GetPoolRootObject(transform));
    }

    private IEnumerator FadeAndReturnRoutine()
    {
        float elapsed = 0f;

        // 모든 자식 스프라이트의 초기 알파 상태를 기록
        Color[] originalColors = new Color[srs.Length];
        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] != null) originalColors[i] = srs[i].color;
        }

        while (elapsed < fadeDuration)
        {
            elapsed += Time.deltaTime;
            float alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);

            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] == null) continue;
                srs[i].color = new Color(originalColors[i].r, originalColors[i].g, originalColors[i].b, alpha);
            }

            yield return null;
        }

        // 완전히 페이드아웃되면 오브젝트 풀에 반환
        PoolingManager.Instance.Return(poolKey, BossAttackDisappearHelper.GetPoolRootObject(transform));
    }

    private Vector3 ResolveHammerVisualCenter()
    {
        if (hammerHitbox != null && hammerHitbox.enabled)
        {
            return hammerHitbox.bounds.center;
        }
        if (srs != null)
        {
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] != null && srs[i].enabled)
                {
                    return srs[i].bounds.center;
                }
            }
        }
        return transform.position;
    }

    private void ResetAlpha()
    {
        if (srs == null) return;
        foreach (var sr in srs)
        {
            if (sr == null) continue;
            Color c = sr.color;
            sr.color = new Color(c.r, c.g, c.b, 1f); // 알파값을 다시 1로 초기화
        }
    }
    #endregion

    #region Player Collision Handling
    private void OnTriggerEnter2D(Collider2D collision)
    {
        HandlePlayerCollision(collision.gameObject);
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        HandlePlayerCollision(collision.gameObject);
    }

    public void HandlePlayerCollision(GameObject obj)
    {
        if (destroyed) return;

        if (obj.CompareTag("Player"))
        {
            PlayerStatus hitPlayer = obj.GetComponent<PlayerStatus>();
            if (hitPlayer != null && hitPlayer.CanMove)
            {
                // 약간의 스턴 적용
                hitPlayer.ApplyStun(stunDuration);
                // 오른쪽으로 밀어내기 효과 (넉백)
                hitPlayer.TakeHit(knockbackForce);
            }
        }
    }
    #endregion
}