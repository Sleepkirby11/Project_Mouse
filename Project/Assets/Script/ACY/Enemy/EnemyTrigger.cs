using System.Collections;
using UnityEngine;
using UnityEngine.Events;

public class EnemyTrigger : MonoBehaviour
{
    // 인스펙터창에서 여러마리 등록
    [SerializeField] private GameObject[] enemies;

    // 트리거 발동 시 실행할 이벤트 (인스펙터에서 Wall.Rebuild를 연결할 곳)
    [SerializeField] private UnityEvent OnTriggerActivated;

    [SerializeField] private float activateDelay = 0f;

    [Header("보스 컷씬")]
    [SerializeField] private bool playBossCutscene = true;

    [Header("적 등장 연출")]
    [SerializeField] private bool useSpawnParticles = true;
    [SerializeField] private float spawnTelegraphDuration = 0.42f;
    [SerializeField] private float spawnStaggerDelay = 0f;

    private bool activated;
    public bool IsActivated => activated;

    public bool HasBoss() => FindBossInEnemies() != null;

    public void SetActivatedFromSave(bool value)
    {
        activated = value;
    }

    public void EnsureAliveEnemiesActive()
    {
        if (enemies == null) return;
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] == null) continue;
            EnemyStatus status = enemies[i].GetComponent<EnemyStatus>();
            if (status != null && status.IsDead) continue;
            if (!enemies[i].activeSelf)
            {
                enemies[i].SetActive(true);
            }
        }
    }

    private void Awake()
    {
        if (!playBossCutscene || activated || enemies == null)
            return;

        if (FindBossInEnemies() == null)
            return;

        // 프리팹 수정 등으로 보스가 활성 상태로 저장되어도 트리거 진입 전에는 비활성 유지
        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] != null && enemies[i].activeSelf)
            {
                enemies[i].SetActive(false);
            }
        }
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (activated)
            return;

        if (!other.CompareTag("Player"))
            return;

        activated = true;

        EnemyStatus boss = FindBossInEnemies();
        if (boss != null)
        {
            Vector3 restartPos = CalculateBossTriggerFrontPosition(other, boss);
            SaveManager.NotifyBossFightStarted(this, restartPos);
        }
        else
        {
            SaveManager.MarkDirty();
        }

        StartCoroutine(ActivateRoutine());
    }

    private Vector3 CalculateBossTriggerFrontPosition(Collider2D playerCollider, EnemyStatus boss)
    {
        Vector3 playerPos = playerCollider.transform.position;
        BoxCollider2D triggerBox = GetComponent<BoxCollider2D>();
        if (triggerBox == null)
        {
            return playerPos;
        }

        Bounds b = triggerBox.bounds;
        // 플레이어가 빠른 이동/대시로 트리거 중심을 지나쳐 진입해도 보스 반대편(입구 앞)으로 스폰되도록 보스 위치 기준 우선 판별
        bool enteredFromLeft = boss != null
            ? boss.transform.position.x >= b.center.x
            : playerPos.x <= b.center.x;
        float dir = enteredFromLeft ? -1f : 1f;
        float edgeX = enteredFromLeft ? b.min.x : b.max.x;

        Player playerComp = playerCollider.GetComponent<Player>();
        float halfHeight = playerComp != null ? playerComp.ColliderHalfHeight : 0.9f;
        Vector2 boxSize = GetPlayerBoxSize(playerCollider, halfHeight);
        int groundMask = LayerMask.GetMask("Ground");

        // 점프 중 트리거에 진입해도 천장/벽 위가 아닌 실제 바닥 높이를 기준으로 탐색
        float refY = (playerComp != null && playerComp.HasLastGroundedPosition)
            ? playerComp.LastGroundedPosition.y
            : playerPos.y;

        float[] offsets = { 2.5f, 1.8f, 1.2f, 3.2f, 4.0f, 0.8f };
        for (int i = 0; i < offsets.Length; i++)
        {
            float candidateX = edgeX + dir * offsets[i];
            if (TryFindSafeGroundSpawnAtX(candidateX, refY, playerPos.z, boxSize, halfHeight, groundMask, out Vector3 safePos))
            {
                return safePos;
            }
        }

        if (playerComp != null && playerComp.HasLastGroundedPosition)
        {
            Vector3 groundedPos = playerComp.LastGroundedPosition;
            if (IsSpawnBoxClear(groundedPos, boxSize, groundMask))
            {
                return groundedPos;
            }

            float fallbackX = edgeX + dir * 2.5f;
            if (enteredFromLeft && groundedPos.x >= b.min.x - 0.5f)
            {
                groundedPos.x = fallbackX;
            }
            else if (!enteredFromLeft && groundedPos.x <= b.max.x + 0.5f)
            {
                groundedPos.x = fallbackX;
            }
            if (IsSpawnBoxClear(groundedPos, boxSize, groundMask))
            {
                return groundedPos;
            }
        }

        return new Vector3(edgeX + dir * 2.5f, refY, playerPos.z);
    }

    private static Vector2 GetPlayerBoxSize(Collider2D playerCollider, float halfHeight)
    {
        if (playerCollider is BoxCollider2D box)
        {
            Vector3 scale = playerCollider.transform.lossyScale;
            return new Vector2(
                Mathf.Max(0.2f, box.size.x * Mathf.Abs(scale.x) - 0.06f),
                Mathf.Max(0.2f, box.size.y * Mathf.Abs(scale.y) - 0.06f));
        }

        return new Vector2(0.75f, Mathf.Max(0.4f, halfHeight * 2f - 0.06f));
    }

    private static bool TryFindSafeGroundSpawnAtX(
        float x,
        float refY,
        float z,
        Vector2 boxSize,
        float halfHeight,
        int groundMask,
        out Vector3 safePos)
    {
        safePos = default;
        Vector2 rayOrigin = new Vector2(x, refY + 2.0f);
        RaycastHit2D[] hits = Physics2D.RaycastAll(rayOrigin, Vector2.down, 18f, groundMask);

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit2D hit = hits[i];
            if (hit.collider == null || hit.collider.isTrigger) continue;
            // Raycast 시작점이 콜라이더 내부(벽/천장 안)인 경우 무시
            if (hit.distance <= 0.01f) continue;

            Vector3 candidate = new Vector3(x, hit.point.y + halfHeight + 0.05f, z);
            if (IsSpawnBoxClear(candidate, boxSize, groundMask))
            {
                safePos = candidate;
                return true;
            }
        }

        return false;
    }

    private static bool IsSpawnBoxClear(Vector3 center, Vector2 boxSize, int groundMask)
    {
        Collider2D[] overlaps = Physics2D.OverlapBoxAll(center, boxSize, 0f, groundMask);
        for (int i = 0; i < overlaps.Length; i++)
        {
            Collider2D col = overlaps[i];
            if (col != null && !col.isTrigger)
            {
                return false;
            }
        }
        return true;
    }

    private IEnumerator ActivateRoutine()
    {
        EnemyStatus boss = FindBossInEnemies();

        if (boss != null)
        {
            DismissChasingGhostsForBossFight();
        }

        if (playBossCutscene && boss != null)
        {
            // 보스방 문 닫기 등 트리거 이벤트 선반영
            OnTriggerActivated?.Invoke();

            if (activateDelay > 0)
                yield return new WaitForSeconds(activateDelay);

            BossIntroCutscene.Play(boss, enemies);
            yield break;
        }

        if (activateDelay > 0)
            yield return new WaitForSeconds(activateDelay);

        OnTriggerActivated?.Invoke();

        if (enemies == null || enemies.Length == 0)
            yield break;

        for (int i = 0; i < enemies.Length; i++)
        {
            GameObject enemy = enemies[i];
            if (enemy == null)
                continue;

            ActivateEnemyWithEffect(enemy);

            if (useSpawnParticles && spawnStaggerDelay > 0f && i < enemies.Length - 1)
            {
                yield return new WaitForSeconds(spawnStaggerDelay);
            }
        }
    }

    private void ActivateEnemyWithEffect(GameObject enemy)
    {
        if (!useSpawnParticles)
        {
            enemy.SetActive(true);
            return;
        }

        if (enemy.activeSelf)
        {
            EnemySpawnParticles.PlayMaterializeBurst(enemy);
            return;
        }

        EnemySpawnParticles.PlaySpawnSequence(enemy, spawnTelegraphDuration, () =>
        {
            if (enemy != null)
            {
                enemy.SetActive(true);
            }
        });
    }

    private void DismissChasingGhostsForBossFight()
    {
        GhostEnemyMove[] ghosts = FindObjectsByType<GhostEnemyMove>(FindObjectsSortMode.None);
        for (int i = 0; i < ghosts.Length; i++)
        {
            GhostEnemyMove ghost = ghosts[i];
            if (ghost == null) continue;

            if (enemies != null && System.Array.IndexOf(enemies, ghost.gameObject) >= 0)
            {
                continue;
            }

            ghost.DismissIfChasing();
        }
    }

    private EnemyStatus FindBossInEnemies()
    {
        if (enemies == null) return null;

        for (int i = 0; i < enemies.Length; i++)
        {
            if (enemies[i] == null) continue;
            EnemyStatus status = enemies[i].GetComponent<EnemyStatus>();
            if (status != null && status.IsBoss)
            {
                return status;
            }
        }

        return null;
    }
}