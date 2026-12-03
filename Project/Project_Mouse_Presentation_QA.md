# Project Mouse (CHROMA) — 발표·평가 대비 핵심 요약 & 예상 Q&A

> **원본 기술 문서**: [Project_Mouse_Core_Algorithms.md](file:///D:/acy/Project_Mouse/Project/Project_Mouse_Core_Algorithms.md)  
> **프로젝트 개요**: Unity 6 URP 2D 기반, 32-bit 픽셀 아트 액션 플랫포머 (C# 스크립트 132개)

---

## 1. 한눈에 보는 30초 핵심 요약

- **한 줄 정의**: 마우스로 그린 궤적(`TrailRenderer`)을 실시간 물리 콜라이더(`EdgeCollider2D`)로 구워 **공격 선(좌클릭)**과 **임시 발판(우클릭)**을 동시에 활용하는 2D 액션 플랫포머입니다.
- **4가지 핵심 기둥**:
  1. **실시간 선 베이킹 & 스탠스 전투**: 그리는 즉시 잉크를 소모하고, 떼는 순간 물리 판정·이펙트·스탠스(Red/Green/Blue/White) 상성 전투로 이어집니다.
  2. **수학·물리 기반 적/보스 AI**: 5대 전투 인터페이스(`IDamageable` 등) 위에서 포물선 역산, 동적 중력, 벽 반사(`Reflect`), 레이-AABB 교차 등 기하/물리 알고리즘으로 패턴을 구현했습니다.
  3. **무중단 Zone 스트리밍 & 결정론적 세이브**: 인접 구역만 비동기 로드/비활성 캐싱하고, 형제 인덱스 기반 ID(`PersistentEntity`)와 `.tmp` 원자적 교체로 상태를 안전하게 저장/복원합니다.
  4. **프레임 드랍 없는 풀링 & 절차적 32-bit 픽셀 VFX**: 일반 오브젝트(`PoolingManager`)와 파티클(`ParticleManager`)을 분리해 프레임당 2개씩 분산 프리워밍하며, 런타임 포인트 텍스처로 도트 이펙트를 생성합니다.

---

## 2. 외우기 쉬운 파트별 3줄 요약 (암기 카드)

### ① 선 그리기 & 잉크 / 스탠스 (`Paint`, `Player`, `PlayerInputScript`, `PalRadialSelector`)
- **원리**: `AttackCursor`가 반경 `15f`로 마우스를 제한 → `Paint`가 `TrailRenderer` 정점(최대 2000)을 추적 → 릴리즈 시 `SetColliderPointsFromTrail()`로 로컬 변환해 `EdgeCollider2D.points`에 대입(수명 `0.5s`).
- **자원 분리**: 좌클릭 일반 공격은 **일반 잉크(`ink`)**, 우클릭 발판과 W 스킬 공격은 **특수 잉크(`specialInk`)** 사용. 우클릭 발판은 W 스킬 상태를 소모하지 않음.
- **하이리스크-하이리턴 스킬**: 특수 잉크를 많이 쓸수록(잔여 비율이 낮을수록) 보너스가 커져 **최대 3.0배(Red)** 데미지. 스탠스별 효과는 **Red(2배+강타), Green(HP +2 회복), Blue(1.5초 스턴), White(스킬 히트 이펙트)**.
- **팔레트 선택**: `EventTrigger` 누락을 막기 위해 팔레트 로컬 **극좌표(중앙 반경 `189f` = White, 바깥 120° 3분할 = Red/Blue/Green)**로 판정하며 닫히기 직전 1회 강제 평가.

### ② 플레이어 조작 (`Player`, `PlayerStatus`)
- **이동·점프·대시**: `jumpCount(2 → 1 → 0)` 구조로 **지상 점프 1회 + 공중 대시 1회**. 점프 키를 빨리 떼면 `vy = 0`으로 **가변 점프** 구현.
- **착지 & 대시**: `BoxCast(0.3f)` + 윗면 법선(`normal.y > 0.5f`)으로 착지 판정. 공중 대시는 마우스 방향으로 `Impulse` 발사(무적 없음).
- **상태이상**: `CanMove`로 넉백·스턴·빙의·속박을 통합 제어. 무적 시 적 콜라이더와 `IgnoreCollision` 적용(`0.75s` 안전 폴백 해제).

### ③ 적 & 보스 AI (`EnemyStatus`, 일반 6종, 보스 4종)
- **상성**: **Red > Green > Blue > Red** 가위바위보 구조 (약점 `1.5x`, 저항 `0.5x`, 동일/`None`/`White` `1.0x`).
- **일반 적 6종 핵심**:
  - `Basic`(순찰/추적 근접) / `Archer`(포물선 역산 화살 + 낙사 방지 백스텝) / `Flying`(코사인 비행 + 수직 급강하)
  - `Ghost`(8자 리사주 비행 + 무적 돌진 + 4초 빙의 및 `A/D` 연타 탈출) / `Jump`(동적 중력 도약 + 공중 피격 시 강제 추락) / `ParryingShield`(패링 중 무효화 + 임펄스 카운터 돌진)
- **보스 4종 핵심**:
  - **Red**: 가중치 4패턴(화살/구체/분신 메테오/십자 레이저), 50% 분노, 10% 4줄기 회전 탄막.
  - **Blue**: 상시 물기둥 + 할퀴기/벽 반사 돌진/45° 레이저, 10% 4방향 레이-AABB 교차 다중 분신 돌진.
  - **Green**: 3개 병렬 코루틴(새/개구리/Red 전용 파괴 꽃함정), 50% 정령 9기 보호막(귀환 시 HP +20), 10% 소환수 `Mantis`.
  - **RGB(ECLIPSE)**: 1~2패턴마다 속성 순환 + 약점 카운터 파훼 기믹(독버섯=Red, 얼음망치=Green 등), 10% `BlackHole` 인력+폭발.

### ④ 맵 스트리밍 · 카메라 · 세이브 · 최적화 (`ZoneManager`, `CameraSetting`, `SaveManager`, `PoolingManager`, `ParticleManager`)
- **맵 스트리밍**: 현재 `Zone` + 인접 `connectedZoneIds`만 활성화. 벗어난 존은 파괴하지 않고 `SetActive(false)` 캐싱해 적/기믹 상태 유지, 미로드 존은 `InstantiateAsync` + `sceneGeneration`으로 레이스 컨디션 차단.
- **카메라**: `ConfinerZone` 진입/이탈을 **LIFO 스택**으로 관리. 워프 시 `SnapToTarget()`으로 잔상 제거, `CameraShake`는 기존 임펄스 `Clear()` 후 재생해 누적 방지.
- **세이브**: `save_data.json.tmp` 작성 후 교체하는 **원자적 저장** + `0.35s` Dirty 디바운스. 프리팹 재로드에도 일치하도록 존 루트 기준 형제 경로(예: `"2/0/4"`)로 `PersistentEntity` ID 자동 부여.
- **풀링 & VFX**: 일반 풀(`PoolingManager`)과 파티클 풀(`ParticleManager`) 분리, 씬 전환 후 프레임당 최대 2개 분산 프리워밍, 픽셀 깨짐 방지용 `FilterMode.Point` 런타임 텍스처 및 음수 스케일 보정.

---

## 3. 평가자 예상 질문 & 모범 답변 (Q&A)

### A. 게임플레이 & 기획 의도

**Q1. 마우스로 선을 그리는 메커닉이 기존 플랫포머와 어떤 차별점이 있고, 공격과 발판의 자원을 왜 분리했나요?**
> **A.** 마우스 커서 이동 자체가 공격 궤적이자 지형이 되기 때문에, 플레이어가 전장을 직접 설계하며 싸우는 능동적인 액션을 제공합니다.  
> 만약 공격과 발판이 같은 잉크를 공유하면 전투 중 이동/회피용 발판을 깔지 못하거나, 반대로 발판을 쓰느라 공격을 못 하는 답답함이 생깁니다. 그래서 일반 공격은 `ink`, 발판과 W 스킬은 `specialInk`로 분리해 **기본 교전과 지형 활용이 서로 발목을 잡지 않도록** 설계했습니다. 또한 발판을 그릴 때는 W 스킬이 소모되지 않도록 분기해 오작동을 막았습니다.

**Q2. W 스킬 데미지가 특수 잉크를 많이 쓸수록(잔여량이 적을수록) 강해지는 이유는 무엇인가요?**
> **A.** 짧게 긋고 끝내는 플레이보다 **잉크 고갈 리스크를 감수하고 길게 그리거나 연속 발판 이후 과감하게 스킬을 쓰는 하이리스크-하이리턴**을 유도하기 위해서입니다. 잔여 비율이 `0.8` 초과면 `+0.1x` 보너스에 그치지만, `0` 이하까지 모두 소모하면 `+1.0x`가 추가되어 Red 스탠스 기준 **최대 3.0배**까지 화력이 올라갑니다.

**Q3. 4가지 스탠스(Red/Green/Blue/White)와 원소 상성은 어떻게 전투에 다양성을 주나요?**
> **A.** 단순히 데미지 `1.5x / 0.5x` 상성(`Red > Green > Blue > Red`)뿐만 아니라, **W 스킬 부가효과**(Red 극딜, Green 회복, Blue 1.5초 스턴)와 **보스전 기믹 파훼**(Red 보스 화염 화살=Blue 파훼, Green 보스 꽃함정/RGB 독버섯=Red 파훼, RGB 얼음망치=Green 파훼)까지 연결해 상황에 맞춰 스탠스를 계속 스위칭하도록 설계했습니다.

---

### B. 핵심 기술 & 트러블슈팅

**Q4. `TrailRenderer`를 실시간 `EdgeCollider2D`로 변환할 때 성능이나 판정 문제는 어떻게 해결했나요?**
> **A.** 크게 세 가지를 처리했습니다.  
> 1. **GC 할당 최소화**: `Paint.cs`에 `Vector3[2000]` 버퍼를 미리 할당해 `trail.GetPositions()`에 재사용합니다.  
> 2. **좌표계 변환 및 중복 타격 방지**: 월드 정점을 `InverseTransformPoint`로 로컬 변환해 `EdgeCollider2D.points`에 넣고, 한 획당 `HashSet<IDamageable>`로 동일 대상 중복 피격을 막습니다.  
> 3. **색상 잠금(Color Locking)**: 선이 발동되어 사라지는 중(`!isMove && lifeTime > 0`)에는 스탠스를 바꿔도 기존 선 색이 바뀌지 않도록 보호하고, `PaintVFX`에서도 발동 시점 그라디언트를 `CloneGradient()`로 스냅샷 고정합니다.

**Q5. 스탠스 선택 UI(`PalRadialSelector`)를 Unity 기본 `EventTrigger` 대신 극좌표 계산으로 만든 이유는 무엇인가요?**
> **A.** 팔레트 키를 누른 채 마우스를 빠르게 튕기고(Flick) 바로 떼면, `EventTrigger.PointerEnter`가 UI 영역을 건너뛰어 인식이 누락되는 문제가 발생합니다. 이를 해결하기 위해 팔레트 로컬 좌표(`ScreenPointToLocalPointInRectangle`)에서 **거리(`centerRadius = 189f` 이하 White)와 각도(`Atan2` 기반 120° 3분할)**로 판정하고, 외곽 거리 제한(`useMaxRadius`)을 기본 비활성화했으며, 팔레트가 닫히기 직전에도 `EvaluateSelection(forceApply: true)`를 1회 강제 실행해 1프레임 입력도 놓치지 않게 했습니다.

**Q6. 오브젝트 풀링을 `PoolingManager`와 `ParticleManager` 두 개로 분리하고, 분산 프리워밍을 도입한 이유는 무엇인가요?**
> **A.** 일반 투사체/적 오브젝트와 파티클은 생명주기가 다릅니다. 파티클은 재생이 끝나면 `ParticleSystemStopAction.Callback`으로 자동 반납되어야 하고 씬 언로드 시 파괴되지 않도록 `ParticleManager` 하위에 묶어 관리하는 것이 안전하기 때문에 분리했습니다.  
> 또한 씬 시작 직후 모든 풀을 한 번에 생성하면 스파이크가 발생하므로, 두 매니저 모두 **프레임당 최대 2개씩 분산 프리워밍**해 로딩 직후 프레임 드랍을 방지했습니다.

**Q7. Zone 기반 맵 스트리밍에서 비동기 로딩 중 씬이 바뀌는 레이스 컨디션이나 상태 유실은 어떻게 막았나요?**
> **A.** `ZoneManager`는 현재 구역과 인접 구역만 켜고, 벗어난 구역은 파괴하지 않고 `SetActive(false)`로 `cachedZones`에 보관해 적이나 기믹 상태를 유지합니다. 미로드 구역을 `InstantiateAsync`로 생성할 때는 **`sceneGeneration` 카운터**를 비교해, 로드 완료 시점에 이미 씬이 전환되었다면 즉시 폐기하여 레이스 컨디션을 차단합니다.

**Q8. 세이브 데이터 손상 방지와 프리팹 재로드 시 오브젝트 식별(`PersistentEntity`)은 어떻게 구현했나요?**
> **A.** 저장 시 `save_data.json`을 직접 덮어쓰지 않고 `.tmp` 파일에 먼저 쓴 뒤 교체(`File.Move`)하는 **원자적 저장**으로 중간 크래시에 의한 파일 손상을 막았습니다. 또한 잦은 I/O를 줄이기 위해 `0.35s` Dirty 디바운스를 적용했습니다.  
> 프리팹이 다시 인스턴스화되어도 같은 적/기믹을 식별할 수 있도록, 존 로드 시 7종 엔티티(`EnemyStatus`, `EnemyTrigger`, `Wall`, `PressurePlate`, `Lever`, `IcePlatform`, `Bomb`)에 **존 루트 기준 형제 인덱스 경로(예: `"2/0/4"`)**를 결정론적으로 부여해 100% 매칭합니다.

---

### C. 수학·물리 & 보스 AI 구현

**Q9. 적과 보스 패턴에 사용된 수학·물리 알고리즘 중 대표적인 사례를 설명해주세요.**
> **A.** 대표적으로 세 가지가 있습니다.  
> 1. **궁수(`Arrow`) & 점프 적(`JumpEnemyAttack`) 포물선 제어**: 궁수는 도달 시간 `0.8s`를 고정하고 초기 속도 $v_y = \frac{\Delta y - \frac{1}{2}gT^2}{T}$를 역산해 지형 높낮이에 맞춰 정확히 사격하며, 점프 적은 목표 높이·체공 시간에 맞춰 `gravityScale`을 동적으로 계산해 도약합니다.  
> 2. **블루 보스 벽 반사 돌진**: `RaycastAll`로 맵 경계 법선을 감지해 `Vector3.Reflect(dashDir, hit.normal)`로 당구공처럼 반사 돌진합니다.  
> 3. **블루 보스 3페이즈 다중 분신 돌진**: 맵 경계 AABB와 4갈래 직선의 교점을 `GetRayIntersectionDistance`로 계산해, 본체와 분신 3기가 정확한 양 벽 끝까지 예고선(`BlueBossWarningLine`)을 긋고 동시 돌진합니다.

**Q10. 보스나 특수 적의 무적·패링·피격 캔슬 같은 예외 처리는 어떻게 구조화했나요?**
> **A.** `EnemyStatus`에 직접 보스별 예외 코드를 넣지 않고 **`IHitReaction` 인터페이스(`OnBeforeTakeDamage`, `OnAfterTakeDamage`)**로 분리했습니다. 예를 들어 `ParryingShieldEnemy`의 패링 무효화, `Ghost`의 돌진 중 무적, `Jump` 적의 공중 피격 시 강제 추락(`vy = -12`), `RedBoss`의 메테오 캐스팅 캔슬 등을 각 적 스크립트가 훅으로 처리해 결합도를 낮췄습니다.

**Q11. 16:9 해상도 대응, 카메라 워프 잔상, 일시정지 중 UI 사운드 같은 디테일은 어떻게 처리했나요?**
> **A.**  
> - **16:9 레터박스(`DisplaySettingsManager`)**: 비-16:9 모니터에서도 게임 비율이 깨지지 않도록 카메라 `rect`로 레터/필러박스를 계산하고 `CanvasScaler`를 자동 보정하며, `Alt+Enter` 외부 전환 시 `0.35s` 유예 동기화를 둡니다.  
> - **카메라 워프(`CameraSetting`)**: 텔레포트 시 `OnTargetObjectWarped`와 `InvalidateBoundingShapeCache()`를 호출해 Cinemachine 댐핑 잔상 없이 즉시 스냅합니다.  
> - **사운드(`AudioManager`)**: UI `AudioSource`에 `ignoreListenerPause = true`를 적용해 일시정지 중에도 UI 효과음이 나며, 동일 SFX는 프레임당 최대 2회로 제한해 볼륨 폭주를 막습니다.
