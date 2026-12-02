using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IBossAttackDisappearable
{
    void ForceDisappear();
}

/// <summary>
/// 보스 페이즈 전환/사망 시 필드에 남아있는 공격 오브젝트의 소멸 및 페이드아웃 처리를 돕는 유틸리티
/// </summary>
public static class BossAttackDisappearHelper
{
    public const float DefaultFadeDuration = 0.35f;

    public static void ClearRgbBossFieldAttacks(bool includeFinalPhase)
    {
        DisappearActiveObjectsOfType<RgbBullet>();
        DisappearActiveObjectsOfType<LightningBolt>();
        DisappearActiveObjectsOfType<FireGear>();
        DisappearActiveObjectsOfType<Hurricane>();
        DisappearActiveObjectsOfType<Burst>();
        DisappearActiveObjectsOfType<Mushroom>();
        DisappearActiveObjectsOfType<PoisonArea>();
        DisappearActiveObjectsOfType<IceHammer>();
        DisappearActiveObjectsOfType<Ice>();

        if (includeFinalPhase)
        {
            DisappearActiveObjectsOfType<BlackHole>();
            DisappearActiveObjectsOfType<Explosion>();
        }
    }

    public static void DisappearActiveObjectsOfType<T>() where T : Component, IBossAttackDisappearable
    {
        try
        {
            if (!PoolingManager.HasInstance) return;

            List<T> activeList = PoolingManager.Instance.GetActiveObjectsOfType<T>();
            for (int i = 0; i < activeList.Count; i++)
            {
                T item = activeList[i];
                if (item != null && item.gameObject.activeInHierarchy)
                {
                    item.ForceDisappear();
                }
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogError($"[BossAttackDisappearHelper] Error disappearing {typeof(T).Name}: {ex.Message}");
        }
    }

    public static GameObject GetPoolRootObject(Transform target)
    {
        if (target == null) return null;
        if (target.parent != null && target.parent.GetComponent<PoolingManager>() == null)
        {
            return target.parent.gameObject;
        }
        return target.gameObject;
    }

    public static void ResetSpriteAlphas(SpriteRenderer[] srs)
    {
        if (srs == null) return;

        for (int i = 0; i < srs.Length; i++)
        {
            if (srs[i] == null) continue;
            Color c = srs[i].color;
            srs[i].color = new Color(c.r, c.g, c.b, 1f);
        }
    }

    public static IEnumerator FadeOutAndReturnRoutine(
        GameObject targetObj,
        SpriteRenderer[] srs,
        float fadeDuration,
        string poolKey)
    {
        if (srs != null && srs.Length > 0 && fadeDuration > 0f)
        {
            Color[] originalColors = new Color[srs.Length];
            for (int i = 0; i < srs.Length; i++)
            {
                if (srs[i] != null)
                {
                    originalColors[i] = srs[i].color;
                }
            }

            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                if (targetObj == null || !targetObj.activeSelf) yield break;

                elapsed += Time.deltaTime;
                float alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);

                for (int i = 0; i < srs.Length; i++)
                {
                    if (srs[i] == null) continue;
                    Color c = originalColors[i];
                    srs[i].color = new Color(c.r, c.g, c.b, alpha);
                }

                yield return null;
            }
        }

        if (targetObj != null && targetObj.activeSelf)
        {
            if (PoolingManager.HasInstance && !string.IsNullOrEmpty(poolKey))
            {
                PoolingManager.Instance.Return(poolKey, targetObj);
            }
            else
            {
                targetObj.SetActive(false);
            }
        }
    }
}
