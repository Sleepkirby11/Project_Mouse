using UnityEngine;

public class TutorialTriggerZone : MonoBehaviour
{
    [Header("트리거할 튜토리얼 단계 이름 (인덱스보다 우선)")]
    public string stepName;

    [Header("트리거할 튜토리얼 단계 인덱스 (이름이 비어있을 때 사용)")]
    public int stepIndex;

    [Header("한 번만 실행할지 여부")]
    public bool triggerOnce = true;

    private bool hasTriggered = false;

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryTrigger(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        if (!hasTriggered)
        {
            TryTrigger(other);
        }
    }

    private void TryTrigger(Collider2D other)
    {
        if (other == null || !other.CompareTag("Player"))
            return;

        if (triggerOnce && hasTriggered)
            return;

        if (TutorialManager.Instance == null)
            return;

        if (!string.IsNullOrEmpty(stepName))
        {
            if (TutorialManager.Instance.IsStepCompleted(stepName))
            {
                hasTriggered = true;
                return;
            }

            TutorialManager.Instance.TriggerTutorialStep(stepName);
        }
        else
        {
            if (TutorialManager.Instance.IsStepCompleted(stepIndex))
            {
                hasTriggered = true;
                return;
                }

            TutorialManager.Instance.TriggerTutorialStep(stepIndex);
        }

        hasTriggered = true;
    }
}
