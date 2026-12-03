# Project Mouse (CHROMA) — C# 스크립트 및 핵심 알고리즘 총정리

> **대상 프로젝트**: `Project_Mouse/Project` (Unity 6 URP 2D, 32-bit 픽셀 아트 액션 플랫포머)  
> **분석 범위**: `Assets/Script/` 하위 **전체 132개 `.cs` 스크립트** 전수 분석 (`SW` 23개 · `ACY` 83개 · `KKH` 11개 · `KSW` 15개)

---

## 목차

- **PART 1 (우선순위 1) — 핵심 3대 게임플레이 시스템**
  1. [선 그리기의 원리 (Line Drawing & Ink System)](#1-선-그리기의-원리-line-drawing--ink-system)
  2. [적의 이동 및 공격 방식 (Enemy & Boss AI)](#2-적의-이동-및-공격-방식-enemy--boss-ai)
  3. [맵의 작동 방식 (Zone Streaming, Camera, Gimmick/Trap & Persistence)](#3-맵의-작동-방식-zone-streaming-camera-gimmicktrap--persistence)
- **PART 2 (우선순위 2) — 플레이어 · UI · 사운드 · 이펙트 · 컷씬**
  4. [플레이어의 이동 및 전투 상태 머신](#4-플레이어의-이동-및-전투-상태-머신)
  5. [UI 및 설정 시스템](#5-ui-및-설정-시스템)
  6. [사운드 시스템](#6-사운드-시스템)
  7. [이펙트(VFX) 및 파티클 풀링 시스템](#7-이펙트vfx-및-파티클-풀링-시스템)
  8. [컷씬 및 튜토리얼 시스템](#8-컷씬-및-튜토리얼-시스템)
- **PART 3 — 전체 132개 C# 스크립트 파일 인덱스**
  9. [폴더별 전체 `.cs` 요약표](#9-전체-132개-cs-스크립트-파일-인덱스)

---

## 전체 시스템 아키텍처 개요

```mermaid
flowchart TB
    Input["PlayerInputScript / KeyBindingManager"] --> Player["Player & PlayerStatus (DontDestroyOnLoad)"]
    Player --> Line["선 그리기 파이프라인 (AttackCursor → Paint → EdgeCollider2D / PaintVFX)"]
    Line --> Combat["전투 인터페이스 (IDamageable / IHitReaction / IStunnable / IBindable)"]
    Combat --> Enemy["EnemyStatus & 일반 적 6종 / 보스 4종 + Bullet 7종"]
    Map["ZoneManager / Zone / ConfinerZone / CameraSetting"] <--> Save["SaveManager & PersistentEntity (JSON)"]
    Map <--> Gimmick["Gimmick & Trap (Lever / PressurePlate / Wall / Bomb / Spike)"]
    Game["GameManager (비동기 씬 전환 / 일시정지)"] <--> Save
    Game <--> UI["UI / PlayerHudStyler / BossUIStyler / PalRadialSelector"]
    Audio["AudioManager / SoundControl / BGMChanger"] <--> Game
    Pool["PoolingManager & ParticleManager (독립 풀링)"] --> Enemy
    Pool --> VFX["절차적 32-bit 픽셀 VFX & 해저드"]
    Cutscene["BossIntroCutscene / TutorialManager"] --> Player
    Cutscene --> Enemy
```

---

# PART 1. 핵심 3대 시스템 (우선순위 1)

---

## 1. 선 그리기의 원리 (Line Drawing & Ink System)

이 게임의 핵심 메커닉은 **마우스로 화면에 그린 궤적(`TrailRenderer`)을 실시간으로 물리 콜라이더(`EdgeCollider2D`)로 베이킹**하여, 좌클릭은 **공격 판정 선(`isTrigger = true`)**, 우클릭은 **밟고 설 수 있는 고체 발판(`isTrigger = false`, 태그 `"Ground"`)**으로 활용하는 구조입니다.

### 1.1 전체 파이프라인

```mermaid
sequenceDiagram
    participant Mouse as AttackCursor (반경 15 클램프)
    participant Input as PlayerInputScript
    participant Player as Player / PlayerStatus
    participant Paint as Paint (Trail + EdgeCollider2D)
    participant VFX as PaintVFX / InkCursorGauge

    Mouse->>Mouse: ScreenToWorldPoint 후 플레이어 중심 반경 15f 원형 클램프
    Input->>Input: UI 레이캐스트 차단 & 좌/우클릭 핫 스위칭 검사
    Input->>Player: 잉크 최소치 검증 & 클릭 초기 고정 비용 차감
    Input->>VFX: 도넛 게이지 & HUD 클릭-소모 버스트 재생
    Input->>Paint: trail.Clear(), 스탠스 그라디언트 적용, isMove = true
    loop FixedUpdate (드로잉 중)
        Paint->>Paint: mouse 좌표 추적, TrailRenderer 정점(최대 2000) 기록 & lastLength 계산
        Player->>Player: lastLength * drawInkCostMultiplier만큼 잉크 연속 차감
        Paint->>VFX: 0.45 유닛 이동마다 붓끝 잉크 방울 방출
    end
    Note over Input,Player: 버튼 릴리즈 / 반대 클릭 전환 / 잉크 고갈 시 ActiveAttack()
    Player->>Player: 공격 선이면 DamageCalculate()로 스킬·잔여 잉크 보너스 계산
    Player->>Paint: SetColliderPointsFromTrail() — 월드 정점을 로컬 변환해 EdgeCollider2D.points 베이킹
    Paint->>VFX: OnActivate() — 공격(폭 팽창+배경 얼룩 풀) / 발판(응고→고체→기화+2.5D 명암)
    Paint->>Paint: lifeTime(0.5s) 감쇠 → 0 도달 시 EdgeCollider2D 비활성화
```

1. **사거리 제한 커서 (`AttackCursor.cs`)**
   - `Camera.main.ScreenToWorldPoint(Input.mousePosition)`과 플레이어(`target`) 사이 거리가 `range = 15f`를 넘으면 `target.position + dir.normalized * range`로 원형 클램프합니다.
2. **입력 가드 & 좌/우클릭 핫 스위칭 (`PlayerInputScript.cs`)**
   - `IsPointerOverInteractiveUI()`로 `EventSystem.RaycastAll` 최상단 히트가 `IPointerClickHandler` 또는 `IPointerDownHandler`를 가지면 그리기를 차단합니다.
   - **핫 스위칭**: 좌클릭 시작 시 우클릭 발판(`groundCursor.isMove`)을 그리고 있었다면 `player.ActiveAttack(groundCursor)`로 즉시 발동시킨 뒤 공격 선 그리기로 전환합니다(반대 방향도 동일).
3. **정점 추적 및 동적 `EdgeCollider2D` 베이킹 (`Paint.cs`)**
   - `Start()`에서 `trail.time = 9999`로 설정해 그리는 중 정점이 소실되지 않게 합니다.
   - `FixedUpdate()`에서 사전 할당된 `Vector3[2000]` 버퍼에 `trail.GetPositions(trailPositions)`를 복사해 전체 길이 `trailLength`($\sum \|P_i - P_{i-1}\|$)와 직전 추가 세그먼트 길이 `lastLength`($\|P_{N-1} - P_{N-2}\|$)를 갱신합니다.
   - 발동 시 `SetColliderPointsFromTrail()`이 정점 수 `>= 2`를 확인한 뒤 각 월드 정점을 `transform.InverseTransformPoint(trailPositions[i])`로 로컬 좌표 변환해 `col.points`에 대입하고 `col.enabled = true`로 전환합니다.
   - `lifeTime = 0.5f`가 매 `FixedUpdate`마다 감소하며 `0`이 되면 `col.enabled = false`, `trail.startWidth = 0`으로 정리합니다.
4. **공격 선 vs 발판 선 분기 (`Paint.OnTriggerEnter2D`, `Player.ActiveAttack`)**
   - **발판 선 (`!col.isTrigger` 또는 `"Ground"` 태그)**: 물리 충돌 플랫폼으로 동작하며 `OnTriggerEnter2D` 진입 시 즉시 `return`합니다. 또한 `ActiveAttack`에서 `!isGroundCursor && isSkill` 조건을 검사해 **스킬 활성화 상태에서 우클릭으로 발판을 그려도 W 스킬 상태가 소모되지 않도록 분리**되어 있습니다.
   - **공격 선 (`col.isTrigger == true`)**: `"Player"`를 제외한 `IDamageable` 충돌 시:
     - 스킬 적중이면 `TakeDamage()` 직전에 `enemyStatus.SuppressNextHitParticle()`를 호출해 일반 피격 파티클을 억제하고 스탠스별 스킬 효과 발동:
       - **Red**: 2배 이상 강화 배율(데미지 공식 반영) + `SkillHitParticles.SpawnRedPowerHit`
       - **Green**: `playerStatus.Heal(2)` + `SkillHitParticles.SpawnGreenHealHit` (베지어 흡수 오브)
       - **Blue**: `IStunnable.ApplyStun(1.5f)` (1.5초 스턴) + `SkillHitParticles.SpawnBlueShockHit`
       - **White**: `SkillHitParticles.SpawnWhiteSkillHit`

### 1.2 잉크 소모 · 자동 충전 알고리즘 (`PlayerStatus.cs`, `Player.cs`, `PlayerInputScript.cs`)

| 행동 | 사용 자원 | 시작 가능 조건 | 클릭 시작 고정 소모 | 드로잉 거리당 연속 소모 |
|---|---|---|---|---|
| **좌클릭 일반 공격** | `ink` | `ink > 5` && `ink >= LeftClickInkCost` | `maxInk × 0.125` (1/8) | `lastLength × 0.5` |
| **좌클릭 스킬 공격** (`isSkill`) | `specialInk` | `specialInk > 3` && `specialInk >= LeftClickSkillInkCost` | `maxSpecialInk × 0.125` (1/8) | `lastLength × 0.25 × 0.5` |
| **우클릭 발판 생성** | `specialInk` | `specialInk > 3` && `specialInk >= RightClickInkCost` | `maxSpecialInk × 0.50` (1/2) | `lastLength × 0.5` |

- `drawInkCostMultiplier = 0.5f`가 모든 거리 소모에 곱해지며, 스킬 공격 선은 발판 대비 거리당 특수 잉크 소모가 **1/4배(`0.25f`)**입니다.
- 드로잉 중 해당 잉크가 `<= 0`이 되면 즉시 `0`으로 클램프하고 `ActiveAttack(cursor)`로 자동 발동합니다.
- **자동 충전**: 공격 선 미드로잉 시 `ink += dt * chargeSpeed`, 발판 및 스킬 선 미드로잉 시 `specialInk += dt * specialChargeSpeed`로 충전됩니다.

### 1.3 스킬 데미지 계산 알고리즘 (`Player.DamageCalculate`)

일반 공격은 `status.damage`를 그대로 적용하며, **스킬 공격(`isSkill`)**은 발동 시점의 **특수 잉크 잔여 비율**(`ratio = specialInk / maxSpecialInk`)에 반비례하는 보너스와 Red 보너스를 합산합니다.

$$\text{damage} = \left\lfloor \text{status.damage} \times \Big(1.0 + \mathbb{I}(\text{Red}) \cdot 1.0 + \text{inkBonus}(\text{ratio})\Big) \right\rfloor$$

| 특수 잉크 잔여 비율 (`ratio`) | `(0.8, 1.0]` | `(0.6, 0.8]` | `(0.4, 0.6]` | `(0.2, 0.4]` | `(0.0, 0.2]` | `<= 0.0` |
|---|---:|---:|---:|---:|---:|---:|
| **`inkBonus`** | `+0.10` | `+0.20` | `+0.35` | `+0.50` | `+0.70` | `+1.00` |
| **비-Red / Red 최종 배율** | `1.1x / 2.1x` | `1.2x / 2.2x` | `1.35x / 2.35x` | `1.5x / 2.5x` | `1.7x / 2.7x` | `2.0x / 3.0x` |

→ 스킬 선을 길게 그려 특수 잉크를 많이 소모할수록(잔량이 적을수록) 최대 `3.0x`(Red)까지 화력이 커지는 하이리스크-하이리턴 구조입니다.

### 1.4 스탠스 방사형 선택 & 활성 선 색상 잠금 (`PalRadialSelector.cs`, `PaintVFX.cs`, `InkCursorGauge.cs`)

- **극좌표 기반 고속 팔레트 선택 (`PalRadialSelector.cs`)**:
  - 기존 `EventTrigger.PointerEnter`가 빠른 마우스 플릭 시 누락되는 문제를 해결하기 위해 `Pal` 로컬 좌표(`ScreenPointToLocalPointInRectangle`) 기준 **거리·각도 판정**을 사용합니다.
  - `dist <= centerRadius (189f)` → **White(0)**; 그 바깥(`useMaxRadius = false` 기본 무제한)은 `angle = Repeat(Atan2(y, x) * Rad2Deg, 360)`으로 **120° 3분할**: `[30°, 150°)` Red(1) / `[150°, 270°)` Blue(2) / `[270°, 30°)` Green(3).
  - 팔레트 닫힘(`ActivePal(false)`) 직전에도 1회 강제 평가해 1프레임 초고속 플릭+키 해제 시에도 누락이 없습니다.
- **활성 선 색상 잠금 (Color Locking)**:
  - 스탠스 변경 시 `!cursor.isMove && cursor.lifeTime > 0f`(이미 발동되어 소멸 중인 선)은 보호하고 대기 중이거나 현재 그리는 중인 선만 새 그라디언트를 적용합니다.
  - `PaintVFX.OnActivate()` 시 `CloneGradient()`로 발동 시점 색상을 스냅샷 고정해 소멸 및 배경 얼룩까지 색상이 유지됩니다.
- **페인트 시각화 (`PaintVFX.cs`) & 도넛 게이지 (`InkCursorGauge.cs`)**:
  - **공격 선**: `0.08s` 동안 `EaseOutQuad`로 폭 급팽창(`0.25 → 0.92`) + 경로 스플래터 + 6슬롯 순환 `DontDestroyOnLoad` `LineRenderer` 배경 잉크 얼룩 풀(번짐 후 건조 페이드).
  - **발판 선**: **응고(0~16%, 흰 플래시+폭 `0.42`) → 고체 유지(16~56%) → 기화 증발(56~100%, 상향 부유 기체 입자)** 3단계 상태머신 + 월드 `Y ± 0.11` 오프셋 하이라이트/그림자 `LineRenderer` 2개로 2.5D 입체 명암 표현.
  - **커서 도넛 게이지**: `Radial360` 게이지 뒤에 동적 생성한 `TrailFill`이 클릭 초기 소모량을 `0.12~0.24s` Cubic Ease-Out으로 축소시키며, 줄어든 호($\theta = \frac{\pi}{2} - 2\pi r$)를 따라 `UiPixelParticlePool`에서 스탠스 색 픽셀 입자를 방출합니다.

---

## 2. 적의 이동 및 공격 방식 (Enemy & Boss AI)

### 2.1 적 공통 전투 아키텍처 (`EnemyStatus.cs`, `Interface/`, `EnemyTrigger.cs`, `PoolingManager.cs`)

- **5대 전투 인터페이스**: `IDamageable`(피격), `IHitReaction`(`OnBeforeTakeDamage` 차단/무적/패링 + `OnAfterTakeDamage` 페이즈/캔슬), `IHittable`(넉백), `IStunnable`(스턴), `IBindable`(속박).
- **원소 상성 알고리즘 (`EnemyStatus.ApplyElementalDamage`)**:
  - 플레이어 스탠스 vs 적 `EnemyElement` 간 가위바위보 상성: **`Red > Green > Blue > Red`**
  - 약점 적중 시 **`1.5x`**(`RoundToInt`), 저항 시 **`0.5x`**, 동일 속성 / `None` / `White` 스탠스는 **`1.0x`**.
- **스턴 및 보스 사망 시퀀스**:
  - 보스·사망·이미 스턴·당일 프레임 방어·패링 방패병 면역 시 스턴 거부. 스턴 진입 시 하위 모든 `Animator.speed = 0f` 정지 + `MonsterShockParticles` 재생.
  - 보스 HP ≤ 0 시: ① 즉시 무적·물리 정지·AI 비활성화·`ClearBossProjectiles()`로 필드의 모든 풀링 보스 투사체/장판 회수 → ② `Time.timeScale = 0.1f` 슬로모션(`0.1s` fixed) + `DeathParticle(20)` → ③ `HideBossHPBar()` + `"Portal"` 첫 자식 활성화로 다음 구간 개방.
- **구역 스폰 트리거 (`EnemyTrigger.cs`)**:
  - 보스전 진입 시 보스 위치 대비 진입 방향을 판별해 오프셋 `{2.5, 1.8, 1.2, 3.2, 4.0, 0.8}` 하향 레이캐스트 + `OverlapBoxAll` 끼임 검사로 안전한 보스방 입구 세이브 좌표를 산출하고, 외부에서 쫓아온 유령(`GhostEnemyMove`)을 페이드 제거한 뒤 `BossIntroCutscene`을 재생합니다.
- **오브젝트 풀링 (`PoolingManager.cs`) & 히트스톱 (`HitStopManager.cs`)**:
  - `PoolingManager`는 `Dictionary<string, Queue<GameObject>>` + 중복 반납 방지 `HashSet` + 대여 추적 `Dictionary`로 구성되며, 씬 전환 직후 프레임당 최대 2개씩 **분산 프리워밍**해 프레임 드랍을 방지합니다.

### 2.2 일반 몬스터 6종 이동·공격 알고리즘

| 몬스터 | 상태 머신 | 이동 · 감지 알고리즘 | 공격 · 피격 반응 알고리즘 |
|---|---|---|---|
| **Basic** | `Patrol` ↔ `Chase` | 0.2s 주기 `OverlapCircle(6)` 감지. 배회 시 `start ± 5` 랜덤 X, 앞벽 `BoxCast` 감지 시 0.2s 쿨다운으로 반전. 추적 시 `stopDistance(0.8)` 정지 | `OverlapCircle(0.7)` 근접 감지 → 1초 선딜 → 재판정 1 데미지(쿨 1.5s). 스턴 시 공격 코루틴 중단 |
| **Archer** | 고정 + `isBackstepping` | `OverlapCircle(5)` 감지. 거리 `< 2` && 쿨 2s 완료 시 뒤쪽 **낙사 방지 `CheckGround` 레이캐스트** 통과하면 속도 8로 `0.3s` 백스텝(이동 중 매 틱 낭떠러지 재검사) | 2초 쿨마다 0.3s 선딜 후 고정 타겟 좌표로 `Arrow` 발사. **`Arrow` 포물선 역산**: $v_x = \frac{\Delta x}{T},\; v_y = \frac{\Delta y - \frac{1}{2}gT^2}{T}$ ($T=0.8\text{s}, g=-20$) |
| **Flying** | `Patrol` → `Action` → `Return` | 무중력(`gravityScale=0`). `Cos(t) * 3` 왕복 유영(`t` 초기값 $\pi/2$로 위치 점프 방지). 하단 `BoxCast(1.5×8)` 감지 시 급강하, 종료 후 `MoveTowards` 원점 복귀 | `diveSpeed = 18` 수직 급강하 → 충돌 시 1 데미지 후 `1.0s` 정지 빈틈. 스턴 시 즉시 급강하 취소 후 복귀 |
| **Ghost** | `Patrol` → `SlowChase` → `ChargeReady` → `Charge` → `Possessing` → `Retreat` | **리사주 8자 궤적**($x=3\sin t, y=1.2\sin 2t$) 지형 무시 유영. 1회 감지 시 영구 추적. 거리 `≤ 3` 시 `0.8s` 알파 페이드 준비 → `1.2s` 속도 8 돌진(**준비/돌진 중 `IHitReaction` 무적**) | 접촉 시 `4s` 빙의: 플레이어 조작 차단 + **강제 직진(`±2.5`)** + `0.5s`마다 **`SetInvincible(false)` 무적 무시 1 데미지**. **`A/D` 연타당 `-0.35s` 저항 탈출**, 종료 시 반대 방향 후퇴 |
| **Jump** | 영구 추적 + 점프 공격 | `OverlapCircle(6)` 1회 감지 후 영구 추적. `attackRange(3)` 접근 | `0.6s` 차징 후 목표 높이($H=4, T=1\text{s}$)에 맞춰 **동적 중력 스케일**($g_{\text{des}}=\frac{8H}{T^2}$) 계산해 포물선 도약. 비행 중 몸통박치기 + 착지 `OverlapBox(4×0.6)` 충격파. **공중 피격 시 `IHitReaction`으로 즉시 캔슬 & `vy = -12` 강제 추락** |
| **ParryingShield** | `Patrol` / `Tracking` / `Parrying` / `Countering` / `Recovering` | 히스테리시스 감지(`진입 6 / 이탈 8`), 벽 `BoxCast` 반전, 낙하 시 패링 취소, 플레이어 위 겹침 시 좌우 슬라이드 밀어내기 | `1s`마다 `1.2s` **패링(스턴 면역 + `OnBeforeTakeDamage` 데미지 무효화)**. 패링 중 피격 시 `AddForce(dir * 22)` 카운터 돌진 → 적중 시 3 데미지 + 에어본 `(±6, 18)` + 1.5s 스턴 |

### 2.3 보스 4종(+소환수) AI 상태머신 및 공격 패턴

1. **Red Boss (`RedBossMove`, `RedBossAttack`, `RedBossClone`, `LaserCross`)**
   - **이동**: 3초마다 현재와 다른 `teleportPoints`로 순간이동(메테오 캐스팅 중 이동 시 분신과 위치 자동 스왑 + 애니메이션 동기화).
   - **패턴 선택**: 직전 패턴을 제외한 **가중치 랜덤 추첨** (`Arrow 40 : Orb 35 : Meteor 15 : Laser 10`).
   - **4종 패턴**: ① 3갈래 유도 `FireArrow`(Blue 스탠스 공격/커서로 파훼 가능) ② 보스 공전 후 고속 직선 발사 `MagicOrb`(3~4개) ③ 타 포인트 분신 소환 + 2s 캐스팅 `Meteor` 3웨이브(본체 피격 시 캐스팅 캔슬 & 2s 스턴) ④ 무적 투명화 후 90° Smoothstep 회전 `LaserCross`(분노 시 역회전 추가).
   - **페이즈**: HP ≤ 50% **분노**(2연발 화살, 4구체, 레이저 왕복), HP ≤ 10% **1회성 발악**(중앙 이동 + 무적 + 4초간 4줄기 `+14°` 회전 회오리 탄막).

2. **Blue Boss (`BossController` [`BlueBossController.cs`], `BlueBossFlip`)**
   - **상시 병렬 패턴**: 전투 내내 3초마다 플레이어 인근 하향 레이캐스트 지점에 에어본 `WaterSpout` 스폰.
   - **페이즈**: 1페이즈(HP > 50%, 할퀴기 / 돌진→휴식 50:50), 2페이즈(50~10%, 할퀴기 / **2연속 돌진→휴식** / 45° 대각 `BoxCast` 조준 `BlueLaser` 1/3 균등), 3페이즈(HP ≤ 10% 발악).
   - **핵심 알고리즘**:
     - **벽 반사 돌진 (`PatternDash`)**: 이동 중 `RaycastAll`로 `mapBoundaryColliders` 충돌 시 **`Vector3.Reflect(dashDir, hit.normal)`** 반사각으로 당구공처럼 튕기며 연속 돌진.
     - **3페이즈 다중 분신 돌진 (`PatternEnrageDesperationSequence`)**: 맵 경계 AABB 중앙 집결 → 4갈래 각도 직선과 **레이-AABB 교차(`GetRayIntersectionDistance`)**로 양 벽 교점 계산 → 본체+동적 분신 3기가 `dashHitbox` 정점을 경로 법선에 투영한 정확한 두께의 `BlueBossWarningLine` 예고 후 3세트 `3.5x` 동시 돌진.

3. **Green Boss (`GreenBossMove`, `GreenBossAttack`, `FlowerTrap`, `BossSpirit`, `Mantis*`)**
   - **구조**: 제자리 고정 + **3개 독립 병렬 코루틴**(3초마다 경고선+3열 `Bird`, 10초마다 상공 `Frog`, 12초마다 최소 간격 `2` 보장 3개 `FlowerTrap` — **Red 스탠스로만 파괴 가능**, 미파괴 시 3s 속박+도트딜) + 근접(`≤ 3.5`) 즉시 바람 넉백(`25` + `0.6s` 스턴).
   - **페이즈**:
     - **50% 정령 보호막**: 무적 쉴드 + `BossSpirit` **9마리** 소환(1.5s 소환 무적 → 8s 랜덤 Sin 파동 비행 → 보스 귀환 시 **마리당 HP +20 회복**). 9마리 모두 격파/귀환 시 보호막 해제.
     - **10% 최종 페이즈**: 무적+투명화 후 소환수 **`Mantis`** 소환(`MantisIntent`: 거리+쿨타임 기반 접근/근접/원거리 분기; 근접 시 **무적 강제 해제(`SetInvincible(false)`) 다단히트 `Stab`** 우선, 피격 시 공격 캔슬). `Mantis` 처치 시 보스 본체 재등장.

4. **RGB Boss / ECLIPSE (`RgbBossMove`, `RgbBossAttack`, `RgbColorCycle`, `RgbBullet`)**
   - **속성 순환**: 1~2회 공격 후 현재와 다른 RGB 속성으로 무작위 전환(`AnimatorOverrideController` 런타임 교체).
   - **7종 패턴**: 공용 3종(`Hurricane`, 3회 돌진·재조준 **약점 카운터 파훼형 `RgbBullet`**, `0.5s` 전 플레이어 위치 추적 3연발 `LightningBolt` — Green 적중 시 보스 HP +5 흡혈) + 속성 전용 4종(Red: `Burst`, `FireGear` / Green: Red 카운터 파괴 `Mushroom`→`PoisonArea` / Blue: Green 카운터 파괴 `IceHammer`→5연쇄 `Ice`).
   - **10% 최종 페이즈**: 필드 공격 일괄 정리(`ClearRgbBossFieldAttacks`) + 무적 + 마젠타 변신 + `10s`간 **인력+연속 폭발 `BlackHole`** 소환.

---

## 3. 맵의 작동 방식 (Zone Streaming, Camera, Gimmick/Trap & Persistence)

### 3.1 Zone 기반 비동기 스트리밍 & 안전 텔레포트 (`Zone`, `ZoneManager`, `ZoneSpawnPoint`)
- **활성 구역 집합**: 플레이어가 진입한 `Zone`의 `currentZoneId`와 인접 목록 `connectedZoneIds`의 합집합(`desiredZones`)만 활성화합니다.
- **파괴 없는 캐시 토글**: 범위를 벗어난 존은 파괴하지 않고 `SetActive(false)`로 `cachedZones`에 보관해 메모리상 적/기믹 상태를 유지합니다. 미로드 존은 `Object.InstantiateAsync`로 비동기 생성하며, 로드 중 씬이 전환되면 `sceneGeneration` 불일치로 즉시 폐기해 레이스 컨디션을 차단합니다.
- **초기화·이어하기·안전 좌표 복구 (`SafeTeleport`, `ResolveSafeContinuePosition`)**:
  - `SafeTeleport`는 프레임 끝 대기 → 속도 0 → 위치 이동 → `CameraSetting.SnapToTarget()`으로 댐핑 잔상 없이 즉시 이동합니다.
  - 이어하기 시 `Physics2D.OverlapBoxAll`로 지형 끼임을 검사하고, 막혀 있으면 `xOffsets = {0, ±1, ±2, ±3.5, ±5}` 순으로 하향 `20m` 레이캐스트해 안전한 바닥 표면(최후 폴백 `spawnPoint`)에 배치합니다.

### 3.2 카메라 경계 & 쉐이크 (`ConfinerZone`, `CameraSetting`, `CameraShake`)
- **`ConfinerZone`**: 플레이어 진입/이탈 시 `CameraSetting.colliders` 리스트에 `BoxCollider2D`를 추가/제거합니다.
- **`CameraSetting`**: **LIFO 방식**(`colliders.Last()`)으로 `CinemachineConfiner2D.BoundingShape2D`를 전환합니다. 텔레포트 시 `OnTargetObjectWarped` + `PreviousStateIsValid = false` + `InvalidateBoundingShapeCache()`를 호출해 카메라가 순간이동 잔상 없이 즉시 스냅됩니다.
- **`CameraShake`**: `CinemachineImpulseManager.Instance.Clear()` 후 `GenerateImpulse()`를 호출해 진동이 과도하게 누적되지 않도록 제어합니다.

### 3.3 씬 전환 · 원자적 JSON 세이브 · 결정론적 영속성 (`GameManager`, `SaveManager`, `PersistentEntity`, `SceneTransitionTrigger`)
- **비동기 페이드 씬 전환 (`GameManager.LoadScene`)**: `allowSceneActivation = false`로 비동기 로드를 선행하며 Smoothstep 커튼 페이드 아웃 → `progress >= 0.9` 시 `PoolingManager.ReturnAllActiveObjects()` → 비-게임플레이 씬(`MainMenu`/`GameClear`)이면 세션 오브젝트 정리(`CleanupGameplaySession`) → `ZoneManager` 초기화 완료 대기 후 페이드 인.
- **이어하기 부트스트랩 (`LoadContinueScene`)**: 메인 메뉴에서 `Tutorial` 외 씬 이어하기 시 `IsBootstrappingSession = true` 상태로 `Tutorial` 씬을 1회 경유해 `DontDestroyOnLoad` 핵심 오브젝트를 생성한 뒤 실제 저장 씬을 로드합니다.
- **원자적 JSON 세이브 (`SaveManager`)**:
  - 저장 경로: `Application.persistentDataPath/save_data.json` (`.tmp` 작성 → 기존 삭제 → `File.Move` 원자적 교체).
  - **결정론적 ID (`PersistentEntity`)**: 존 로드 시 7종 엔티티(`EnemyStatus`, `EnemyTrigger`, `Wall`, `PressurePlate`, `Lever`, `IcePlatform`, `Bomb`)에 **존 루트 기준 형제 인덱스 경로**(예: `"2/0/4"`)를 `EntityId`로 자동 부여해 프리팹 재로드 후에도 동일 오브젝트를 100% 매칭합니다.
  - **Dirty 디바운스 & 보스전 리트라이**: 상태 변경 시 `0.35s` 디바운스 저장, 평소 `2.0s` 주기 저장. 보스전 진행 중 사망/이어하기 시 보스방은 **초기 상태(보스 풀피, 문 열림, 트리거 초기화)**로 리셋되고 플레이어는 `bossRestartPos`에서 재도전합니다.

### 3.4 맵 기믹 및 함정 (`IInteractable`, `Lever`, `PressurePlate`, `Wall`, `Bomb`, `Spike`, `TrapManager`, `IcePlatform`)
- **`Lever`**: `IInteractable.Interact()` 시 세이브 기록 + `onLeverActivate` 이벤트(주로 `Wall.Collapse()`).
- **`PressurePlate`**: `OnCollisionEnter2D`에서 `contact.normal.y < -0.7f`(상단 밟기만 인정) 검증 → `0.2s` 후 `isTrigger = true` 전환, `"Effect_Press"` 스폰, 이벤트 및 세이브 갱신(일회용/복구형 선택).
- **`Wall`**: `MagicBarrierVFX` 부착, `Collapse()` 시 붕괴 연출 후 파괴 및 세이브 기록, `Rebuild()`로 복구.
- **`TrapManager` + `Bomb`**: `TrapManager`가 `IDamageable` 피격을 중계 → `Bomb` 체력 소진 시 즉시 파괴 세이브 기록 후 `1.5s` 뒤 `OverlapCircleAll(3f)`로 플레이어·적 모두에게 폭발 데미지.
- **`Spike`**: 진입 즉시 + 체류 중 매 `FixedUpdate` 지속 데미지(플레이어 무적 프레임으로 타격 간격 제어).
- **`IcePlatform`**: 위에서 착지(`normal.y < -0.5f`) 시 `0.8s` 진동 후 낙하·파괴되며, 낙하 중 플레이어가 윗면 아래에 있으면 충돌을 무시해 끼임을 방지합니다.

---

# PART 2. 플레이어 · UI · 사운드 · 이펙트 · 컷씬 (우선순위 2)

---

## 4. 플레이어의 이동 및 전투 상태 머신

- **수평 이동 (`Player.cs`, `PlayerInputScript.cs`)**: `linearVelocityX = inputVec.x` 즉각 반응형 이동. 대시 직후 `isCanMove = false` 상태는 속도가 `speed` 미만으로 감속되거나 착지/이동 입력 시 해제됩니다. 상태이상 해제 후 `SyncMoveInput()`으로 눌려 있는 이동 키를 재동기화합니다.
- **점프 · 가변 점프 · 급강하**:
  - `jumpCount`(`2 → 1 → 0`) 기반 **지상 1회 점프 + 공중 1회 대시** 구조 (`ActionJump`는 `jumpCount > 1`일 때만 `AddForceY(jumpForce, Impulse)`).
  - 점프 키 릴리즈 시 상승 중(`vy > 0 && jumpCount >= 1`)이면 `linearVelocityY = 0`으로 **가변 점프 높이** 구현.
  - 급강하(`ActionDown`) 시 `vy = min(vy, -speed * 2)`.
  - 착지 판정: `Physics2D.BoxCast(..., Vector2.down, 0.3f, "Ground"|"PlayerGround")` + `OnCollisionEnter2D` 윗면 법선(`normal.y > 0.5f`) 보완. 발판 끝에서 걸어 떨어지면 `jumpCount = 1`로 강등되어 공중 대시만 가능해집니다.
- **공중 대시 & `DashVFX`**:
  - 공중(`jumpCount == 1`)에서 키 홀드 시 플레이어→마우스 `LineRenderer` 미리보기 표시, 릴리즈 시 `linearVelocity = 0` 후 마우스 방향으로 `AddForce(dir * dashForce, Impulse)` 발사(`jumpCount = 0`, 무적 없음, 일반 물리 충돌). `DashVFX`가 속도 벡터 `Atan2` 방향으로 풍압 링을 회전시킵니다.
- **전투 상태 및 상태이상 (`PlayerStatus.cs`)**:
  - 이동 가능 조건: `CanMove => !isKnockbacked && !isStunned && !isPossessed && !isBound`
  - **무적 (`isInvincible`)**: 피격 시 활성화 + `"Enemy"`/`EnemyStatus` 콜라이더와 `Physics2D.IgnoreCollision` 적용, 애니 이벤트(`PlayerAnimTrigger.SetInvincibleFalse`) 또는 `0.75s` 안전 폴백으로 해제 및 충돌 복원.
  - **넉백 / 물기둥**: `TakeHit`은 `0.5s` 조작 차단, `LaunchByWater`는 `0.15s` 이후 하강 전환 시 해제.
  - **스턴 / 속박 / 빙의**: 스턴은 `Animator.speed = 0` 정지(+ 선택적 감전 VFX), 속박은 `gravityScale = 0` 공중 고정(속박 중 피격 시 히트 모션만 재생 후 재고정), 빙의는 유령에 의한 강제 이동.
  - **사망/부활**: `hp <= 0` 시 BGM 정지·보스 투사체 정리 후 사망 애니 끝에서 보스전이면 `SaveManager.ContinueFromSave(restoreFullHp: true)`, 일반 구간이면 씬 리로드.

---

## 5. UI 및 설정 시스템

- **영속 HUD 싱글톤 (`UI.cs`, `StatusImage.cs`, `InkColor.cs`)**: `DontDestroyOnLoad`로 유지되며 씬 로드 시 `PlayerStatus`를 재바인딩해 HP/Ink/SpecialInk/CoolTime/Boss HP/대화창/설정 모달을 관리합니다. 팔레트 휠은 **`UI/PaletteSlice` 셰이더**로 6텍셀 알파 차분 림 하이라이트와 비선택 채도 감쇠를 표현하며 `Time.unscaledDeltaTime * 18`로 부드럽게 보간합니다.
- **동적 스타일러 & UI 파티클 (`PlayerHudStyler`, `BossUIStyler`, `SettingsUIStyler`, `WorldGaugeStyler`)**:
  - `PlayerHudStyler`: 피격 시 `0.08s` 플래시 + `0.14s` 홀드 후 `0.95/s` 지연 하얀색 데미지 트레일 감소; 힐 시 Cubic Ease-Out 바 상승 + `UiHealParticlePool`(용량 48) 치유 입자; 잉크 클릭 소모 시 `InkSpendBurstBar` + `UiPixelParticlePool`(용량 48) 픽셀 버스트.
  - `BossUIStyler`: HSV 보정으로 보스 테마 색 시인성 확보 + 지연 데미지 트레일 + 텍스트 폭 연동 네임플레이트.
  - `SettingsUIStyler`: 양피지/픽셀 폰트(`MaruMinya`) 런타임 스타일링 + 하위 모든 버튼에 `UIButtonSound` 자동 부착.
- **키 바인딩 (`KeyBindingManager`, `KeyBindingPanel`)**: 8개 슬롯을 `PlayerPrefs`에 영속 저장하고 New Input System `ApplyBindingOverride`로 일괄 반영합니다. 중복 키 입력 시 **자동 스왑**, 예약 키(`Esc`/`Enter`/`F`) 차단, 튜토리얼·가이드 텍스트 실시간 키 치환을 지원합니다.
- **디스플레이 & 16:9 레터박스 (`DisplaySettingsManager`)**: 6종 16:9 해상도 프리셋과 창/전체화면 관리, Alt+Enter 외부 변경 0.35초 유예 동기화, 비-16:9 모니터용 카메라 `rect` 필러/레터박스 및 `CanvasScaler` 자동 보정을 수행합니다.

---

## 6. 사운드 시스템

- **`AudioManager.cs`**: `AudioMixer` 없이 `AudioSource` 풀을 직접 제어합니다.
  - `bgmPlayer`(루프), `sfxPlayers[]`(라운드로빈 비재생 채널 탐색, 37종 `SFX` enum + `SFXData.volumeScale`, 랜덤 피치 `PlaySFXPitched`), `uiPlayer`(`ignoreListenerPause = true`로 일시정지 중에도 UI 효과음 재생).
  - **동일 프레임 중복 제한**: `CheckFrameLimit()`으로 프레임당 동일 SFX 최대 2회 재생 제한.
  - **외부 음원 통합 볼륨**: `UpdateSound()`가 보스 루프음 등 씬 내 외부 `AudioSource`까지 0.5초 캐싱 주기로 일괄 볼륨 동기화합니다.
- **`SoundControl` (`Sound.cs`) & `BGMChanger.cs`**: 설정 슬라이더·음소거 토글(`lastNonZeroVolume` 백업/복원)을 `GameManager`·`AudioManager`와 동기화하고, 구역 활성화 시 `BGMChanger`가 BGM을 전환·재개합니다.

---

## 7. 이펙트(VFX) 및 파티클 풀링 시스템

- **독립 파티클 풀 (`ParticleManager.cs`)**: `PoolingManager`와 분리된 영속 싱글톤. 프레임당 최대 2개 분산 프리워밍, 모든 인스턴스를 자신 하위로 유지해 씬 언로드 파괴 방지, 내부 `PooledParticleHook`이 `ParticleSystemStopAction.Callback`으로 재생 종료 시 자동 반납하며 씬 전환 시 전량 회수합니다.
- **절차적 32-bit 픽셀 VFX 아키텍처**:
  - 외부 스프라이트 대신 런타임에 `FilterMode.Point` 텍스처와 공유 `Material`을 생성·캐싱하고, 부모 음수/비균일 스케일을 `1 / lossyScale`로 상쇄합니다.
  - **비회전(0°) 도트 잉크 피격 (`EnemyHitParticles`, `SkillHitParticles`)**: `startRotation = 0f`, `Billboard` 고정, 4프레임 축 정렬 12×12 얼룩 / 16×16 링 아틀라스 + `startSize3D` 직사각형 도트. 적 스프라이트 뒤(`enemyOrder - 4 ~ -1`)에 360° 흩뿌려진 뒤 강한 `dampen`으로 화면에 묻어 `0.7~1.3s` 머물다 서서히 페이드아웃됩니다.
  - **CPU 시뮬레이션 텔레그래프**: `EnemySpawnParticles`, `RedBossTeleportParticles`, `RgbSpawnTelegraph`(회오리 깔때기·얼음망치 실루엣 샘플링)가 `ParticleSystem.SetParticles()`로 응집→폭발 시퀀스를 직접 연산합니다.
  - **보스 공격 일괄 소멸 (`BossAttackDisappearHelper`)**: `IBossAttackDisappearable`을 통해 페이즈 전환·사망 시 필드 잔존 공격(`BlackHole`, `FireGear`, `Mushroom`, `PoisonArea`, `IceHammer`, `Hurricane`, `LightningBolt`, `RgbBullet` 등)을 일괄 페이드 아웃 반납합니다.

### 보스/스킬 해저드 VFX 메커닉 요약

| 메커닉 분류 | 스크립트 | 핵심 동작 원리 |
|---|---|---|
| 인력/흡입 & 폭발 | `BlackHole` | `maxScale(5)`까지 확장하며 반경 `15` 내 플레이어를 `basePullForce * scale` 임펄스로 흡입, `Explosion` 주기 스폰 |
| 구속 & 다단히트 | `FireGear` | 상승 후 접촉 시 `HitStop(0.04s)` + `ApplyBind` + 위치 고정 상태로 `0.12s` 간격 5 데미지 연타 |
| 상성 파괴 & DOT | `Mushroom`, `PoisonArea` | **Red 스탠스로만 파괴** 가능; 미파괴 시 3초 후 폭발하여 0.5초 간격 DOT `PoisonArea`(5초) 생성 |
| 상성 파괴 & 연쇄 | `IceHammer`, `IceHammerHitbox`, `Ice` | **Green 스탠스로만 파괴** 가능; 미파괴 시 좌우 5개 `Ice` 기둥(`0.1s` 간격) 순차 생성, 접촉 시 스턴+넉백 |
| 예고 텔레그래프 | `BlueBossWarningLine`, `RgbSpawnTelegraph` | 실제 히트박스 길이/폭에 맞춘 5레이어 경고 코리더 / 허리케인·얼음망치 실루엣 CPU 파티클 응집 |
| 애니 이벤트 히트박스 | `WaterSpout`, `Explosion`, `Burst`, `Frog`, `ShockWave`, `CastingSpell` | 애니메이션 이벤트로 히트박스 개폐·풀 반납(`WaterSpout` 수직 발사+스턴, `Burst` Red 강타) |
| 이동체 / 빔 | `BlueLaser`, `Hurricane`, `LightningBolt`, `Wind` | `Raycast` 1회 관통 빔, 속성별 효과 분기 소용돌이/번개(Red 강타·Blue 스턴), 좌측 직선 바람 |

---

## 8. 컷씬 및 튜토리얼 시스템

- **보스 인트로 컷씬 (`BossIntroCutscene.cs`)**:
  - 보스 조우 시 적 AI 스크립트 일괄 정지 + 플레이어 입력 잠금·무적 + 런타임 `CutsceneCanvas`(레터박스 130px, 테마 배너, `SKIP >>` 버튼) 생성.
  - 임시 타겟으로 `CinemachineCamera`를 제어해 **① 보스로 팬/줌(EaseInOutCubic) → ② 쉐이크+배너 등장+미세 줌인 → ③ 플레이어 복귀** 3단계 진행 후 AI·보스바·입력을 복원합니다(`Space`/`Enter`/버튼 스킵 지원).
- **엔딩 & 타이틀 흐름 (`BossDeathEvent`, `GameStarting`, `GameClear`)**:
  - `GameStarting`: 세이브 유무에 따른 `Continue` 버튼 동적 복제 및 `UI/Grayscale` 비활성화, New Game/Quit 확인 모달, 타이틀 ESC 스택 처리.
  - `GameClear`: 세이브·세션 정리 후 배경 줌아웃 + 22개 부유 입자 + `CHROMA`→감사 문구→버튼 슬라이드 업 3단계 시퀀스 재생.
- **튜토리얼 상태머신 (`TutorialManager`, `TutorialBarrier`, `TutorialTriggerZone`, `TutorialUIStyler`)**:
  - 3구간 8단계 커리큘럼(`움직임 → 점프 → 사거리 표시 → 공격 → 색 변경 → 스킬 | 대시 | 발판`)을 폴링(이동거리·점프 전이·가이드라인)과 Static Hook(공격/스킬 적중·발판·스탠스·대시)으로 추적합니다.
  - 다중 트리거 진입 시 `pendingStepQueue`로 순차 실행, 실습 막힘 방지를 위한 쿨타임/특수잉크 자동 보정, `TutorialBarrier` 봉인 장벽(완료 시 파편 해체), `TutorialUIStyler` 우상단 양피지 카드 자동 높이 조절 및 스킵 모달을 제공합니다.

---

# PART 3. 전체 132개 C# 스크립트 파일 인덱스

## 9. 전체 132개 `.cs` 스크립트 요약표

### 9.1 `Assets/Script/SW/` (23개 — 선 그리기 · 플레이어 · 카메라 · 사운드 · 파티클)

| # | 파일 경로 | 클래스/타입명 | 핵심 역할 |
|---|---|---|---|
| 1 | `Assets/Script/SW/AnimationTrigger.cs` | `AnimationTrigger` | 애니메이션 종료 이벤트에서 대상 GameObject를 비활성화하는 경량 유틸리티 |
| 2 | `Assets/Script/SW/AttackCursor.cs` | `AttackCursor` | 마우스 월드 좌표를 플레이어 중심 반경 `15f` 원 내부로 클램프해 선/대시 커서 제공 |
| 3 | `Assets/Script/SW/AudioManager.cs` | `AudioManager` (`SFXData`, `SFX`) | BGM/UI/라운드로빈 SFX 채널 풀, 프레임당 중복 제한(2회), 랜덤 피치 및 외부 음원 볼륨 제어 |
| 4 | `Assets/Script/SW/BGMChanger.cs` | `BGMChanger` | 오브젝트 활성화(`OnEnable`) 시 `AudioManager` BGM을 지정 클립으로 전환/재개 |
| 5 | `Assets/Script/SW/BossDeathEvent.cs` | `BossDeathEvent` | 보스 사망 시 효과음 재생과 보스 색상별 `Particle_BossDeath` 풀링 스폰 처리 |
| 6 | `Assets/Script/SW/CameraSetting.cs` | `CameraSetting` | `CinemachineConfiner2D` LIFO 경계 전환 및 워프 시 즉시 카메라 스냅(`SnapToTarget`) 제어 |
| 7 | `Assets/Script/SW/CameraShake.cs` | `CameraShake` | 기존 임펄스 정리 후 `CinemachineImpulseSource`로 카메라 흔들림을 생성하는 싱글톤 |
| 8 | `Assets/Script/SW/ConfinerZone.cs` | `ConfinerZone` | 플레이어 진입/이탈 시 자신의 `BoxCollider2D`를 `CameraSetting` 경계 스택에 등록/해제 |
| 9 | `Assets/Script/SW/DashVFX.cs` | `DashVFX` | 공중 대시 중 `Rigidbody2D` 속도 방향으로 풍압 링을 회전시키고 대시 `TrailRenderer` 제어 |
| 10 | `Assets/Script/SW/DontDestroy.cs` | `DontDestroy` | `Awake()`에서 `DontDestroyOnLoad(gameObject)`를 적용하는 씬 유지 유틸리티 |
| 11 | `Assets/Script/SW/InkColor.cs` | `InkColor` | HUD 일반/특수 잉크 바가 최소 요구량 이하일 때 경고 색상으로 전환 |
| 12 | `Assets/Script/SW/InkCursorGauge.cs` | `InkCursorGauge` | 마우스 우측 추종 원형(`Radial360`) 잉크 게이지 및 클릭 초기 소모 시 호 궤적 픽셀 버스트 연출 |
| 13 | `Assets/Script/SW/Paint.cs` | `Paint` | `TrailRenderer` 정점 추적·길이 산출, 동적 `EdgeCollider2D` 베이킹, 공격 판정 및 스탠스 스킬 효과 처리 |
| 14 | `Assets/Script/SW/PaintVFX.cs` | `PaintVFX` | 공격 선(폭 팽창·스플래터·6슬롯 얼룩 풀) 및 발판 선(응고→고체→기화 + 2.5D 명암) 픽셀 VFX 제어 |
| 15 | `Assets/Script/SW/PalRadialSelector.cs` | `PalRadialSelector` | 팔레트 로컬 극좌표(`Atan2` 120° 3섹터 + 중앙 원 `189f` 데드존) 기반 고속 스탠스 선택 및 기즈모 |
| 16 | `Assets/Script/SW/ParticleManager.cs` | `ParticleManager` (`PooledParticleHook`) | 씬 유지 독립 파티클 풀링 매니저로 프레임 분산 프리웜, 콜백 자동 반납 및 씬 전환 일괄 회수 수행 |
| 17 | `Assets/Script/SW/Player.cs` | `Player` | 플레이어 싱글톤 본체로서 이동, 착지 판정, 대시 미리보기 선, 거리당 잉크 소모 및 스킬 데미지 계산 |
| 18 | `Assets/Script/SW/PlayerAnimTrigger.cs` | `PlayerAnimTrigger` | 플레이어 애니메이터 이벤트 브릿지(무적 On/Off, 사망 SFX, 부활/씬 재시작, 걷기 먼지 스폰) |
| 19 | `Assets/Script/SW/PlayerHitParticles.cs` | `PlayerHitParticles` | 플레이어 피격 시 타겟 추종 순백색 4중 픽셀 히트 이펙트를 독립 정적 풀에서 재생 |
| 20 | `Assets/Script/SW/PlayerInputScript.cs` | `PlayerInputScript` | New Input System 액션 핸들러(이동·가변점프·공중대시·좌/우클릭 핫 스위칭·팔레트·스킬·UI 차단) |
| 21 | `Assets/Script/SW/PlayerSkillParticles.cs` | `PlayerSkillParticles` | W 스킬 활성화 시 절차적 픽셀 텍스처로 플레이어 주변 도트 잉크 오라와 스파크 버스트 제어 |
| 22 | `Assets/Script/SW/PlayerStatus.cs` | `PlayerStatus` | HP·일반/특수 잉크·비용·스탠스 및 무적/넉백/물기둥/스턴/속박/빙의/사망 상태 머신 총괄 |
| 23 | `Assets/Script/SW/SkillHitParticles.cs` | `SkillHitParticles` | 스탠스별 W 스킬 적중 시(적 뒤 레이어) 비회전 32비트 잉크 얼룩·파편·Green 베지어 오브 풀링 재생 |

### 9.2 `Assets/Script/ACY/` (83개 — 인터페이스 · 일반 적 · 보스 · 투사체 · 튜토리얼 · 풀링/VFX)

| # | 파일 경로 | 클래스/인터페이스명 | 핵심 역할 |
|---|---|---|---|
| 1 | `Assets/Script/ACY/HitStopManager.cs` | `HitStopManager` | `WaitForSecondsRealtime` 기반으로 일시적 `Time.timeScale` 감속 히트스톱을 제공하는 싱글톤 |
| 2 | `Assets/Script/ACY/IcePlatform.cs` | `IcePlatform` | 플레이어가 밟으면 진동 후 낙하·파괴되며 낙하 중 일방통행 충돌을 처리하는 얼음 발판 |
| 3 | `Assets/Script/ACY/PoolingManager.cs` | `PoolingManager` | 키 기반 `DontDestroyOnLoad` 오브젝트 풀링, 분산 프리워밍, 자동 확장 및 타입별 일괄 회수 매니저 |
| 4 | `Assets/Script/ACY/TutorialBarrier.cs` | `TutorialBarrier` | 튜토리얼 미션 완료 전까지 통과를 막고 완료 시 픽셀 파티클과 함께 해체되는 봉인 장벽 |
| 5 | `Assets/Script/ACY/TutorialManager.cs` | `TutorialManager` | 8단계 튜토리얼 상태 머신, 폴링/훅 기반 행동 추적, 대기열, 실습 자원 보정 및 스킵 모달 총괄 |
| 6 | `Assets/Script/ACY/TutorialTriggerZone.cs` | `TutorialTriggerZone` | 플레이어 진입/체류 시 지정된 이름 또는 인덱스의 튜토리얼 단계를 트리거하는 영역 |
| 7 | `Assets/Script/ACY/TutorialUIStyler.cs` | `TutorialUIStyler` | 대화 패널을 우상단 양피지 튜토리얼 카드로 스타일링하고 텍스트 높이 자동 조절·체크마크·스킵 제어 |
| 8 | `Assets/Script/ACY/Interface/IBindable.cs` | `IBindable` | 대상에게 지정 시간 속박(`ApplyBind`)을 부여하는 전투 인터페이스 |
| 9 | `Assets/Script/ACY/Interface/IDamageable.cs` | `IDamageable` | 데미지 수신(`TakeDamage`) 공통 전투 인터페이스 |
| 10 | `Assets/Script/ACY/Interface/IHitReaction.cs` | `IHitReaction` | 피격 전 차단(`OnBeforeTakeDamage`) 및 피격 후 반응(`OnAfterTakeDamage`) 훅 인터페이스 |
| 11 | `Assets/Script/ACY/Interface/IHittable.cs` | `IHittable` | 넉백 벡터 전달(`TakeHit`) 전투 인터페이스 |
| 12 | `Assets/Script/ACY/Interface/IStunnable.cs` | `IStunnable` | 지정 시간 스턴(`ApplyStun`) 부여 전투 인터페이스 |
| 13 | `Assets/Script/ACY/Bullet/Arrow.cs` | `Arrow` | 고정 도달 시간(`0.8s`) 포물선 초기 속도를 역산해 중력 궤적으로 비행하는 궁수 화살 투사체 |
| 14 | `Assets/Script/ACY/Bullet/Bird.cs` | `Bird` | 경고선 점멸 후 우측에서 좌측으로 직선 고속 돌진하는 그린 보스 새 투사체 |
| 15 | `Assets/Script/ACY/Bullet/FireArrow.cs` | `FireArrow` | 각도 오프셋 유도/비유도 비행 및 Blue 스탠스 공격/커서로 파괴 가능한 레드 보스 화염 화살 |
| 16 | `Assets/Script/ACY/Bullet/MagicOrb.cs` | `MagicOrb` | 보스 중심 공전·상하 부유 대기 후 플레이어 좌표로 고속 직선 발사되는 레드 보스 마법 구체 |
| 17 | `Assets/Script/ACY/Bullet/MantisProjectile.cs` | `MantisProjectile` | 사마귀가 직선 발사하며 적/트리거를 통과하고 플레이어·벽 충돌 시 반납되는 칼날 투사체 |
| 18 | `Assets/Script/ACY/Bullet/Meteor.cs` | `Meteor` | 랜덤 낙하 속도로 목표 지점까지 직선 이동 후 충돌/도착 시 소멸하는 레드 보스 메테오 |
| 19 | `Assets/Script/ACY/Bullet/RgbBullet.cs` | `RgbBullet` | 3회 직선 돌진·경직 재조준, 속성별 특수효과 및 약점 스탠스 카운터 파괴를 지원하는 RGB 탄환 |
| 20 | `Assets/Script/ACY/Enemy/BossIntroCutscene.cs` | `BossIntroCutscene` | 보스 조우 시 AI/입력 잠금, 카메라 팬·줌, 레터박스·배너·스킵 UI 및 전투 전환을 제어하는 시네마틱 |
| 21 | `Assets/Script/ACY/Enemy/EnemyStatus.cs` | `EnemyStatus` | 적/보스 HP·원소 상성(1.5x/0.5x)·스턴·보스바·슬로모션 사망·포탈 개방·투사체 정리 통합 관리 |
| 22 | `Assets/Script/ACY/Enemy/EnemyTrigger.cs` | `EnemyTrigger` | 구역 진입 시 일반 적 스폰 연출, 보스 컷씬, 외부 유령 제거 및 보스방 입구 세이브 좌표 계산 |
| 23 | `Assets/Script/ACY/Enemy/Archer/ArcherEnemyAttack.cs` | `ArcherEnemyAttack` | 백스텝 외 상태에서 쿨타임마다 선딜레이 후 풀링된 `Arrow`를 발사하는 궁수 공격 |
| 24 | `Assets/Script/ACY/Enemy/Archer/ArcherEnemyMove.cs` | `ArcherEnemyMove` | 고정 사격 대기 및 근접 시 바닥 낙사 체크 후 백스텝 회피를 수행하는 궁수 이동 AI |
| 25 | `Assets/Script/ACY/Enemy/Basic/BasicEnemyAttack.cs` | `BasicEnemyAttack` | 원형 근접 범위 감지 후 1초 선딜레이 타격 및 스턴 시 공격 캔슬을 처리하는 기본 적 공격 |
| 26 | `Assets/Script/ACY/Enemy/Basic/BasicEnemyMove.cs` | `BasicEnemyMove` | 0.2초 주기 감지, 벽 감지 좌우 배회 및 X축 추적 이동을 수행하는 기본 적 이동 AI |
| 27 | `Assets/Script/ACY/Enemy/Flying/FlyingEnemyAttack.cs` | `FlyingEnemyAttack` | 수직 고속 급강하 돌진, 충돌 데미지 및 1초 후딜레이 정지를 담당하는 비행 적 공격 |
| 28 | `Assets/Script/ACY/Enemy/Flying/FlyingEnemyMove.cs` | `FlyingEnemyMove` | 공중 코사인 왕복 배회, 하단 `BoxCast` 감지 시 급강하 위임 및 원점 복귀를 제어하는 비행 적 AI |
| 29 | `Assets/Script/ACY/Enemy/Ghost/GhostEnemyAttack.cs` | `GhostEnemyAttack` | 플레이어 빙의(강제 이동·무적 무시 도트딜) 및 A/D 연타 탈출 게이지를 제어하는 유령 공격 |
| 30 | `Assets/Script/ACY/Enemy/Ghost/GhostEnemyMove.cs` | `GhostEnemyMove` | 리사주 8자 유영, 영구 슬로우 추적, 반투명 무적 돌진, 후퇴 및 보스전 소멸을 관리하는 유령 AI |
| 31 | `Assets/Script/ACY/Enemy/Jump/JumpEnemyAttack.cs` | `JumpEnemyAttack` | 동적 중력 스케일 포물선 점프, 공중 딜, 착지 충격파 및 공중 피격 캔슬(`IHitReaction`) 담당 |
| 32 | `Assets/Script/ACY/Enemy/Jump/JumpEnemyMove.cs` | `JumpEnemyMove` | 1회 감지 후 영구 추적 및 차징/비행 상태에 따른 이동·애니메이션을 제어하는 점프 적 AI |
| 33 | `Assets/Script/ACY/Enemy/ParryingShield/ParryingShieldEnemy.cs` | `ParryingShieldEnemy` | 배회·추적·주기적 패링(스턴·데미지 무효)·임펄스 카운터 돌진(에어본+스턴) 통합 방패병 AI |
| 34 | `Assets/Script/ACY/Enemy/Boss/BlueBoss/AnimationEvent.cs` | `AnimationEvent` | 블루 보스 애니메이터 프레임 이벤트를 `BossController`로 중계 |
| 35 | `Assets/Script/ACY/Enemy/Boss/BlueBoss/BlueBossController.cs` | `BossController` | 블루 보스 1~3페이즈, 할퀴기/벽반사 돌진/45° 레이저/물기둥/3페이즈 다중 분신 동시 돌진 제어 |
| 36 | `Assets/Script/ACY/Enemy/Boss/BlueBoss/BlueBossFlip.cs` | `BlueBossFlip` | 플레이어 기준 또는 이동 벡터 기준으로 블루 보스의 좌우 반전을 제어 |
| 37 | `Assets/Script/ACY/Enemy/Boss/BlueBoss/BossHitBox.cs` | `BossHitbox` | 트리거 충돌 시 플레이어에게 데미지를 전달하는 블루 보스 공용 히트박스 |
| 38 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/FlowerTrap.cs` | `FlowerTrap` | 개화→감지→성장→3초 속박+도트딜+자물쇠 아이콘 흐름 및 Red 스탠스 전용 파괴 기믹 함정 |
| 39 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/GreenBossAttack.cs` | `GreenBossAttack` | 새·개구리·꽃함정 병렬 루프, 바람 넉백, 50% 정령 9기 무적 보호막, 10% 사마귀 소환 제어 |
| 40 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/GreenBossMove.cs` | `GreenBossMove` | 그린 보스의 플레이어 방향 좌우 반전만 담당하는 고정형 방향 제어 컴포넌트 |
| 41 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/Butterfly/BossSpirit.cs` | `BossSpirit` | 1.5s 무적 후 8s 랜덤 비행 뒤 보스로 귀환해 HP를 회복시키는 정령(격파 시 보스 보고) |
| 42 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/Mantis/MantisAnimationEvent.cs` | `MantisAnimationEvent` | 사마귀 애니메이터의 근접/원거리 타격 및 종료 프레임 이벤트를 `MantisAttack`으로 중계 |
| 43 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/Mantis/MantisAttack.cs` | `MantisAttack` | 내려찍기(`Slam`), 무적 무시 다단히트 찌르기(`Stab`), 원거리 발사 및 피격 시 공격 캔슬 담당 |
| 44 | `Assets/Script/ACY/Enemy/Boss/GreenBoss/Mantis/MantisMove.cs` | `MantisMove` | 거리와 원거리 쿨타임에 따라 `MantisIntent`를 결정하고 이동·애니메이션을 제어하는 사마귀 AI |
| 45 | `Assets/Script/ACY/Enemy/Boss/RedBoss/LaserCross.cs` | `LaserCross` | 경고선·빔 성장·90° Smoothstep 회전(분노 시 역회전 포함)·페이드 반납을 수행하는 십자 레이저 |
| 46 | `Assets/Script/ACY/Enemy/Boss/RedBoss/LaserCrossParticles.cs` | `LaserCrossParticles` | 십자 레이저의 다층 빔 글로우, 수렴 경고 레일 및 픽셀 파티클 시스템을 동적 제어하는 VFX |
| 47 | `Assets/Script/ACY/Enemy/Boss/RedBoss/LaserDamage.cs` | `LaserDamage` | 레이저 빔 트리거 내 레드 보스를 제외한 모든 `IDamageable`에 지속 데미지를 가하는 히트박스 |
| 48 | `Assets/Script/ACY/Enemy/Boss/RedBoss/RedBossAttack.cs` | `RedBossAttack` | 가중치 4종 패턴(유도화살/공전구체/분신메테오/십자레이저), 50% 분노 및 10% 회오리 탄막 제어 |
| 49 | `Assets/Script/ACY/Enemy/Boss/RedBoss/RedBossClone.cs` | `RedBossClone` | 메테오 캐스팅 중 텔레포트 포인트에 소환되어 애니메이션 동기화되며 1회 피격 시 소멸하는 분신 |
| 50 | `Assets/Script/ACY/Enemy/Boss/RedBoss/RedBossMove.cs` | `RedBossMove` | 주기적 랜덤 포인트 순간이동, 파티클 연출 및 메테오 캐스팅 중 분신 위치 교체를 제어 |
| 51 | `Assets/Script/ACY/Enemy/Boss/RgbBoss/RgbBossAnimationEvents.cs` | `RgbBossAnimationEvents` | RGB 보스 애니메이터의 번개·탄환 발사 프레임 이벤트를 `RgbBossAttack`으로 중계 |
| 52 | `Assets/Script/ACY/Enemy/Boss/RgbBoss/RgbBossAttack.cs` | `RgbBossAttack` | 속성 전용+공용 7종 패턴, 이전 위치 추적 번개, 그린 흡혈 회복, 10% 블랙홀 페이즈 제어 |
| 53 | `Assets/Script/ACY/Enemy/Boss/RgbBoss/RgbBossMove.cs` | `RgbBossMove` | RGB 보스(ECLIPSE)의 플레이어 방향 좌우 반전을 담당하는 고정형 방향 제어 컴포넌트 |
| 54 | `Assets/Script/ACY/Enemy/Boss/RgbBoss/RgbColorCycle.cs` | `RgbColorCycle` | Red/Green/Blue/Magenta `AnimatorOverrideController` 교체, 인트로 전환 및 랜덤 속성 순환 관리 |
| 55 | `Assets/Script/ACY/VFX/BlackHole.cs` | `BlackHole` | 확장되며 반경 내 플레이어를 흡입하고 스케일 비례 `Explosion`을 주기 스폰하는 최종 페이즈 기믹 |
| 56 | `Assets/Script/ACY/VFX/BlueBossDashParticles.cs` | `BlueBossDashParticles` | 블루 보스 돌진·벽 튕김·폭주 시 4종 빙결 픽셀 파티클을 방향/스케일 보정해 방출 |
| 57 | `Assets/Script/ACY/VFX/BlueBossWarningLine.cs` | `BlueBossWarningLine` | 블루 보스 돌진 히트박스 규격에 맞춘 5레이어 픽셀 경고 코리더 및 락온 펄스/반납 제어 |
| 58 | `Assets/Script/ACY/VFX/BlueLaser.cs` | `BlueLaser` | `Physics2D.Raycast`로 플레이어를 감지해 1회 대미지를 주고 애니 이벤트로 반납되는 레이저 |
| 59 | `Assets/Script/ACY/VFX/BossAttackDisappearHelper.cs` | `BossAttackDisappearHelper` | `IBossAttackDisappearable` 기반 보스 필드 공격 일괄 소멸 및 페이드아웃 풀 반납 헬퍼 |
| 60 | `Assets/Script/ACY/VFX/BossProjectileTrail.cs` | `BossProjectileTrail` | 10종 프리셋 `TrailRenderer` 리본 + 픽셀 스파크를 보스 투사체에 부여하고 풀 비활성 시 정리 |
| 61 | `Assets/Script/ACY/VFX/Burst.cs` | `Burst` | 플레이어 접촉 시 대미지 및 `SpawnRedPowerHit`을 재생하고 애니 종료 시 반납되는 폭발 공격 |
| 62 | `Assets/Script/ACY/VFX/CastingSpell.cs` | `CastingSpell` | 시전 이펙트 애니메이션 종료 시 완료 콜백을 호출하고 파괴되는 1회성 캐스팅 VFX |
| 63 | `Assets/Script/ACY/VFX/DisappearVfxHelper.cs` | `DisappearVfxHelper` | 투사체/기믹의 상성 카운터·만료 소멸 시 10종 프리셋 2레이어 픽셀 파티클을 독립 풀링 재생 |
| 64 | `Assets/Script/ACY/VFX/EnemyHitParticles.cs` | `EnemyHitParticles` | 적 일반 피격 시 스탠스 색상의 비회전 32비트 도트 잉크 스플래터를 적 뒤 레이어에 풀링 재생 |
| 65 | `Assets/Script/ACY/VFX/EnemySpawnParticles.cs` | `EnemySpawnParticles` | 적 등장 시 CPU 제어 응집 텔레그래프 → 실체화 콜백 & 폭발 버스트를 재생하는 독립 풀링 VFX |
| 66 | `Assets/Script/ACY/VFX/Explosion.cs` | `Explosion` | 애니메이션 이벤트로 히트박스를 개폐해 1회 폭발 데미지와 쿨다운 제한 랜덤 피치 사운드 재생 |
| 67 | `Assets/Script/ACY/VFX/FireGear.cs` | `FireGear` | 상승하며 접촉 플레이어를 히트스톱·바인드·위치 고정 상태로 `0.12s` 간격 다단 피격시키는 톱니 |
| 68 | `Assets/Script/ACY/VFX/Frog.cs` | `Frog` | 클립 길이만큼 재생하며 접촉 플레이어에 대미지를 준 뒤 `GreenBossFrog` 풀에 반납되는 공격 |
| 69 | `Assets/Script/ACY/VFX/Hurricane.cs` | `Hurricane` | RGB 보스 속성에 따라 색상·트레일·대미지·특수효과가 분기되는 이동형 소용돌이 투사체 |
| 70 | `Assets/Script/ACY/VFX/Ice.cs` | `Ice` | 얼음망치에서 연쇄 생성되어 접촉 시 스턴·넉백·대미지를 부여하는 풀링 얼음 기둥 |
| 71 | `Assets/Script/ACY/VFX/IceHammer.cs` | `IceHammer` | Green 스탠스로만 파괴 가능하며, 미파괴 시 5개 `Ice` 기둥을 순차 소환하는 얼음망치 |
| 72 | `Assets/Script/ACY/VFX/IceHammerHitbox.cs` | `HitboxProxy` | 자식 히트박스의 `IDamageable` 피격 및 충돌 이벤트를 부모 `IceHammer`로 전달하는 프록시 |
| 73 | `Assets/Script/ACY/VFX/LightningBolt.cs` | `LightningBolt` | 지정 방향으로 회전 생성되어 속성별 트레일/효과(Red 강타/Blue 스턴)를 적용하는 번개 공격 |
| 74 | `Assets/Script/ACY/VFX/MagicBarrierVFX.cs` | `MagicBarrierVFX` | 벽에 9-슬라이스 발광 보라 마법 막과 파티클을 생성하고 해제 시 붕괴 페이드 후 파괴 처리 |
| 75 | `Assets/Script/ACY/VFX/MonsterShockParticles.cs` | `MonsterShockParticles` | 스턴 상태 몬스터 주변에 3종 절차적 전기 픽셀 파티클을 스케일/정렬 보정해 루프 재생 |
| 76 | `Assets/Script/ACY/VFX/MushRoom.cs` | `Mushroom` | Red 스탠스로만 파괴 가능하며, 3초 경과 시 폭발 후 `PoisonArea`를 생성하는 독버섯 기믹 |
| 77 | `Assets/Script/ACY/VFX/PoisonArea.cs` | `PoisonArea` | 영역 내 진입한 플레이어에게 0.5초 간격 DOT 데미지를 5초간 가하는 독 장판 |
| 78 | `Assets/Script/ACY/VFX/RedBossTeleportParticles.cs` | `RedBossTeleportParticles` | 레드보스/분신의 순간이동 소멸(가속 흡입)과 출현(이중 링+불티) 8레이어 픽셀 VFX 독립 풀링 |
| 79 | `Assets/Script/ACY/VFX/RgbSpawnTelegraph.cs` | `RgbSpawnTelegraph` | `Hurricane`/`IceHammer` 생성 전 실제 실루엣 형태로 파티클을 CPU 응집시키는 예고 VFX |
| 80 | `Assets/Script/ACY/VFX/ShockWave.cs` | `Shockwave` | 활성화 시 자식 `Animator` 클립을 1회 재생한 뒤 `PoolingManager`에 자동 반납되는 충격파 |
| 81 | `Assets/Script/ACY/VFX/WaterSpout.cs` | `WaterSpout` | 애니 이벤트로 히트박스를 개폐해 1회 대미지·수직 발사·스턴을 적용하는 물기둥 |
| 82 | `Assets/Script/ACY/VFX/Wind.cs` | `Wind` | 그린보스 바람 공격에 가로 바람선·도트 파티클을 더해 좌측 이동 후 `BossWindBlast` 풀 반납 |
| 83 | `Assets/Script/ACY/VFX/WorldGaugeStyler.cs` | `WorldGaugeStyler` | 월드 공간 `Slider` 게이지에 픽셀 테두리·하이라이트를 적용하고 좌우 반전 시 방향을 유지 |

### 9.3 `Assets/Script/KKH/` (11개 — 존 스트리밍 · 씬 전환 · 기믹 · 함정)

| # | 파일 경로 | 클래스/인터페이스명 | 핵심 역할 |
|---|---|---|---|
| 1 | `Assets/Script/KKH/IInteractable.cs` | `IInteractable` | 플레이어 상호작용 대상(`Interact()`)을 정의하는 공통 인터페이스 |
| 2 | `Assets/Script/KKH/TrapManager.cs` | `TrapManager` | `IDamageable` 피격을 `isActInteract` 불리언 플래그로 중계하는 함정 트리거 브리지 |
| 3 | `Assets/Script/KKH/Gimmick/Lever/Lever.cs` | `Lever` | `IInteractable` 구현 레버 기믹으로 작동 시 세이브 기록 및 `onLeverActivate` UnityEvent 실행 |
| 4 | `Assets/Script/KKH/Gimmick/PressurePlate/PressurePlate.cs` | `PressurePlate` | 상단 법선(`normal.y < -0.7f`) 밟기 감지 후 트리거 전환·이펙트/SFX·세이브를 처리하는 발판 |
| 5 | `Assets/Script/KKH/Gimmick/Wall/Wall.cs` | `Wall` | `MagicBarrierVFX`와 연동해 파괴(`Collapse`)·복구(`Rebuild`) 및 세이브 동기화를 처리하는 결계 벽 |
| 6 | `Assets/Script/KKH/Scene/SceneTransitionTrigger.cs` | `SceneTransitionTrigger` | 플레이어 진입 시 지연 후 `GameManager.LoadScene`으로 다음 씬 전환을 트리거하는 포탈 영역 |
| 7 | `Assets/Script/KKH/Tilemap/Zone.cs` | `Zone` | 타일맵 구역 트리거 감지, 인접 구역 ID/스폰 포인트 보유 및 타일맵 바운드 자동 콜라이더 맞춤 |
| 8 | `Assets/Script/KKH/Tilemap/ZoneManager.cs` | `ZoneManager` | 씬별 존 프리팹 비동기 스트리밍·캐싱·토글, 안전 텔레포트 및 세이브 기반 이어하기 총괄 |
| 9 | `Assets/Script/KKH/Tilemap/ZoneSpawnPoint.cs` | `ZoneSpawnPoint` | 에디터 씬 뷰에 녹색 구체/방향선 기즈모로 존 스폰 위치를 시각화하는 마커 |
| 10 | `Assets/Script/KKH/Trap/Bomb.cs` | `Bomb` | 피격 시 파괴 세이브 기록 후 1.5초 뒤 `OverlapCircleAll(3f)`로 플레이어·적 모두에게 폭발 피해 |
| 11 | `Assets/Script/KKH/Trap/Spike.cs` | `Spike` | 트리거 진입 및 체류(`FixedUpdate`) 동안 플레이어에게 지속 피해를 입히는 가시 함정 |

### 9.4 `Assets/Script/KSW/` (15개 — 게임 매니저 · 세이브 · UI · 설정)

| # | 파일 경로 | 클래스/타입명 | 핵심 역할 |
|---|---|---|---|
| 1 | `Assets/Script/KSW/BossUIStyler.cs` | `BossUIStyler` | 보스 HP 바 및 동적 폭 언더라인 네임플레이트 스타일링, 시인성 보정 및 지연 데미지 트레일 제어 |
| 2 | `Assets/Script/KSW/DisplaySettingsManager.cs` | `DisplaySettingsManager` | 전체화면/16:9 해상도 프리셋 저장·적용, Alt+Enter 동기화, 16:9 레터박스 카메라/CanvasScaler 제어 |
| 3 | `Assets/Script/KSW/GameClear.cs` | `GameClear`, `EndingButtonFeedback` | 클리어 시 세이브/세션 정리 후 다단계 엔딩 시퀀스(CHROMA·감사 문구·부유 입자·버튼 등장) 연출 |
| 4 | `Assets/Script/KSW/GameManager.cs` | `GameManager` | 비동기 씬 전환 페이드 커튼, 이어하기 부트스트랩, 일시정지 및 비-게임플레이 씬 세션 정리 |
| 5 | `Assets/Script/KSW/GameStarting.cs` | `GameStarting` | 메인 메뉴의 New Game/Continue(그레이스케일 분기)·확인 모달·설정/가이드/라이선스 및 ESC 스택 제어 |
| 6 | `Assets/Script/KSW/KeyBindingManager.cs` | `KeyBindSlot`, `KeyBindingManager` | 8개 키 슬롯 InputSystem Binding Override, 중복 스왑, `PlayerPrefs` 저장, 튜토리얼 텍스트 치환 |
| 7 | `Assets/Script/KSW/KeyBindingPanel.cs` | `KeyBindingPanel` | `CanvasGroup` 기반 키 설정 UI 패널로 실시간 키보드/마우스 입력 캡처, 예약 키 경고 및 초기화 제공 |
| 8 | `Assets/Script/KSW/PersistentEntity.cs` | `PersistentEntity` | 존 프리팹 내 영속 저장 대상에 `ZoneId`와 결정론적 형제 경로 `EntityId`를 보관하는 식별 컴포넌트 |
| 9 | `Assets/Script/KSW/PlayerHudStyler.cs` | `PlayerHudStyler` | 플레이어 HP/Ink/SpecialInk 픽셀 스타일링, 지연 화이트 트레일, 힐 입자 및 클릭-소모 버스트 풀 처리 |
| 10 | `Assets/Script/KSW/SaveManager.cs` | `SaveManager` | JSON 원자적 파일 저장/로드(`.tmp`), Dirty 디바운스 자동 저장, 결정론적 ID 부여 및 존/보스전 복원 |
| 11 | `Assets/Script/KSW/SettingsUIStyler.cs` | `SettingsUIStyler`, `UIButtonSound` | 설정·가이드·라이선스·확인 모달을 양피지/MaruMinya 픽셀 테마로 스타일링하고 클릭음 컴포넌트 부착 |
| 12 | `Assets/Script/KSW/Sound.cs` | `SoundControl` | 설정창 BGM/SFX 슬라이더·음소거 버튼·퍼센트 텍스트를 `GameManager`·`AudioManager`와 동기화 |
| 13 | `Assets/Script/KSW/StatusImage.cs` | `StatusImage` | 싱글톤 UI `Image`로 현재 스탠스(0~3) 및 스킬(4~7) 아이콘 스프라이트 교체 |
| 14 | `Assets/Script/KSW/UI.cs` | `UI` | 영속 UI 싱글톤으로 HUD 게이지, 보스바, 대화창, 설정 모달 및 `PaletteSlice` 팔레트 휠 총괄 |
| 15 | `Assets/Script/KSW/Editor/SaveDataDebugMenu.cs` | `SaveDataDebugMenu` | 에디터 상단 `Tools/Save/세이브 데이터 삭제` 디버그 메뉴 및 메뉴 활성 검증기 제공 |
