using System.Collections.Generic;
using NUnit.Framework;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class PlayerInputScript : MonoBehaviour
{
    private Player player;
    private static EventSystem cachedEventSystem;
    private static PointerEventData cachedPointerData;
    private static readonly List<RaycastResult> uiRaycastResults = new List<RaycastResult>();

    public static bool IsPointerOverInteractiveUI()
    {
        EventSystem eventSystem = EventSystem.current;
        if (eventSystem == null)
        {
            return false;
        }

        if (cachedPointerData == null || cachedEventSystem != eventSystem)
        {
            cachedEventSystem = eventSystem;
            cachedPointerData = new PointerEventData(eventSystem);
        }

        cachedPointerData.Reset();
        cachedPointerData.position = Mouse.current != null
            ? Mouse.current.position.ReadValue()
            : (Vector2)Input.mousePosition;

        uiRaycastResults.Clear();
        eventSystem.RaycastAll(cachedPointerData, uiRaycastResults);
        if (uiRaycastResults.Count == 0)
        {
            return false;
        }

        GameObject topHit = uiRaycastResults[0].gameObject;
        if (topHit == null)
        {
            return false;
        }

        return ExecuteEvents.GetEventHandler<IPointerClickHandler>(topHit) != null
            || ExecuteEvents.GetEventHandler<IPointerDownHandler>(topHit) != null;
    }


    private void Awake()
    {
        player = GetComponent<Player>();
    }

    private bool EnsurePlayerReady()
    {
        if (player == null)
        {
            player = GetComponent<Player>();
        }
        return player != null && player.status != null;
    }

    //플레이어 이동
    public void ActionMove(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        //이동 키 변화 감지 시 true
        player.isCanMove = true;
        //사망 시에는 입력 무시
        if (player.status.HP <= 0)
        {
            return;
        }
        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }
        //키 입력 시작
        if (context.started)
        {
            player.inputVec.x = context.ReadValue<Vector2>().x * player.status.speed;

            if (player.status.CanMove)
            {
                player.anim.SetBool("IsWalk", true);
                player.rigid.linearVelocityX = player.inputVec.x;
            }
        }
        //키 입력 종료
        if (context.canceled)
        {
            if (player.status.CanMove)
            {
                player.anim.SetBool("IsWalk", false);
            }
            player.inputVec.x = 0;
        }
    }

    //플레이어 급강하
    public void ActionDown(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        //이동 키 변화 감지 시 true
        player.isCanMove = true;
        //이동 제한 조건식
        if (player.status.HP <= 0 || !player.status.CanMove || player.IsGrounded())
        {
            return;
        }

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        if (context.started)
        {
            if(player.rigid.linearVelocityY > -player.speed * 2)
                player.rigid.linearVelocityY = -player.speed * 2;
        }
    }

    //플레이어 점프
    public void ActionJump(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        //점프 제한 조건식
        if (player.status.HP <= 0 || !player.status.CanMove)
        {
            return;
        }

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        if (context.started)
        {
            //점프 키 입력을 1회로 한정
            if (player.jumpCount > 1)
            {
                //점프 가속 초기화
                player.rigid.linearVelocityY = 0;

                player.rigid.AddForceY(player.status.jumpForce, ForceMode2D.Impulse);

                player.JumpAnimUpdate(true);
                player.jumpCount--;

                // 점프 효과음 재생
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySFX(AudioManager.SFX.PlayerJump);
                    GameObject particle = ParticleManager.Instance.Get("Player_Jump", transform.position, Quaternion.identity);
                    particle.transform.position = transform.position - new Vector3(0, 0.5f, 0);
                }
            }
        }
        if (context.canceled)
        {
            //키 입력 종료 시 Y 속도값 0
            if (player.rigid.linearVelocityY > 0 && player.jumpCount >= 1)
                player.rigid.linearVelocityY = 0;
        }
    }

    public void ActionInteract(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        if(context.started && player.interactable != null)
        {
            player.interactable.Interact();
        }
    }

    //대시 키 받아오기
    public void ActionDash(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        if (context.canceled)
        {
            bool wasDashReady = player.isDashReady;
            player.isDashReady = false;
            player.DashLine();

            if (!wasDashReady || player.status.HP <= 0 || !player.status.CanMove)
            {
                return;
            }
            if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
            {
                return;
            }

            if (player.jumpCount == 1)
            {
                //마우스 방향 구하기
                Vector2 dir = (Vector2)(player.mouse.transform.position - player.transform.position);

                //normalized된 방향으로 AddForce
                player.rigid.linearVelocity = Vector2.zero;
                player.rigid.AddForce(dir.normalized * player.status.dashForce, ForceMode2D.Impulse);
                
                // 대시 효과음 재생
                if (AudioManager.instance != null)
                {
                    AudioManager.instance.PlaySFX(AudioManager.SFX.PlayerDash);
                }

                //키 입력 영향 임시 제한
                player.isCanMove = false;

                player.SpriteFlip();
                player.JumpAnimUpdate(true);
                if(!player.dashParticle.activeSelf)
                    player.dashParticle.SetActive(true);
                else
                {
                    player.dashParticle.SetActive(false);
                    player.dashParticle.SetActive(true);
                }

                player.jumpCount--;
                TutorialManager.NotifyAirDashPerformed();
            }
            return;
        }

        if (player.status.HP <= 0 || !player.status.CanMove)
        {
            return;
        }

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        if (context.started)
        {
            player.isDashReady = true;
        }
    }

    //공격 키 받아오기
    public void ActionAttack(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady() || player.cursorObject == null || player.cursor == null)
        {
            return;
        }

        if (player.status.HP <= 0 || !player.status.CanMove)
        {
            return;
        }

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        //스킬과 일반 공격 구분
        //각각 키 입력 변화 시 오브젝트 스크립트 + trail 호출
        //스킬 오브젝트 Component 호출
        TrailRenderer trail = player.cursorObject.GetComponent<TrailRenderer>();
        if (context.started && !IsPointerOverInteractiveUI())
        {
            // 우클릭(발판) 선을 그리는 중이었다면 즉시 발동 후 좌클릭 그리기로 전환
            if (player.groundCursor != null && player.groundCursor.isMove)
            {
                player.ActiveAttack(player.groundCursor);
            }

            bool canStart = player.isSkill
                ? (player.status.specialInk > 3 && player.status.specialInk >= player.status.LeftClickSkillInkCost)
                : (player.status.ink > 5 && player.status.ink >= player.status.LeftClickInkCost);

            if (canStart)
            {
                float prevRatio;
                float afterRatio;
                if (player.isSkill)
                {
                    prevRatio = player.status.maxSpecialInk > 0f ? player.status.specialInk / player.status.maxSpecialInk : 0f;
                    player.status.specialInk = Mathf.Max(0f, player.status.specialInk - player.status.LeftClickSkillInkCost);
                    afterRatio = player.status.maxSpecialInk > 0f ? player.status.specialInk / player.status.maxSpecialInk : 0f;
                }
                else
                {
                    prevRatio = player.status.maxInk > 0f ? player.status.ink / player.status.maxInk : 0f;
                    player.status.ink = Mathf.Max(0f, player.status.ink - player.status.LeftClickInkCost);
                    afterRatio = player.status.maxInk > 0f ? player.status.ink / player.status.maxInk : 0f;
                }
                player.InkUIUpdate();
                TriggerInkClickBurst(player.isSkill, prevRatio, afterRatio);

                //초기화 (앞으로 그릴 새 선에만 현재 스탠스 색상 적용)
                player.cursorObject.transform.position = player.mouse.transform.position;
                trail.startWidth = 0.25f;
                player.cursor.mouse = player.mouse;
                trail.Clear();
                trail.colorGradient = player.status.ChangeStance(player.status.currentStance);
                player.cursor.isMove = true;
                player.cursor.lifeTime = 0;
            }
        }
        if (context.canceled && player.cursor.isMove)
        {
            player.ActiveAttack(player.cursor);
        }
    }

    //키 입력 종료 시 UI의 상태에 따른 스탠스 변환
    public void ActionStance(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        if (context.started)
        {
            if (player.status.HP <= 0 || !player.status.CanMove)
            {
                return;
            }

            if(GameManager.instance != null)
            {
                if(GameManager.instance.isSetting)
                {
                    return;
                }
            }

            if (UI.Instance != null)
            {
                UI.Instance.ActivePal(true);
            }
        }
        if (context.canceled)
        {
            if (UI.Instance != null)
            {
                UI.Instance.ActivePal(false);
            }

            if (player.status.HP <= 0 || !player.status.CanMove)
            {
                return;
            }

            if(GameManager.instance != null)
            {
                if(GameManager.instance.isSetting)
                {
                    return;
                }
            }

            TrailRenderer trail = player.cursorObject.GetComponent<TrailRenderer>();
            TrailRenderer groundTrail = player.groundLine.GetComponent<TrailRenderer>();

            // 이미 활성화되어 사라지는 중인 선만 보호하고, 대기 중이거나 현재 그리고 있는 선은 새 스탠스 색상 적용
            bool cursorDrawing = player.cursor != null && player.cursor.isMove;
            bool cursorFading = player.cursor != null && !cursorDrawing && player.cursor.lifeTime > 0f;
            bool groundDrawing = player.groundCursor != null && player.groundCursor.isMove;
            bool groundFading = player.groundCursor != null && !groundDrawing && player.groundCursor.lifeTime > 0f;

            if (!cursorFading && trail != null)
            {
                if (!cursorDrawing)
                {
                    trail.Clear();
                }
                trail.colorGradient = player.status.ChangeStance(player.status.currentStance);
                PaintVFX cursorVfx = player.cursorObject.GetComponent<PaintVFX>();
                if (cursorVfx != null)
                {
                    cursorVfx.RefreshActiveDrawingColor();
                }
            }
            if (!groundFading && groundTrail != null)
            {
                if (!groundDrawing)
                {
                    groundTrail.Clear();
                }
                groundTrail.colorGradient = player.status.ChangeStance(player.status.currentStance);
                PaintVFX groundVfx = player.groundLine.GetComponent<PaintVFX>();
                if (groundVfx != null)
                {
                    groundVfx.RefreshActiveDrawingColor();
                }
            }
            player.RefreshSkillParticle(playActivationBurst: player.isSkill);

            StatusImage.instance.ChangeImage((int)player.status.currentStance, player.isSkill);
            TutorialManager.NotifyStanceChanged(player.status.currentStance);
        }
    }

    //원 버튼으로 On/Off
    public void ActionSkill(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        if (player.status.HP <= 0 || !player.status.CanMove)
        {
            return;
        }
        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }
        if(player.status.currentCoolTime < player.status.coolTime)
        {
            return;
        }

        if (context.started)
        {
            if ((player.cursor != null && player.cursor.isMove) || (player.groundCursor != null && player.groundCursor.isMove))
            {
                return;
            }

            if (!player.isSkill)
                player.SkillBool(true);
            else
                player.SkillBool(false);
            StatusImage.instance.ChangeImage((int)player.status.currentStance, player.isSkill);
            TutorialManager.NotifyStanceChanged(player.status.currentStance);
        }
    }

    public void ActionMakeGround(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady() || player.groundLine == null || player.groundCursor == null)
        {
            return;
        }

        if (player.status.HP <= 0 || !player.status.CanMove)
        {
            return;
        }

        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        //스킬과 일반 공격 구분
        //각각 키 입력 변화 시 오브젝트 스크립트 + trail 호출
        //스킬 오브젝트 Component 호출
        TrailRenderer trail = player.groundLine.GetComponent<TrailRenderer>();
        if (context.started && !IsPointerOverInteractiveUI())
        {
            // 좌클릭(공격) 선을 그리는 중이었다면 즉시 발동 후 우클릭 그리기로 전환
            if (player.cursor != null && player.cursor.isMove)
            {
                player.ActiveAttack(player.cursor);
            }

            if (player.status.specialInk > 3
                && player.status.specialInk >= player.status.RightClickInkCost)
            {
                float prevRatio = player.status.maxSpecialInk > 0f ? player.status.specialInk / player.status.maxSpecialInk : 0f;
                player.status.specialInk = Mathf.Max(0f, player.status.specialInk - player.status.RightClickInkCost);
                float afterRatio = player.status.maxSpecialInk > 0f ? player.status.specialInk / player.status.maxSpecialInk : 0f;
                player.InkUIUpdate();
                TriggerInkClickBurst(true, prevRatio, afterRatio);

                //초기화 (앞으로 그릴 새 선에만 현재 스탠스 색상 적용)
                player.groundLine.transform.position = player.mouse.transform.position;
                trail.startWidth = 0.25f;
                player.groundCursor.mouse = player.mouse;
                trail.Clear();
                trail.colorGradient = player.status.ChangeStance(player.status.currentStance);
                player.groundCursor.isMove = true;
                player.groundCursor.lifeTime = 0;
            }
        }
        if (context.canceled && player.groundCursor.isMove)
        {
            player.ActiveAttack(player.groundCursor);
        }
    }

    private static void TriggerInkClickBurst(bool isSpecial, float prevRatio, float afterRatio)
    {
        if (prevRatio <= afterRatio + 0.0001f) return;
        UI.Instance?.PlayInkSpendBurst(isSpecial, prevRatio, afterRatio);
        InkCursorGauge.NotifyClickSpendBurst(isSpecial, prevRatio, afterRatio);
    }



    public void ActionMenu(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady()) return;

        if(context.started)
        {
            // 키 설정 패널이 열려 있으면 ESC 는 그 패널에서 처리
            if (KeyBindingPanel.HandleEscape())
            {
                return;
            }

            if (TutorialManager.HandleEscape())
            {
                return;
            }

            if (player.canvas != null)
            {
                GameStarting gameStarting = player.canvas.GetComponent<GameStarting>();
                if (gameStarting != null)
                {
                    if (gameStarting.IsQuitWarningOpen)
                    {
                        gameStarting.CloseQuitWarning();
                        return;
                    }
                    if (gameStarting.GuidePanel != null && gameStarting.GuidePanel.activeSelf)
                    {
                        gameStarting.CloseGuide();
                        return;
                    }
                    if (gameStarting.licensePanel != null && gameStarting.licensePanel.activeSelf)
                    {
                        gameStarting.CloseLicense();
                        return;
                    }
                }
            }

            player.settingPanel.SetActive(!player.settingPanel.activeSelf);
            if(GameManager.instance != null)
            {
                GameManager.instance.PauseOnOff();
            }
        }
    }
    public void ActionGuideLine(InputAction.CallbackContext context)
    {
        if (!EnsurePlayerReady() || player.guideLine == null) return;
        if (GameManager.instance != null && (GameManager.instance.isSetting || GameManager.instance.IsTransitioning))
        {
            return;
        }

        if(context.started)
        {
            player.guideLine.SetActive(player.guideLine.activeSelf ? false : true);
            TutorialManager.NotifyGuideLineToggled();
        }
    }
}
