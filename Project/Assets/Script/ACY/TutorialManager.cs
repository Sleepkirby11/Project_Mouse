using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class TutorialManager : MonoBehaviour
{
    public static TutorialManager Instance { get; private set; }

    public enum TutorialCondition
    {
        None = 0,            // 대화 상자 클릭/엔터 등으로 넘어감
        MoveHorizontal = 1,  // A/D 키로 일정 거리 좌우 이동
        Jump = 2,            // Space 키 점프 횟수 달성
        Dash = 3,            // 점프 후 공중에서 Ctrl 조준 대시 횟수 달성
        Attack = 4,          // 좌클릭 드래그 일반 공격 적중(또는 발동) 횟수 달성
        StanceChange = 5,    // Tab 홀드로 실제 스탠스 색상 변경 횟수 달성
        MakeGround = 6,      // 우클릭 드래그 발판 생성 횟수 달성
        Skill = 7,           // W 활성화 후 좌클릭 드래그 스킬 공격 발동 달성
        GuideLine = 8        // R 키 사거리 가이드라인 토글 달성
    }

    [System.Serializable]
    public class TutorialStep
    {
        public string stepName;              // 인스펙터 및 세이브 식별용 이름
        public string stepTitle;             // 카드 상단 표시 제목
        [TextArea(3, 5)]
        public string dialogueText;          // 표시될 본문 설명 텍스트
        public TutorialCondition condition;  // 넘어가는 조건
        public int targetCount = 1;          // 목표 달성 횟수 (MoveHorizontal은 이동 거리 m)
        public float delayBeforeNext = 1.15f;// 완료 연출 유지 시간(초)
        public bool closeOnComplete = false; // 이 단계 완료 후 대화창을 닫을지 여부 (구간 종료)
    }

    [Header("튜토리얼 단계 정의")]
    public List<TutorialStep> steps = new List<TutorialStep>();

    private int currentStepIndex = -1;
    private bool isStepActive = false;
    private bool isStepCompleted = false;

    // 완료된 튜토리얼 단계 이름을 기록하여 세션/세이브 동안 유지
    private readonly HashSet<string> completedStepNames = new HashSet<string>();

    // 진행 중 다른 트리거 존에 진입했을 때 스킵/덮어쓰기 대신 순차 대기시키는 큐
    private readonly Queue<int> pendingStepQueue = new Queue<int>();

    // Tutorial 씬 전용 구간 봉인 장벽 리스트
    private readonly List<TutorialBarrier> activeBarriers = new List<TutorialBarrier>();
    private GameObject barrierHost;

    private TutorialUIStyler uiStyler;
    private PlayerInput playerInput;
    private GameObject skipConfirmPanel;
    private bool pausedBySkipModal = false;
    private bool isSkippingTutorial = false;

    public static bool IsTutorialSceneActive => SceneManager.GetActiveScene().name == "Tutorial";
    public static bool IsSkipConfirmOpen => Instance != null && Instance.skipConfirmPanel != null && Instance.skipConfirmPanel.activeSelf;

    // 현재 단계 진행도 추적 상태
    private int currentActionCount = 0;
    private float accumulatedMoveDist = 0f;
    private float prevPlayerX = 0f;
    private bool hasPrevPlayerX = false;
    private bool jumpReadyForNextTakeoff = true;
    private PlayerStatus.Stance lastObservedStance;
    private bool initialGuideLineActive = false;
    private int lastHitCountedFrame = -1;

    #region Static Action Hooks (Called by Paint / PlayerInputScript)

    public static void NotifyGuideLineToggled()
    {
        if (Instance == null) return;
        Instance.OnGuideLineToggled();
    }

    public static void NotifyAirDashPerformed()
    {
        if (Instance == null) return;
        Instance.OnAirDashPerformed();
    }

    public static void NotifyNormalAttackCast(float trailLength)
    {
        if (Instance == null) return;
        Instance.OnNormalAttackCast(trailLength);
    }

    public static void NotifySkillAttackCast(float trailLength)
    {
        if (Instance == null) return;
        Instance.OnSkillAttackCast(trailLength);
    }

    public static void NotifyGroundCreated(float trailLength)
    {
        if (Instance == null) return;
        Instance.OnGroundCreated(trailLength);
    }

    public static void NotifyAttackHitTarget(bool isSkill)
    {
        if (Instance == null) return;
        Instance.OnAttackHitTarget(isSkill);
    }

    public static void NotifyStanceChanged(PlayerStatus.Stance newStance)
    {
        if (Instance == null) return;
        Instance.OnStanceChanged(newStance);
    }

    public static void ShowTip(string title, string message, float duration = 4.0f)
    {
        if (Instance != null)
        {
            Instance.StartTipRoutine(title, message, duration);
        }
        else if (UI.Instance != null)
        {
            UI.Instance.StartCoroutine(ShowStandaloneTipRoutine(title, message, duration));
        }
    }

    #endregion

    #region Unity Lifecycle

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureCurriculumUpgraded();
        }
        else
        {
            Instance.MergeSteps(this.steps);
            Destroy(gameObject);
        }
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        KeyBindingManager.OnBindingsChanged += RefreshActiveStepDisplay;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        KeyBindingManager.OnBindingsChanged -= RefreshActiveStepDisplay;
    }

    private void RefreshActiveStepDisplay()
    {
        if (isStepActive && !isStepCompleted && currentStepIndex >= 0 && currentStepIndex < steps.Count)
        {
            ShowStepOnCard(currentStepIndex, steps[currentStepIndex]);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Start()
    {
        EnsureCurriculumUpgraded();

        if (SceneManager.GetActiveScene().name == "Tutorial")
        {
            if (barrierHost == null)
            {
                SetupTutorialSceneGatesAndStart();
            }
        }
        else if (!isStepActive)
        {
            HideTutorialCard();
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        StopAllCoroutines();
        tipCoroutine = null;
        isStepActive = false;
        isStepCompleted = false;
        currentStepIndex = -1;
        pendingStepQueue.Clear();
        pausedBySkipModal = false;
        isSkippingTutorial = false;
        if (skipConfirmPanel != null)
        {
            skipConfirmPanel.SetActive(false);
        }
        ClearBarriers();
        HideTutorialCard();

        if (scene.name == "Tutorial")
        {
            completedStepNames.Clear();
            SetupTutorialSceneGatesAndStart();
        }
    }

    private void Update()
    {
        if (IsSkipConfirmOpen || isSkippingTutorial)
            return;

        if (!isStepActive || isStepCompleted || currentStepIndex < 0 || currentStepIndex >= steps.Count)
            return;

        TutorialStep currentStep = steps[currentStepIndex];

        if (playerInput == null && Player.instance != null)
        {
            playerInput = Player.instance.GetComponent<PlayerInput>();
        }

        MaintainTutorialPracticeResources(currentStep.condition);

        if (currentStep.condition == TutorialCondition.None)
        {
            bool mouseClick = Input.GetMouseButtonDown(0) && !PlayerInputScript.IsPointerOverInteractiveUI();
            if (mouseClick || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space))
            {
                StartCoroutine(CompleteStepRoutine(currentStep));
            }
            return;
        }

        if (EvaluateStepProgress(currentStep, out float progress01, out string badgeLabel))
        {
            StartCoroutine(CompleteStepRoutine(currentStep));
        }
        else if (uiStyler != null)
        {
            uiStyler.UpdateProgress(progress01, badgeLabel);
        }
    }

    #endregion

    #region Curriculum & Scene Gate Setup

    private void EnsureCurriculumUpgraded()
    {
        bool hasLegacyMarkup = steps != null && steps.Exists(s => s != null && !string.IsNullOrEmpty(s.dialogueText) && s.dialogueText.Contains("<color="));
        int makeGroundIdx = steps != null ? steps.FindIndex(s => s != null && s.stepName == "발판") : -1;
        int dashIdx = steps != null ? steps.FindIndex(s => s != null && s.stepName == "대시") : -1;
        TutorialStep attackStep = steps != null ? steps.Find(s => s != null && s.stepName == "공격") : null;
        bool hasOldGrouping = (makeGroundIdx >= 0 && dashIdx >= 0 && makeGroundIdx < dashIdx) ||
                              (attackStep != null && attackStep.closeOnComplete);

        bool needsUpgrade = steps == null ||
                            steps.Count == 0 ||
                            hasLegacyMarkup ||
                            hasOldGrouping ||
                            !steps.Exists(s => s != null && s.stepName == "사거리 표시");

        if (!needsUpgrade)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                if (steps[i] == null) continue;
                if (steps[i].targetCount <= 0) steps[i].targetCount = 1;
                if (steps[i].delayBeforeNext < 0.8f) steps[i].delayBeforeNext = 1.05f;
                if (string.IsNullOrEmpty(steps[i].stepTitle)) steps[i].stepTitle = steps[i].stepName;
            }
            return;
        }

        List<TutorialStep> extraCustomSteps = new List<TutorialStep>();
        HashSet<string> coreNames = new HashSet<string>
        {
            "움직임", "점프", "사거리 표시", "공격", "색 변경", "스킬", "대시", "발판"
        };

        if (steps != null)
        {
            for (int i = 0; i < steps.Count; i++)
            {
                TutorialStep existing = steps[i];
                if (existing != null && !string.IsNullOrEmpty(existing.stepName) && !coreNames.Contains(existing.stepName))
                {
                    extraCustomSteps.Add(existing);
                }
            }
        }

        steps = BuildDefaultCurriculum();
        steps.AddRange(extraCustomSteps);
    }

    private static List<TutorialStep> BuildDefaultCurriculum()
    {
        return new List<TutorialStep>
        {
            // ── 허수아비 구간: 기본 이동 + 공격·스탠스·스킬 일괄 진행 (Gate 1 해제 조건: "스킬") ──
            new TutorialStep
            {
                stepName = "움직임",
                stepTitle = "기본 이동",
                dialogueText = "[A], [D] 키로 좌우로 이동하세요.",
                condition = TutorialCondition.MoveHorizontal,
                targetCount = 5,
                delayBeforeNext = 1.0f,
                closeOnComplete = false
            },
            new TutorialStep
            {
                stepName = "점프",
                stepTitle = "점프",
                dialogueText = "[Space]를 눌러 두 번 점프하세요.",
                condition = TutorialCondition.Jump,
                targetCount = 2,
                delayBeforeNext = 1.0f,
                closeOnComplete = false
            },
            new TutorialStep
            {
                stepName = "사거리 표시",
                stepTitle = "사거리 표시",
                dialogueText = "[R]을 눌러 사거리 표시를 켜거나 끄세요.",
                condition = TutorialCondition.GuideLine,
                targetCount = 1,
                delayBeforeNext = 1.0f,
                closeOnComplete = false
            },
            new TutorialStep
            {
                stepName = "공격",
                stepTitle = "일반 공격",
                dialogueText = "[좌클릭 드래그]로 허수아비를 두 번 공격하세요.",
                condition = TutorialCondition.Attack,
                targetCount = 2,
                delayBeforeNext = 1.05f,
                closeOnComplete = false
            },
            new TutorialStep
            {
                stepName = "색 변경",
                stepTitle = "스탠스 변경",
                dialogueText = "[Tab]을 누른 채 마우스로 색상을 두 번 바꾸세요.",
                condition = TutorialCondition.StanceChange,
                targetCount = 2,
                delayBeforeNext = 1.05f,
                closeOnComplete = false
            },
            new TutorialStep
            {
                stepName = "스킬",
                stepTitle = "스킬 사용",
                dialogueText = "[W] 후 [좌클릭 드래그]로 허수아비에 스킬을 쓰세요.\n상세 정보는 [설정 - Guide]에서 볼 수 있습니다.",
                condition = TutorialCondition.Skill,
                targetCount = 1,
                delayBeforeNext = 1.2f,
                closeOnComplete = true
            },

            // ── 절벽 구간: 공중 대시 (Gate 2 해제 조건: "대시") ──
            new TutorialStep
            {
                stepName = "대시",
                stepTitle = "공중 대시",
                dialogueText = "점프 중 [왼쪽 Ctrl]로 조준 후 떼어\n공중 대시를 두 번 사용하세요.",
                condition = TutorialCondition.Dash,
                targetCount = 2,
                delayBeforeNext = 1.15f,
                closeOnComplete = true
            },

            // ── 그린필드 트리거 전용: 발판 생성 ──
            new TutorialStep
            {
                stepName = "발판",
                stepTitle = "발판 생성",
                dialogueText = "[우클릭 드래그]로 밟고 설 발판을 그리세요.\n상세 정보는 [설정 - Guide]에서 볼 수 있습니다.",
                condition = TutorialCondition.MakeGround,
                targetCount = 1,
                delayBeforeNext = 1.15f,
                closeOnComplete = true
            }
        };
    }

    private void SetupTutorialSceneGatesAndStart()
    {
        ClearBarriers();

        barrierHost = new GameObject("TutorialStageGates");
        activeBarriers.Add(TutorialBarrier.Create(barrierHost.transform, "Gate_Stage1_DummyCombat", 24.5f, -9f, "스킬"));
        activeBarriers.Add(TutorialBarrier.Create(barrierHost.transform, "Gate_Stage2_AirDash", 86.4f, -2f, "대시"));

        SyncBarriersWithCompletedSteps(playEffect: false);
        StartCoroutine(EnsureTutorialSceneStartedRoutine());
    }

    private IEnumerator EnsureTutorialSceneStartedRoutine()
    {
        // UI.OnSceneLoaded / ZoneManager.Start / TutorialManager.Start가 모두 끝난 다음 프레임에 시작
        yield return null;

        float waited = 0f;
        while (waited < 3f)
        {
            if (SaveManager.IsBootstrappingSession)
            {
                yield break;
            }

            bool zoneReady = ZoneManager.Instance == null || !ZoneManager.Instance.IsInitializingFirstZone;
            if (zoneReady && Player.instance != null && UI.Instance != null)
            {
                break;
            }
            waited += Time.unscaledDeltaTime;
            yield return null;
        }

        if (SaveManager.IsBootstrappingSession)
        {
            yield break;
        }

        // 세이브 복원 직후 장벽 상태 재동기화
        SyncBarriersWithCompletedSteps(playEffect: false);

        if (SceneManager.GetActiveScene().name == "Tutorial" && !isStepActive)
        {
            int startIdx = steps.FindIndex(s => s != null && s.stepName == "움직임");
            if (startIdx >= 0)
            {
                StartStep(startIdx);
            }
        }
    }

    private void SyncBarriersWithCompletedSteps(bool playEffect)
    {
        for (int i = 0; i < activeBarriers.Count; i++)
        {
            TutorialBarrier barrier = activeBarriers[i];
            if (barrier == null || barrier.IsUnlocked) continue;

            if (IsStepCompleted(barrier.UnlockStepName))
            {
                barrier.Unlock(playEffect);
            }
        }
    }

    private void ClearBarriers()
    {
        activeBarriers.Clear();
        if (barrierHost != null)
        {
            Destroy(barrierHost);
            barrierHost = null;
        }
    }

    #endregion

    #region Public API & Queue Control

    public void MergeSteps(List<TutorialStep> newSteps)
    {
        if (newSteps == null) return;
        foreach (var newStep in newSteps)
        {
            if (newStep == null || string.IsNullOrEmpty(newStep.stepName)) continue;
            if (!steps.Exists(s => s.stepName == newStep.stepName))
            {
                steps.Add(newStep);
            }
        }
    }

    public bool IsStepCompleted(string stepName)
    {
        if (string.IsNullOrEmpty(stepName)) return false;
        return completedStepNames.Contains(stepName);
    }

    public bool IsStepCompleted(int index)
    {
        int resolved = ResolveLegacyIndexIfNeeded(index);
        if (resolved < 0 || resolved >= steps.Count) return false;
        string name = steps[resolved].stepName;
        return !string.IsNullOrEmpty(name) && completedStepNames.Contains(name);
    }

    public List<string> GetCompletedStepNames()
    {
        return new List<string>(completedStepNames);
    }

    public void RestoreCompletedSteps(List<string> savedSteps)
    {
        StopAllCoroutines();
        isStepActive = false;
        isStepCompleted = false;
        currentStepIndex = -1;
        pendingStepQueue.Clear();
        completedStepNames.Clear();

        if (savedSteps != null)
        {
            for (int i = 0; i < savedSteps.Count; i++)
            {
                if (!string.IsNullOrEmpty(savedSteps[i]))
                {
                    completedStepNames.Add(savedSteps[i]);
                }
            }
        }

        SyncBarriersWithCompletedSteps(playEffect: false);
        HideTutorialCard();

        if (SceneManager.GetActiveScene().name == "Tutorial" && !SaveManager.IsBootstrappingSession)
        {
            StartCoroutine(EnsureTutorialSceneStartedRoutine());
        }
    }

    public void TriggerTutorialStep(string stepName)
    {
        if (string.IsNullOrEmpty(stepName)) return;
        if (completedStepNames.Contains(stepName)) return;

        int index = steps.FindIndex(s => s.stepName == stepName);
        if (index >= 0)
        {
            EnqueueOrStartStep(index);
        }
        else
        {
            Debug.LogWarning($"[TutorialManager] Step with name '{stepName}' not found.");
        }
    }

    public void TriggerTutorialStep(int stepIndex)
    {
        int resolvedIndex = ResolveLegacyIndexIfNeeded(stepIndex);
        if (resolvedIndex < 0 || resolvedIndex >= steps.Count)
        {
            Debug.LogWarning($"[TutorialManager] Invalid step index: {stepIndex}");
            return;
        }

        EnqueueOrStartStep(resolvedIndex);
    }

    private int ResolveLegacyIndexIfNeeded(int rawIndex)
    {
        // 기존 프리팹의 레거시 인덱스(3 = "대시")로 호출되었을 때 "공격"이 이미 끝났다면 "대시"로 안전 매핑
        if (rawIndex == 3 && rawIndex < steps.Count && steps[rawIndex].stepName == "공격")
        {
            bool attackDoneOrActive = IsStepCompleted("공격") || (isStepActive && IsIndexInActiveChain(rawIndex));
            if (attackDoneOrActive)
            {
                int dashIdx = steps.FindIndex(s => s.stepName == "대시");
                if (dashIdx >= 0) return dashIdx;
            }
        }
        return rawIndex;
    }

    private void EnqueueOrStartStep(int targetIndex)
    {
        if (targetIndex < 0 || targetIndex >= steps.Count) return;

        string stepName = steps[targetIndex].stepName;
        if (!string.IsNullOrEmpty(stepName) && completedStepNames.Contains(stepName))
        {
            return;
        }

        // 이미 진행 중인 단계가 있으면 절대 덮어쓰거나 스킵하지 않고 큐에 순서대로 대기시킴
        if (isStepActive)
        {
            if (IsIndexInActiveChain(targetIndex))
            {
                return;
            }

            if (!pendingStepQueue.Contains(targetIndex))
            {
                pendingStepQueue.Enqueue(targetIndex);
                Debug.Log($"[TutorialManager] Step {targetIndex} ({stepName}) 대기열 등록 (현재 진행 중: {currentStepIndex})");
            }
            return;
        }

        StartStep(targetIndex);
    }

    private bool IsIndexInActiveChain(int targetIndex)
    {
        if (!isStepActive || currentStepIndex < 0 || targetIndex < currentStepIndex)
        {
            return false;
        }

        for (int i = currentStepIndex; i < steps.Count; i++)
        {
            if (i == targetIndex) return true;
            if (steps[i].closeOnComplete) break;
        }
        return false;
    }

    #endregion

    #region Step Execution & Condition Evaluation

    private void StartStep(int index)
    {
        // 이미 완료된 단계는 건너뛰고 체인 내 다음 미완료 단계 탐색
        while (index < steps.Count && !string.IsNullOrEmpty(steps[index].stepName) && completedStepNames.Contains(steps[index].stepName))
        {
            if (steps[index].closeOnComplete)
            {
                TryStartNextQueuedStepOrHide();
                return;
            }
            index++;
        }

        if (index < 0 || index >= steps.Count)
        {
            TryStartNextQueuedStepOrHide();
            return;
        }

        currentStepIndex = index;
        isStepActive = true;
        isStepCompleted = false;

        TutorialStep step = steps[index];
        ResetConditionTracking(step);

        ShowStepOnCard(index, step);
        Debug.Log($"[TutorialManager] Step {index} 시작: {step.stepName} (조건: {step.condition}, 목표: {step.targetCount})");
    }

    private void ResetConditionTracking(TutorialStep step)
    {
        currentActionCount = 0;
        accumulatedMoveDist = 0f;
        hasPrevPlayerX = false;
        lastHitCountedFrame = -1;

        if (Player.instance != null)
        {
            prevPlayerX = Player.instance.transform.position.x;
            hasPrevPlayerX = true;
            jumpReadyForNextTakeoff = Player.instance.jumpCount >= 2 || Player.instance.IsGrounded();

            if (Player.instance.status != null)
            {
                lastObservedStance = Player.instance.status.currentStance;
            }

            if (Player.instance.guideLine != null)
            {
                initialGuideLineActive = Player.instance.guideLine.activeSelf;
            }
        }

        // 실습 편의: 스킬/발판 단계 진입 시 특수 잉크와 쿨타임을 즉시 준비 상태로 보정
        if (Player.instance != null && Player.instance.status != null)
        {
            if (SceneManager.GetActiveScene().name == "Tutorial" && step.condition == TutorialCondition.Skill)
            {
                Player.instance.status.currentCoolTime = Player.instance.status.coolTime;
                Player.instance.status.specialInk = Player.instance.status.maxSpecialInk;
                Player.instance.InkUIUpdate();
                UI.Instance?.UpdateCoolTimeBar();
            }
            else if (step.condition == TutorialCondition.MakeGround &&
                     Player.instance.status.specialInk < Player.instance.status.RightClickInkCost + 4f)
            {
                Player.instance.status.specialInk = Player.instance.status.maxSpecialInk;
                Player.instance.InkUIUpdate();
            }
        }
    }

    private void MaintainTutorialPracticeResources(TutorialCondition condition)
    {
        if (SceneManager.GetActiveScene().name != "Tutorial" || Player.instance == null || Player.instance.status == null)
        {
            return;
        }

        PlayerStatus status = Player.instance.status;

        // 스킬 실습 도중 짧은 오클릭 등으로 쿨타임이 걸렸을 때 대기 시간 없이 바로 재시도 가능하도록 지원
        if (condition == TutorialCondition.Skill && !Player.instance.isSkill && currentActionCount == 0)
        {
            bool cursorDrawing = Player.instance.cursor != null && Player.instance.cursor.isMove;
            if (!cursorDrawing)
            {
                if (status.currentCoolTime < status.coolTime)
                {
                    status.currentCoolTime = status.coolTime;
                    UI.Instance?.UpdateCoolTimeBar();
                }
                float minNeeded = Mathf.Max(4f, status.LeftClickSkillInkCost + 2f);
                if (status.specialInk < minNeeded)
                {
                    status.specialInk = status.maxSpecialInk;
                    Player.instance.InkUIUpdate();
                }
            }
        }
        else if (condition == TutorialCondition.MakeGround && currentActionCount == 0)
        {
            bool groundDrawing = Player.instance.groundCursor != null && Player.instance.groundCursor.isMove;
            if (!groundDrawing && status.specialInk < status.RightClickInkCost + 4f)
            {
                status.specialInk = status.maxSpecialInk;
                Player.instance.InkUIUpdate();
            }
        }
    }

    private bool EvaluateStepProgress(TutorialStep step, out float progress01, out string badgeLabel)
    {
        int target = Mathf.Max(1, step.targetCount);
        progress01 = 0f;
        badgeLabel = $"0 / {target}";

        if (Player.instance == null) return false;

        switch (step.condition)
        {
            case TutorialCondition.MoveHorizontal:
            {
                float currentX = Player.instance.transform.position.x;
                if (hasPrevPlayerX)
                {
                    float delta = Mathf.Abs(currentX - prevPlayerX);
                    if (delta > 0.001f && delta < 0.75f)
                    {
                        accumulatedMoveDist += delta;
                    }
                }
                prevPlayerX = currentX;
                hasPrevPlayerX = true;

                float targetDist = Mathf.Max(2f, target);
                progress01 = Mathf.Clamp01(accumulatedMoveDist / targetDist);
                badgeLabel = $"{Mathf.RoundToInt(progress01 * 100f)}%";
                return accumulatedMoveDist >= targetDist;
            }

            case TutorialCondition.Jump:
            {
                if (Player.instance.jumpCount >= 2 && Player.instance.IsGrounded() && Mathf.Abs(Player.instance.rigid.linearVelocityY) < 0.5f)
                {
                    jumpReadyForNextTakeoff = true;
                }
                else if (jumpReadyForNextTakeoff && Player.instance.jumpCount == 1 && Player.instance.rigid.linearVelocityY > 1.5f)
                {
                    jumpReadyForNextTakeoff = false;
                    currentActionCount++;
                }

                progress01 = Mathf.Clamp01((float)currentActionCount / target);
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return currentActionCount >= target;
            }

            case TutorialCondition.GuideLine:
            {
                if (currentActionCount == 0 && Player.instance.guideLine != null && Player.instance.guideLine.activeSelf != initialGuideLineActive)
                {
                    currentActionCount = 1;
                }
                progress01 = Mathf.Clamp01((float)currentActionCount / target);
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return currentActionCount >= target;
            }

            case TutorialCondition.Attack:
            {
                progress01 = Mathf.Clamp01((float)currentActionCount / target);
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return currentActionCount >= target;
            }

            case TutorialCondition.StanceChange:
            {
                progress01 = Mathf.Clamp01((float)currentActionCount / target);
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return currentActionCount >= target;
            }

            case TutorialCondition.Skill:
            {
                if (currentActionCount >= target)
                {
                    progress01 = 1f;
                    return true;
                }

                progress01 = Player.instance.isSkill ? 0.5f : 0f;
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return false;
            }

            case TutorialCondition.MakeGround:
            {
                if (currentActionCount >= target)
                {
                    progress01 = 1f;
                    return true;
                }

                bool drawing = Player.instance.groundCursor != null && Player.instance.groundCursor.isMove;
                progress01 = drawing ? 0.5f : 0f;
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return false;
            }

            case TutorialCondition.Dash:
            {
                progress01 = Mathf.Clamp01((float)currentActionCount / target);
                badgeLabel = $"{Mathf.Min(currentActionCount, target)} / {target}";
                return currentActionCount >= target;
            }

            default:
                return false;
        }
    }

    private void OnGuideLineToggled()
    {
        if (!IsCurrentCondition(TutorialCondition.GuideLine)) return;
        currentActionCount++;
    }

    private void OnAirDashPerformed()
    {
        if (!IsCurrentCondition(TutorialCondition.Dash)) return;
        currentActionCount++;
    }

    private void OnNormalAttackCast(float trailLength)
    {
        if (!IsCurrentCondition(TutorialCondition.Attack)) return;
        if (trailLength < 0.6f) return;

        // 주변에 타격할 허수아비/적이 없는 씬에서의 폴백 판정
        if (!HasNearbyEnemyTarget(38f))
        {
            currentActionCount++;
        }
    }

    private void OnSkillAttackCast(float trailLength)
    {
        if (!IsCurrentCondition(TutorialCondition.Skill)) return;
        if (trailLength < 0.45f) return;

        // 주변에 허수아비/적이 없을 때의 폴백 판정 (허수아비가 있으면 실제 적중 시 카운트)
        if (!HasNearbyEnemyTarget(38f))
        {
            currentActionCount++;
        }
    }

    private void OnGroundCreated(float trailLength)
    {
        if (!IsCurrentCondition(TutorialCondition.MakeGround)) return;
        if (trailLength < 0.55f) return;
        currentActionCount++;
    }

    private void OnAttackHitTarget(bool isSkill)
    {
        if (lastHitCountedFrame == Time.frameCount) return;

        if (IsCurrentCondition(TutorialCondition.Attack) ||
            (IsCurrentCondition(TutorialCondition.Skill) && isSkill))
        {
            lastHitCountedFrame = Time.frameCount;
            currentActionCount++;
        }
    }

    private void OnStanceChanged(PlayerStatus.Stance newStance)
    {
        if (!IsCurrentCondition(TutorialCondition.StanceChange)) return;
        if (newStance == lastObservedStance) return;

        lastObservedStance = newStance;
        currentActionCount++;
    }

    private bool IsCurrentCondition(TutorialCondition expected)
    {
        return isStepActive &&
               !isStepCompleted &&
               currentStepIndex >= 0 &&
               currentStepIndex < steps.Count &&
               steps[currentStepIndex].condition == expected;
    }

    private static bool HasNearbyEnemyTarget(float radius)
    {
        if (Player.instance == null) return false;
        Vector3 p = Player.instance.transform.position;
        float sqrRadius = radius * radius;

        EnemyStatus[] enemies = FindObjectsByType<EnemyStatus>(FindObjectsSortMode.None);
        for (int i = 0; i < enemies.Length; i++)
        {
            EnemyStatus e = enemies[i];
            if (e == null || !e.gameObject.activeInHierarchy || e.CurrentHP <= 0) continue;
            if ((e.transform.position - p).sqrMagnitude <= sqrRadius)
            {
                return true;
            }
        }
        return false;
    }

    #endregion

    #region Completion & UI Presentation

    private IEnumerator CompleteStepRoutine(TutorialStep step)
    {
        isStepCompleted = true;

        if (!string.IsNullOrEmpty(step.stepName))
        {
            completedStepNames.Add(step.stepName);
            SaveManager.MarkDirty();
        }

        // 구간 마지막 단계라면 봉인 장벽 즉시 해체 연출 재생
        SyncBarriersWithCompletedSteps(playEffect: true);

        if (AudioManager.instance != null)
        {
            AudioManager.instance.PlayTutorialClear();
        }

        if (uiStyler != null)
        {
            uiStyler.ShowCompleted("완료");
        }

        float holdTime = Mathf.Max(0.95f, step.delayBeforeNext);
        yield return new WaitForSeconds(holdTime);

        if (step.closeOnComplete)
        {
            isStepActive = false;
            TryStartNextQueuedStepOrHide();
        }
        else
        {
            StartStep(currentStepIndex + 1);
        }
    }

    private void TryStartNextQueuedStepOrHide()
    {
        while (pendingStepQueue.Count > 0)
        {
            int nextQueued = pendingStepQueue.Dequeue();
            if (nextQueued >= 0 && nextQueued < steps.Count)
            {
                string nextName = steps[nextQueued].stepName;
                if (string.IsNullOrEmpty(nextName) || !completedStepNames.Contains(nextName))
                {
                    StartStep(nextQueued);
                    return;
                }
            }
        }

        isStepActive = false;
        currentStepIndex = -1;
        HideTutorialCard();
    }

    private void ShowStepOnCard(int index, TutorialStep step)
    {
        if (UI.Instance == null) return;

        string dialogue = KeyBindingManager.FormatTutorialText(step.dialogueText);
        UI.Instance.ShowDialogue(dialogue);
        if (UI.Instance.talkPanel != null)
        {
            uiStyler = TutorialUIStyler.AttachOrGet(UI.Instance.talkPanel, UI.Instance.talkText);
        }

        EvaluateStepProgress(step, out float initialProgress, out string initialBadge);
        if (step.condition == TutorialCondition.None)
        {
            initialBadge = "클릭 / Enter";
        }

        if (uiStyler != null)
        {
            string title = !string.IsNullOrEmpty(step.stepTitle) ? step.stepTitle : step.stepName;
            uiStyler.ShowStep(
                index + 1,
                steps.Count,
                title,
                dialogue,
                initialProgress,
                initialBadge,
                showSkip: IsTutorialSceneActive,
                onSkipClick: RequestSkipFromUI);
        }
    }

    private void HideTutorialCard()
    {
        if (UI.Instance != null)
        {
            UI.Instance.HideDialogue();
        }
    }

    private Coroutine tipCoroutine;

    private void StartTipRoutine(string title, string message, float duration)
    {
        if (isStepActive) return;

        if (tipCoroutine != null)
        {
            StopCoroutine(tipCoroutine);
        }
        tipCoroutine = StartCoroutine(ShowTipRoutine(title, message, duration));
    }

    private IEnumerator ShowTipRoutine(string title, string message, float duration)
    {
        if (UI.Instance == null) yield break;

        UI.Instance.ShowDialogue(message);
        if (UI.Instance.talkPanel != null)
        {
            uiStyler = TutorialUIStyler.AttachOrGet(UI.Instance.talkPanel, UI.Instance.talkText);
            uiStyler?.ShowTip(title, message);
        }

        yield return new WaitForSeconds(Mathf.Max(1.5f, duration));

        tipCoroutine = null;
        if (!isStepActive)
        {
            HideTutorialCard();
        }
    }

    private static IEnumerator ShowStandaloneTipRoutine(string title, string message, float duration)
    {
        if (UI.Instance == null) yield break;

        UI.Instance.ShowDialogue(message);
        if (UI.Instance.talkPanel != null)
        {
            TutorialUIStyler styler = TutorialUIStyler.AttachOrGet(UI.Instance.talkPanel, UI.Instance.talkText);
            styler?.ShowTip(title, message);
        }

        yield return new WaitForSeconds(Mathf.Max(1.5f, duration));

        if (UI.Instance != null)
        {
            UI.Instance.HideDialogue();
        }
    }

    #endregion

    #region Tutorial Skip

    public static bool HandleEscape()
    {
        if (!IsSkipConfirmOpen) return false;
        Instance.CloseSkipConfirmModal();
        return true;
    }

    public void RequestSkipFromUI()
    {
        if (isSkippingTutorial) return;
        if (GameManager.instance != null && GameManager.instance.IsTransitioning) return;

        if (IsTutorialSceneActive)
        {
            OpenSkipConfirmModal();
        }
    }

    public void OpenSkipConfirmModal()
    {
        if (isSkippingTutorial || !IsTutorialSceneActive) return;

        Transform canvasTf = GetOverlayCanvasTransform();
        if (canvasTf == null)
        {
            ConfirmSkipTutorial();
            return;
        }

        EnsureSkipConfirmPanel(canvasTf);
        if (skipConfirmPanel == null)
        {
            ConfirmSkipTutorial();
            return;
        }

        if (!skipConfirmPanel.activeSelf)
        {
            bool alreadyPaused = GameManager.instance != null && GameManager.instance.isSetting;
            if (!alreadyPaused)
            {
                pausedBySkipModal = true;
                Time.timeScale = 0f;
                if (GameManager.instance != null) GameManager.instance.isSetting = true;
                if (AudioManager.instance != null) AudioManager.instance.PauseSFX();
                if (Player.instance != null) Player.instance.CloseSetting();
            }
            else
            {
                pausedBySkipModal = false;
            }
        }

        skipConfirmPanel.transform.SetAsLastSibling();
        skipConfirmPanel.SetActive(true);
        SettingsUIStyler.ClearEventSelection();
    }

    public void CloseSkipConfirmModal()
    {
        if (skipConfirmPanel != null)
        {
            skipConfirmPanel.SetActive(false);
        }

        if (pausedBySkipModal)
        {
            pausedBySkipModal = false;
            Time.timeScale = 1f;
            if (GameManager.instance != null) GameManager.instance.isSetting = false;
            if (AudioManager.instance != null) AudioManager.instance.ResumeSFX();
        }

        SettingsUIStyler.ClearEventSelection();
    }

    public void ConfirmSkipTutorial()
    {
        if (isSkippingTutorial) return;
        isSkippingTutorial = true;

        if (skipConfirmPanel != null)
        {
            skipConfirmPanel.SetActive(false);
        }

        CloseActiveMenuOverlays();

        pausedBySkipModal = false;
        Time.timeScale = 1f;
        if (GameManager.instance != null)
        {
            GameManager.instance.isSetting = false;
        }
        if (AudioManager.instance != null)
        {
            AudioManager.instance.ResumeSFX();
        }

        StopAllCoroutines();
        tipCoroutine = null;

        for (int i = 0; i < steps.Count; i++)
        {
            TutorialStep step = steps[i];
            if (step != null && !string.IsNullOrEmpty(step.stepName) && step.stepName != "발판")
            {
                completedStepNames.Add(step.stepName);
            }
        }

        SyncBarriersWithCompletedSteps(playEffect: false);
        isStepActive = false;
        isStepCompleted = false;
        currentStepIndex = -1;
        pendingStepQueue.Clear();
        HideTutorialCard();

        if (Player.instance != null)
        {
            Player.instance.ResetStateOnSceneLoad();
            if (Player.instance.status != null)
            {
                Player.instance.status.ResetStatus();
            }
        }

        SettingsUIStyler.ClearEventSelection();

        if (GameManager.instance != null)
        {
            GameManager.instance.LoadScene("Red");
        }
        else
        {
            SceneManager.LoadSceneAsync("Red");
        }
    }

    private static void CloseActiveMenuOverlays()
    {
        if (UI.Instance != null && UI.Instance.settingPanel != null)
        {
            Transform kbTf = UI.Instance.settingPanel.transform.Find("KeyBindingPanel");
            if (kbTf != null)
            {
                KeyBindingPanel kbPanel = kbTf.GetComponent<KeyBindingPanel>();
                if (kbPanel != null && kbPanel.IsOpen)
                {
                    kbPanel.Close();
                }
            }
            UI.Instance.settingPanel.SetActive(false);
        }

        if (Player.instance != null)
        {
            Player.instance.CloseSetting();
        }
    }

    private static Transform GetOverlayCanvasTransform()
    {
        if (UI.Instance != null)
        {
            if (UI.Instance.settingPanel != null && UI.Instance.settingPanel.transform.parent != null)
            {
                return UI.Instance.settingPanel.transform.parent;
            }
            if (UI.Instance.talkPanel != null && UI.Instance.talkPanel.transform.parent != null)
            {
                return UI.Instance.talkPanel.transform.parent;
            }
        }
        if (Player.instance != null && Player.instance.canvas != null)
        {
            return Player.instance.canvas.transform;
        }
        Canvas canvas = FindFirstObjectByType<Canvas>();
        return canvas != null ? canvas.transform : null;
    }

    private void EnsureSkipConfirmPanel(Transform canvasTf)
    {
        if (skipConfirmPanel != null) return;

        Transform existing = canvasTf.Find("TutorialSkipConfirmPanel");
        if (existing != null)
        {
            skipConfirmPanel = existing.gameObject;
            return;
        }

        GameObject panelObj = new GameObject("TutorialSkipConfirmPanel", typeof(RectTransform), typeof(Image));
        panelObj.layer = canvasTf.gameObject.layer;
        panelObj.transform.SetParent(canvasTf, false);

        RectTransform panelRt = panelObj.GetComponent<RectTransform>();
        panelRt.anchorMin = Vector2.zero;
        panelRt.anchorMax = Vector2.one;
        panelRt.offsetMin = Vector2.zero;
        panelRt.offsetMax = Vector2.zero;

        Image backdropImg = panelObj.GetComponent<Image>();
        backdropImg.color = new Color(0.06f, 0.05f, 0.05f, 0.74f);
        backdropImg.raycastTarget = true;

        GameObject boardObj = new GameObject("ConfirmBoard", typeof(RectTransform), typeof(Image));
        boardObj.layer = panelObj.layer;
        boardObj.transform.SetParent(panelObj.transform, false);

        RectTransform boardRt = boardObj.GetComponent<RectTransform>();
        boardRt.anchorMin = new Vector2(0.5f, 0.5f);
        boardRt.anchorMax = new Vector2(0.5f, 0.5f);
        boardRt.pivot = new Vector2(0.5f, 0.5f);
        boardRt.anchoredPosition = Vector2.zero;
        boardRt.sizeDelta = new Vector2(580f, 350f);

        Image boardImg = boardObj.GetComponent<Image>();
        Sprite parchment = SettingsUIStyler.GetParchmentFrameSprite();
        if (parchment != null)
        {
            boardImg.sprite = parchment;
            boardImg.type = Image.Type.Sliced;
            boardImg.pixelsPerUnitMultiplier = 1f;
            boardImg.color = Color.white;
        }
        else
        {
            boardImg.color = new Color(0.92f, 0.84f, 0.72f, 1f);
        }

        TMP_FontAsset tmpFont = SettingsUIStyler.GetPixelTmpFont(canvasTf);
        Color inkDark = new Color(0.22f, 0.12f, 0.10f, 1f);

        SettingsUIStyler.EnsureTmpLabel(
            boardObj.transform,
            "TitleText",
            "튜토리얼 스킵",
            tmpFont,
            32f,
            inkDark,
            new Vector2(0.5f, 0.5f),
            new Vector2(0f, 118f),
            new Vector2(460f, 46f),
            TextAlignmentOptions.Center);

        SettingsUIStyler.EnsureDividerRule(boardObj.transform, "HeaderRule", 82f);

        TMP_Text messageText = SettingsUIStyler.EnsureTmpLabel(
            boardObj.transform,
            "MessageText",
            "튜토리얼을 건너뛰고\n본 게임을 바로 시작하시겠습니까?",
            tmpFont,
            23f,
            inkDark,
            new Vector2(0.5f, 0.5f),
            new Vector2(0f, 8f),
            new Vector2(490f, 110f),
            TextAlignmentOptions.Center);
        messageText.lineSpacing = 8f;
        messageText.textWrappingMode = TextWrappingModes.Normal;

        Transform frameTf = UI.Instance != null && UI.Instance.settingPanel != null
            ? UI.Instance.settingPanel.transform.Find("Scroll View")
            : null;
        Sprite normalBtnSprite = SettingsUIStyler.GetButtonSprite(frameTf);
        Sprite dangerBtnSprite = SettingsUIStyler.FindSpriteByName("Chroma_Button_Red")
            ?? SettingsUIStyler.FindSpriteByName("Chroma_Button_Danger")
            ?? normalBtnSprite;

        Button yesBtn = SettingsUIStyler.EnsureDisplayButton(
            boardObj.transform,
            "YesButton",
            new Vector2(-120f, -104f),
            new Vector2(200f, 62f),
            normalBtnSprite,
            Color.white);
        SettingsUIStyler.EnsureTmpButtonLabel(yesBtn.transform, "예", tmpFont, 26f);
        yesBtn.onClick.AddListener(ConfirmSkipTutorial);

        Button noBtn = SettingsUIStyler.EnsureDisplayButton(
            boardObj.transform,
            "NoButton",
            new Vector2(120f, -104f),
            new Vector2(200f, 62f),
            dangerBtnSprite,
            Color.white);
        TMP_Text noLabel = SettingsUIStyler.EnsureTmpButtonLabel(noBtn.transform, "아니오", tmpFont, 26f);
        if (dangerBtnSprite != normalBtnSprite)
        {
            noLabel.color = new Color(0.98f, 0.92f, 0.88f, 1f);
            noLabel.outlineColor = new Color(0.24f, 0.10f, 0.09f, 0.9f);
            noLabel.outlineWidth = 0.16f;
        }
        noBtn.onClick.AddListener(CloseSkipConfirmModal);

        panelObj.SetActive(false);
        skipConfirmPanel = panelObj;
    }

    #endregion
}
