using System.Collections;
using UnityEngine;

public class Bird : MonoBehaviour
{
    [Header("이동 설정")]
    [SerializeField] private float speed = 15f;      // 새의 비행 속도
    [SerializeField] private float despawnX = -25f;  // 화면 왼쪽 끝 좌표 (넘어가면 풀링 반환)

    [Header("경고선 설정")]
    [SerializeField] private SpriteRenderer warningLine;
    [SerializeField] private float warningTime = 1f;

    [Header("공격 설정")]
    [SerializeField] private int damage = 10;     //  대미지

    private const string BIRD_KEY = "GreenBossBird";

    private bool isFlying = false; // 경고가 끝나고 날아가고 있는지 여부
    private Coroutine attackRoutine;
    private BossProjectileTrail trailVfx;
    private BoxCollider2D boxCollider;

    private void Awake()
    {
        boxCollider = GetComponent<BoxCollider2D>();
        trailVfx = BossProjectileTrail.Attach(gameObject, BossProjectileTrail.TrailStyle.GreenBird, 99);
        SyncWarningLineToCollider();
    }

    private void OnDisable()
    {
        if (attackRoutine != null)
        {
            StopCoroutine(attackRoutine);
            attackRoutine = null;
        }
        trailVfx?.Clear();
    }

    public void Init(float customWarningTime, float customSpeed = -1f)
    {
        if (customSpeed > 0)
        {
            speed = customSpeed;
        }

        warningTime = customWarningTime;

        isFlying = false;
        trailVfx?.Clear();
        SyncWarningLineToCollider();

        if (warningLine != null)
        {
            warningLine.gameObject.SetActive(false);
        }

        if (attackRoutine != null)
        {
            StopCoroutine(attackRoutine);
        }

        attackRoutine = StartCoroutine(AttackRoutine(warningTime));
    }
    private IEnumerator AttackRoutine(float warningTime)
    {
        if (warningLine != null)
        {
            warningLine.gameObject.SetActive(true);
            SetWarningAlpha(0.15f);

            yield return new WaitForSeconds(warningTime * 0.5f);

            SetWarningAlpha(0f);

            yield return new WaitForSeconds(warningTime * 0.5f);

            warningLine.gameObject.SetActive(false);
        }
        else
        {
            yield return new WaitForSeconds(warningTime);
        }

        isFlying = true;
        trailVfx?.SetActive(true, true, clearBefore: true);
        trailVfx?.EmitBurst(10);
    }

    private void SetWarningAlpha(float alpha)
    {
        Color color = warningLine.color;
        color.a = alpha;
        warningLine.color = color;
    }

    private void SyncWarningLineToCollider()
    {
        if (warningLine == null || boxCollider == null)
        {
            return;
        }

        Vector3 localPos = warningLine.transform.localPosition;
        localPos.y = boxCollider.offset.y;
        warningLine.transform.localPosition = localPos;

        float spriteHeight = warningLine.sprite != null ? warningLine.sprite.bounds.size.y : 1f;
        if (spriteHeight > 0f)
        {
            Vector3 localScale = warningLine.transform.localScale;
            localScale.y = boxCollider.size.y / spriteHeight;
            warningLine.transform.localScale = localScale;
        }
    }

    public float GetWarningHeight()
    {
        if (boxCollider == null)
        {
            boxCollider = GetComponent<BoxCollider2D>();
        }

        if (boxCollider != null)
        {
            return boxCollider.size.y * Mathf.Abs(transform.lossyScale.y);
        }

        if (warningLine != null)
        {
            return warningLine.bounds.size.y;
        }

        return 0f;
    }
    private void Update()
    {
        if(!isFlying)
        {
            return;
        }
        transform.Translate(Vector3.left * speed * Time.deltaTime, Space.World);

        if (transform.position.x < despawnX)
        {
            ReturnToPool();
        }
    }

    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.CompareTag("Player"))
        {
            collision.GetComponent<IDamageable>()?.TakeDamage(damage);
        }
    }

    private void ReturnToPool()
    {
        PoolingManager.Instance.Return(BIRD_KEY, gameObject);
    }
}