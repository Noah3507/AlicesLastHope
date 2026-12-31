// 1장 보스 「흔들말(유니)」 보스전 (Claude 작성) — 기획서 1-7 「보스전 기믹: 흔들말」 그대로
//  기본 패턴 (1M 안에서 시전, 확률 같음, 같은 패턴 연속 X, 사이 0.7초)
//   · 뿔찌르기      예고 0.5(머리 숙임) → 1M 찌르기 → 복귀 0.7            피해 20
//   · 앞발 휘두르기  콧바람 소리 0.5초 전 → 왼발 부채꼴 반지름 1.5M → 0.7   피해 10
//   · 뒷발 휘두르기  예고 0.5(땅 긁기) → 시계 방향 한 바퀴 0.8, 2M → 0.7   피해 25
//  특수 패턴: 돌진 (쿨타임 20초, 도는 동안 무적)
//   · 다리는 움직이지 않는다. 머리만 낮추고 발바퀴로 미끄러진다.
//   · 바퀴로 트랙을 3.5초 돌고 동서남북 중 한 곳에 급정지 → 0.3초 땅 긁기 → 순간 돌진 x3 (피해 50)
//   · 세 번 다 피하면 8초 그로기(받는 피해 2배) → 1.5초 회전으로 튕겨냄(피해 20, 0.5M). 한 번이라도 맞으면 그로기 없음
// 보이는 것과 소리는 UnicornBossFX.cs, 동작 클립은 UNI_Unicorn/Battle 폴더.
// 앨리스 쪽 코드는 전혀 모른다: 앨리스에는 UnicornBossTarget 을 붙이고, 앨리스 공격이 닿으면 TakeDamage(피해) 를 부르면 된다.
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace AliceProto
{
    [DefaultExecutionOrder(50)]
    public class UnicornBoss : MonoBehaviour
    {
        public enum Pattern { HornStab, FrontSwipe, BackSpin }

        [Header("연결")]
        [Tooltip("앨리스. 비워 두면 씬에서 UnicornBossTarget 을, 없으면 Player 태그를 찾음")] public UnicornBossTarget target;
        [Tooltip("켜면 아래 좌표를 경기장 가운데로 씀. 끄면 보스가 놓인 자리가 가운데")] public bool useArenaCenter = false; public Vector3 arenaCenter = new Vector3(30.7f, -2.6f, -227.7f);
        [System.Serializable] public class FloatEvent : UnityEvent<float> { } [System.Serializable] public class StringEvent : UnityEvent<string> { }
        [Tooltip("체력이 바뀔 때마다 0~1")] public FloatEvent onHpChanged = new FloatEvent(); [Tooltip("체력 50%, 20% 대사")] public StringEvent onLine = new StringEvent(); [Tooltip("그로기 시작")] public UnityEvent onGroggy = new UnityEvent();
        [Tooltip("체력이 0이 된 순간 (종료 컷씬 1-6을 바로 틀 때)")] public UnityEvent onDefeated = new UnityEvent(); [Tooltip("쓰러지는 동작까지 끝난 뒤")] public UnityEvent onCollapsed = new UnityEvent();
        [Header("보스")]
        public int maxHp = 120; [Tooltip("보스 크기 배율. 1-4 컷씬에서 커진 크기는 2.5. 공격 범위는 이 값에 맞춰 같이 커짐")] public float bossScale = 3.3f; [Tooltip("바닥 가운데에서 외벽까지")] public float arenaRadius = 42f;
        public GameObject[] activateOnDeath = new GameObject[0]; public GameObject[] deactivateOnDeath = new GameObject[0];
        [Header("이동")]
        public float chaseSpeed = 5f; [Tooltip("멀리 있을 때 달려오는 속도")] public float farChaseSpeed = 12f; public float turnSpeed = 170f; [Tooltip("이 거리 안이면 기본 패턴 시전 (몸 앞쪽에서 앨리스까지)")] public float attackGap = 1f; public float patternRest = 0.7f;
        [Header("기본 패턴 피해·범위")]
        public int hornDamage = 20; public float hornLunge = 1f; public int swipeDamage = 10; public float swipeRadius = 1.5f; [Tooltip("앞발을 휘두르며 내딛는 거리")] public float swipeStep = 0.45f; public int spinDamage = 25; public float spinRadius = 2f;
        [Header("특수 패턴: 돌진")]
        public float specialCooldown = 20f; public float trackTime = 3.5f; public float trackSpeed = 80f; [Tooltip("순간 돌진 속도 (m/s)")] public float dashSpeed = 95f; public float dashWarn = 0.3f; public int dashDamage = 50; public int dashCount = 3; public float wallDaze = 0.5f;
        public float groggyTime = 8f; public float wakeSpinTime = 1.5f; public int wakeDamage = 20; public float wakeKnock = 0.5f;
        [Header("게임 연결 (Step 21에서 추가. 기본값이면 원본과 똑같이 동작)")]
        [Tooltip("돌진 예고의 마지막 몇 초 동안 조준 방향을 고정할지. 0 = 원본처럼 발사 순간까지 따라감")] public float dashAimLock = 0f;
        [Tooltip("그로기가 끝나기 몇 초 전부터 기상 회전 예고(wakeWarning)를 켤지. 0 = 없음")] public float wakeWarnTime = 0f;
        [Tooltip("피격 상자를 트리거로 만들지. 끄면 일반 충돌체")] public bool hitBoxTrigger = true;
        [Tooltip("맞은 앨리스를 이 코드가 직접 밀지. 끄면 knockDir·knockDistance 만 알려 줌 (몸이 겹칠 때 비켜나게 하는 기능은 그대로)")] public bool applyHitKnock = true;

        // ---- 밖에서 읽는 상태
        [System.NonSerialized] public string state = ""; [System.NonSerialized] public bool invincible, groggy; [System.NonSerialized] public int hp; public bool Dead { get { return dead; } } public float SpecialIn { get { return Mathf.Max(0f, specialAt - Time.time); } }
        public System.Action<string> onEvent;     // 테스트·연출용 알림
        // ---- Step 21: 바닥 예고와 피해 연결이 읽는 상태
        /// <summary>돌진 예고 중 / 방향이 고정된 뒤 / 기상 회전 예고부터 회전이 끝날 때까지 / 회전 중</summary>
        [System.NonSerialized] public bool dashAiming, dashLocked, wakeWarning, wakeSpinning;
        /// <summary>지금 판정 중인 공격이 앨리스를 미는 방향과 거리. target.TryHit 직전에 정해짐</summary>
        [System.NonSerialized] public Vector3 knockDir; [System.NonSerialized] public float knockDistance;
        /// <summary>싸우는 중인지 (시작 전, StopFight 뒤, 쓰러진 뒤는 false)</summary>
        public bool Fighting { get { return ready && !dead && !stopped && isActiveAndEnabled; } }
        public BoxCollider HitBox { get { return box; } } public float FloorY { get { return floorY; } }
        /// <summary>앨리스 중심이 이 거리 안이면 맞음: 돌진 좌우 폭의 절반, 기상 회전 반지름</summary>
        public float DashHalfWidth { get { return 0.24f * S + AliceR; } } public float WakeRadius { get { return 0.82f * S + AliceR; } }
        /// <summary>지금 자리에서 바라보는 쪽 벽까지의 거리</summary>
        public float WallDistance { get { return ToWall(transform.position, Flat(transform.forward).normalized); } }
        bool stopped;

        Transform model; Animator anim; UnicornBossFX fx; BoxCollider box; float damageMul = 1f; bool ready; Quaternion rot0; Vector3 pos0; Vector3 center; float floorY, specialAt; bool dead, pushOff, said50, said20; Pattern? last;
        float roll, rollWant, flinch; Vector3 flinchAxis = Vector3.right;
        float S { get { return bossScale; } }
        float K { get { return bossScale / 2.5f; } }     // 아래 거리 값들은 2.5배 기준 → 크기에 맞춰 늘림
        UnicornBossTarget P { get { return target; } }
        const float AliceR = 0.3f, NoseLen = 0.98f;     // NoseLen = 머리를 낮췄을 때 뿔끝까지 (xS)

        void Start()
        {
            FindTarget(); center = useArenaCenter ? arenaCenter : transform.position; floorY = center.y; pos0 = new Vector3(transform.position.x, floorY, transform.position.z); rot0 = Quaternion.Euler(0f, transform.eulerAngles.y, 0f); transform.SetPositionAndRotation(pos0, rot0);
            anim = GetComponentInChildren<Animator>(true); model = anim.transform; model.gameObject.SetActive(true); anim.applyRootMotion = false; anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            model.localPosition = Vector3.zero; model.localRotation = Quaternion.identity; model.localScale = Vector3.one * 1.65f * S; anim.Play("Idle", 0, 0f); anim.Update(0f);
            fx = GetComponent<UnicornBossFX>(); if (!fx) fx = gameObject.AddComponent<UnicornBossFX>(); fx.Init(model, S, floorY); MakeHitBox(); ready = true; Begin();
        }
        void OnEnable() { if (ready) ResetFight(); }
        void FindTarget()
        {
            if (target != null) return; target = FindFirstObjectByType<UnicornBossTarget>(); if (target != null) return;
            var g = GameObject.FindGameObjectWithTag("Player"); if (g != null) { target = g.AddComponent<UnicornBossTarget>(); Debug.LogWarning("[유니콘 보스] Player 태그를 찾아 노립니다. 피해를 받으려면 앨리스에 UnicornBossTarget 을 붙이고 onDamaged 를 연결하세요.", g); }
        }
        /// <summary>앨리스 무기가 닿을 판정 상자 (트리거, 물리로 밀지 않음)</summary>
        void MakeHitBox()
        {
            var t = transform.Find("HitBox"); if (t == null) { t = new GameObject("HitBox").transform; t.SetParent(transform, false); t.gameObject.layer = gameObject.layer; t.gameObject.tag = gameObject.tag; } box = t.GetComponent<BoxCollider>(); if (!box) box = t.gameObject.AddComponent<BoxCollider>(); box.isTrigger = hitBoxTrigger; box.center = new Vector3(0f, 0.5f * S, 0.02f * S); box.size = new Vector3(0.46f * S, 1.0f * S, 1.25f * S);
            var rb = GetComponent<Rigidbody>(); if (!rb) rb = gameObject.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false;
        }
        void Begin() { stopped = false; hp = maxHp; dead = said50 = said20 = false; last = null; specialAt = Time.time + specialCooldown; box.enabled = true; onHpChanged.Invoke(1f); StartCoroutine(Brain(true)); }
        /// <summary>처음부터 다시 (앨리스가 쓰러져 재도전할 때)</summary>
        public void ResetFight() { if (!ready) return; StopAllCoroutines(); fx.StopAllCoroutines(); fx.ClearLoose(); ResetState(); transform.SetPositionAndRotation(pos0, rot0); Begin(); }
        /// <summary>싸움 멈춤 (컷씬 전환 등). 다시 시작은 ResetFight</summary>
        public void StopFight() { if (!ready || dead) return; StopAllCoroutines(); ResetState(); stopped = true; state = "멈춤"; }
        /// <summary>앨리스 공격이 닿았을 때 부름. 무적(특수 패턴)이면 무시, 그로기면 2배. 실제로 들어간 피해를 돌려줌</summary>
        public int TakeDamage(int damage)
        {
            if (!ready || dead || stopped || invincible || damage <= 0) return 0; int d = Mathf.Max(1, Mathf.RoundToInt(damage * damageMul)); hp = Mathf.Max(0, hp - d); flinch = 1f; if (P != null) { Vector3 k = Flat(P.transform.position - transform.position).normalized; flinchAxis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, -k)); } fx.Play(fx.sfxHit, 0.9f, Random.Range(0.92f, 1.08f)); onHpChanged.Invoke(hp / (float)maxHp);
            if (hp <= 0) { StopAllCoroutines(); fx.StopAllCoroutines(); StartCoroutine(Die()); } return d;
        }

        // ================================================================ 순서
        IEnumerator Brain(bool intro)
        {
            if (intro) { state = "등장"; Play("Rage", 0.2f); fx.Play(fx.sfxNeigh, 1f); yield return Wait(1.8f); Play("Idle", 0.3f); yield return Wait(0.3f); }
            while (!dead)
            {
                if (P == null) { FindTarget(); yield return null; continue; }
                if (Time.time >= specialAt) { yield return Special(); continue; }
                yield return Chase(); if (Time.time >= specialAt) continue;
                yield return Do(Pick()); yield return Rest(patternRest);
            }
        }
        Pattern Pick() { var c = new List<Pattern> { Pattern.HornStab, Pattern.FrontSwipe, Pattern.BackSpin }; if (last.HasValue) c.Remove(last.Value); var p = c[Random.Range(0, c.Count)]; last = p; return p; }
        IEnumerator Do(Pattern p) { return p == Pattern.HornStab ? HornStab() : p == Pattern.FrontSwipe ? FrontSwipe() : BackSpin(); }

        /// <summary>테스트용: 지금 하던 것을 멈추고 이 패턴부터 (0 뿔 1 앞발 2 뒷발 3 돌진 4 그로기)</summary>
        public void Force(int i) { if (dead || !ready || stopped || P == null) return; StopAllCoroutines(); ResetState(); StartCoroutine(ForceCo(i)); }
        IEnumerator ForceCo(int i)
        {
            if (i < 3) { specialAt = Mathf.Max(specialAt, Time.time + 8f); yield return Chase(); last = (Pattern)i; yield return Do((Pattern)i); yield return Rest(patternRest); }
            else if (i == 3) yield return Special(); else yield return Groggy();
            StartCoroutine(Brain(false));
        }
        void ResetState() { invincible = groggy = pushOff = false; ClearWarnings(); damageMul = 1f; rollWant = 0f; fx.StopAll(); Play("Idle", 0.15f); }

        void ClearWarnings() { dashAiming = dashLocked = wakeWarning = wakeSpinning = false; }

        // ================================================================ 기본 이동
        IEnumerator Chase()
        {
            state = "추적"; float sp = 0f; bool running = false; float near = 0f;
            while (!dead)
            {
                float dt = Time.deltaTime; Vector3 d = Flat(P.transform.position - transform.position); float ang = Vector3.Angle(transform.forward, d); float gap = Gap(); Turn(d, turnSpeed * dt);
                if (gap <= attackGap * K && ang < 22f) break; near = gap <= attackGap * K ? near + dt : 0f; if (near > 1.6f) break;     // 바짝 붙어 빙빙 도는 경우
                if (Time.time >= specialAt) break;
                float want = gap > attackGap * K * 0.8f && ang < 70f ? Mathf.Lerp(chaseSpeed, farChaseSpeed, Mathf.InverseLerp(5f, 18f, gap)) * Mathf.Clamp01((gap - attackGap * K * 0.5f) / 1.6f + 0.35f) * Mathf.InverseLerp(75f, 25f, ang) : 0f; sp = Mathf.MoveTowards(sp, want, 11f * dt); if (sp > 0.05f) Move(transform.forward * sp * dt);
                bool r = sp > 0.6f; if (r != running) { running = r; Play(r ? "Run" : "Idle", 0.18f); } anim.SetFloat("MoveSpeed", Mathf.Clamp(sp / 6.4f, 0.45f, 1.45f)); yield return null;
            }
            if (running) Play("Idle", 0.12f);
        }
        /// <summary>패턴 사이 대기 (이동은 가능)</summary>
        IEnumerator Rest(float s)
        {
            state = "대기"; bool running = false; for (float t = 0; t < s && !dead; t += Time.deltaTime)
            {
                Vector3 d = Flat(P.transform.position - transform.position); Turn(d, turnSpeed * 0.7f * Time.deltaTime); bool r = Gap() > attackGap * K * 1.2f && Vector3.Angle(transform.forward, d) < 45f; if (r) Move(transform.forward * chaseSpeed * 0.5f * Time.deltaTime);
                if (r != running) { running = r; Play(r ? "Run" : "Idle", 0.2f); } anim.SetFloat("MoveSpeed", 0.5f); yield return null;
            }
        }

        // ================================================================ 뿔찌르기
        IEnumerator HornStab()
        {
            state = "뿔찌르기"; Ev("horn:warn"); Play("HornStab", 0.08f); bool hit = false, go = false; float moved = 0f, t = 0f;
            while (t < 1.5f)
            {
                yield return null; float dt = Time.deltaTime; t += dt; if (t < 0.36f) Turn(Flat(P.transform.position - transform.position), 90f * dt);     // 숙이는 동안만 살짝 겨눔
                if (t >= 0.5f)
                {
                    if (!go) { go = true; Ev("horn:strike"); fx.Play(fx.sfxSwing, 0.9f, 0.85f); fx.Dust(fx.hooves[0].position, -transform.forward, 1f); fx.Dust(fx.hooves[1].position, -transform.forward, 1f); }
                    float want = hornLunge * K * Ease(Mathf.Clamp01((t - 0.5f) / 0.13f)); if (want > moved) { Move(transform.forward * (want - moved)); moved = want; }
                }
                pushOff = t > 0.46f && t < 0.8f;
                if (!hit && t >= 0.5f && t <= 0.8f && TouchSeg(fx.hornBase.position, fx.hornTip.position, 0.10f * S)) hit = Hit(hornDamage, transform.forward, 1.1f);
            }
            pushOff = false; Ev("horn:end");
        }

        // ================================================================ 앞발 휘두르기 (왼발)
        IEnumerator FrontSwipe()
        {
            state = "앞발 휘두르기"; Ev("swipe:snort"); fx.Snort(); Play("FrontSwipe", 0.08f); bool hit = false, sw = false; float t = 0f, stepped = 0f;
            while (t < 1.6f)
            {
                yield return null; float dt = Time.deltaTime; t += dt; if (t < 0.42f) Turn(Flat(P.transform.position - transform.position), 80f * dt);
                float st = swipeStep * K * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.5f) / 0.26f)); if (st > stepped) { Move(transform.forward * (st - stepped)); stepped = st; }
                if (!sw && t >= 0.62f) { sw = true; Ev("swipe:strike"); fx.Play(fx.sfxSwing, 0.9f, 1.05f); }
                if (!hit && t >= 0.62f && t <= 0.92f)
                {
                    // 왼발이 지나가는 각도를 따라가는 부채꼴 + 실제 발굽이 닿은 곳
                    Vector3 o = transform.TransformPoint(new Vector3(-0.135f * S, 0f, 0.43f * S)); Vector3 d = Flat(P.transform.position - o); float a = Vector3.SignedAngle(transform.forward, d, Vector3.up), swp = Mathf.Lerp(-105f, 45f, (t - 0.62f) / 0.26f);
                    bool inFan = d.magnitude <= swipeRadius * K + AliceR && a > -110f && a < 60f && a <= swp + 22f && a >= swp - 60f && Low();
                    if (inFan || TouchSeg(fx.hooves[2].position, fx.wheels[2].position, 0.12f * S)) hit = Hit(swipeDamage, (transform.right + transform.forward * 0.6f).normalized, 0.9f);
                }
                if (t >= 1.33f && t - dt < 1.33f) fx.Dust(fx.wheels[2].position, transform.forward, 0.6f);
            }
            Ev("swipe:end");
        }

        // ================================================================ 뒷발 휘두르기 (오른발, 시계 방향 한 바퀴)
        IEnumerator BackSpin()
        {
            state = "뒷발 휘두르기"; Ev("spin:warn"); Play("BackSpin", 0.08f); bool hit = false, scr = false, sw = false; float t = 0f, yaw0 = 0f, done = 0f, dustAcc = 0f;
            while (t < 2f)
            {
                yield return null; float dt = Time.deltaTime; t += dt; if (!scr && t >= 0.22f) { scr = true; fx.Scrape(1); }
                if (t >= 0.5f)
                {
                    if (!sw) { sw = true; Ev("spin:strike"); yaw0 = transform.eulerAngles.y; fx.Play(fx.sfxSwing, 1f, 0.72f); }
                    float k = Mathf.Clamp01((t - 0.5f) / 0.8f), y = 360f * SpinCurve(k); dustAcc += y - done; done = y; transform.rotation = Quaternion.Euler(0f, yaw0 + y, 0f);
                    while (dustAcc > 24f) { dustAcc -= 24f; for (int i = 0; i < 4; i++) if (i != 1) fx.Dust(fx.wheels[i].position, transform.right * (i < 2 ? -1f : 1f), 0.22f); }
                }
                pushOff = t > 0.6f && t < 1.3f;
                if (!hit && t >= 0.7f && t <= 1.3f) { Vector3 d = Flat(P.transform.position - transform.position); if ((d.magnitude <= spinRadius * K + AliceR && Low()) || TouchSeg(fx.hooves[1].position, fx.wheels[1].position, 0.13f * S)) hit = Hit(spinDamage, d.normalized, 1.6f); }
            }
            pushOff = false; Ev("spin:end");
        }
        static float SpinCurve(float k) { return k < 0.18f ? 0.09f * (k / 0.18f) * (k / 0.18f) : k > 0.86f ? 1f - 0.07f * Mathf.Pow((1f - k) / 0.14f, 2f) : Mathf.Lerp(0.09f, 0.93f, (k - 0.18f) / 0.68f); }

        // ================================================================ 특수 패턴: 돌진
        IEnumerator Special()
        {
            invincible = true; pushOff = true; state = "돌진 준비"; Ev("dash:begin"); fx.Play(fx.sfxNeigh, 0.9f, 1.1f);
            // 1) 바퀴로 트랙까지 미끄러져 나가 그대로 트랙에 올라탐
            float tr = arenaRadius - 5.5f; Vector3 p0 = transform.position, o = Flat(p0 - center); if (o.magnitude < 3f) o = transform.forward * 3f; float side = Vector3.Dot(Vector3.Cross(Vector3.up, o.normalized), transform.forward) >= 0f ? 1f : -1f;     // +1 = 시계 방향
            float a0 = Mathf.Atan2(o.x, o.z) + side * 0.75f; Vector3 p3 = OnTrack(a0, tr), tan = Tangent(a0, side); float dist = (p3 - p0).magnitude; Vector3 p1 = p0 + transform.forward * dist * 0.3f, p2 = p3 - tan * dist * 0.4f;
            Play("DashLoop", 0.18f); fx.Glide(true, false); float len = 0f; Vector3 q = p0; for (int i = 1; i <= 20; i++) { var n = Bez(p0, p1, p2, p3, i / 20f); len += (n - q).magnitude; q = n; }
            float v = 4f, s = 0f;
            while (s < len)
            {
                yield return null; v = Mathf.MoveTowards(v, 34f, 46f * Time.deltaTime); s += v * Time.deltaTime; float k = Mathf.Clamp01(s / len); Vector3 n = Bez(p0, p1, p2, p3, k), dir = Flat(Bez(p0, p1, p2, p3, Mathf.Min(1f, k + 0.03f)) - Bez(p0, p1, p2, p3, Mathf.Max(0f, k - 0.03f)));
                Place(n); if (dir.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
            }
            // 2) 3.5초 동안 트랙을 돌고 동서남북 중 한 곳에서 급정지
            state = "트랙 질주"; Ev("dash:track"); fx.Glide(true, true); fx.Play(fx.sfxDash, 0.8f, 0.8f); float brake = 0.34f, up = 0.45f, raw = 0f; const float st = 0.005f; for (float t = 0; t < trackTime; t += st) raw += TrackV(t, v, up, brake) * st / tr;
            int card = Random.Range(0, 4); float need = Mathf.Repeat((card * Mathf.PI * 0.5f - a0) * side, Mathf.PI * 2f), best = need; for (int n = 0; n < 6; n++) { float c = need + n * Mathf.PI * 2f; if (Mathf.Abs(c - raw) < Mathf.Abs(best - raw)) best = c; } if (best < 1f) best += Mathf.PI * 2f;
            float scale = best / raw, ang = 0f; bool skid = false; float el = 0f, whoosh = 0f;
            while (el < trackTime - 1e-4f)
            {
                yield return null; float dt = Mathf.Min(Time.deltaTime, trackTime - el); for (float h = 0; h < dt - 1e-5f;) { float d = Mathf.Min(st, dt - h); ang += TrackV(el + h, v, up, brake) * scale * d / tr; h += d; } el += dt;
                float a = a0 + side * Mathf.Min(ang, best); Place(OnTrack(a, tr)); transform.rotation = Quaternion.LookRotation(Tangent(a, side)); rollWant = skid ? 0f : -side * 17f * Mathf.Clamp01(el / 0.4f);
                if (el - whoosh > 1.1f && !skid) { whoosh = el; fx.Play(fx.sfxDash, 0.7f, Random.Range(0.85f, 1f)); }
                if (!skid && el > trackTime - brake) { skid = true; Play("Skid", 0.05f); fx.Play(fx.sfxSkid, 0.9f); fx.Shake(0.10f, 0.3f); }
                if (skid) for (int i = 0; i < 4; i++) fx.Sparks(i, 2, transform.forward);
            }
            Place(OnTrack(card * Mathf.PI * 0.5f, tr)); rollWant = 0f; fx.Glide(false, false); fx.Dust(transform.position, transform.forward, 2f); Ev("dash:stop:" + "북동남서"[card]);
            // 3) 순간 돌진 x3
            bool failed = false; yield return Aim(0.24f);
            for (int i = 0; i < dashCount && !dead; i++)
            {
                state = "돌진 " + (i + 1) + "/" + dashCount; Ev("dash:warn"); fx.Glint(); Play("DashReady", 0.04f); bool scr = false; dashAiming = true; dashLocked = false;
                for (float t = 0; t < dashWarn;) { yield return null; t += Time.deltaTime; if (!dashLocked) { Turn(Flat(P.transform.position - transform.position), 720f * Time.deltaTime); if (dashAimLock > 0f && t >= dashWarn - dashAimLock) { dashLocked = true; Vector3 at = Flat(P.transform.position - transform.position); if (at.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(at); Ev("dash:lock"); } } fx.burnout = Mathf.Clamp01(t / dashWarn); if (!scr && t >= 0.12f) { scr = true; fx.Scrape(1); } }
                fx.burnout = 0f; Vector3 dir = (dashLocked ? Flat(transform.forward) : Flat(P.transform.position - transform.position)).normalized; dashAiming = dashLocked = false; if (dir.sqrMagnitude < 0.5f) dir = transform.forward; transform.rotation = Quaternion.LookRotation(dir);     // 예고가 끝난 순간의 앨리스 위치로 고정
                Vector3 start = transform.position; float run = Mathf.Max(0f, ToWall(start, dir) - NoseLen * S), gone = 0f, el2 = 0f; bool hit = false; Ev("dash:go:" + run.ToString("0.0")); Play("DashLoop", 0.03f); fx.Glide(true, true); fx.Play(fx.sfxDash, 1f, Random.Range(0.97f, 1.08f)); fx.Dust(start - dir * 0.45f * S, -dir, 3f);
                while (gone < run)
                {
                    yield return null; el2 += Time.deltaTime; Vector3 from = transform.position; gone = Mathf.Min(run, gone + dashSpeed * Mathf.Clamp01(0.35f + el2 / 0.05f) * Time.deltaTime); Place(start + dir * gone);
                    if (!hit && Swept(from, transform.position, dir)) { float sd = Vector3.Dot(Flat(P.transform.position - transform.position), transform.right) >= 0f ? 1f : -1f; hit = Hit(dashDamage, (transform.right * sd + dir * 0.5f).normalized, 2.6f); if (hit) { failed = true; Ev("dash:hit"); fx.Shake(0.22f, 0.3f); } }
                }
                fx.Glide(false, false); Ev("dash:wall"); Play("WallHit", 0.02f); fx.WallImpact(transform.position + dir * NoseLen * S + Vector3.up * 0.75f * S, -dir);
                // 0.5초 반그로기: 튕겨 나온 뒤 다음 목표 쪽으로 몸을 돌림
                bool lastOne = i == dashCount - 1; float back = 0f; for (float t = 0; t < wallDaze;) { yield return null; t += Time.deltaTime; float b = 0.9f * Ease(Mathf.Clamp01((t - 0.04f) / 0.22f)); Move(-dir * (b - back)); back = b; if (!lastOne && t > wallDaze - 0.22f) Turn(Flat(P.transform.position - transform.position), 900f * Time.deltaTime); }
            }
            specialAt = Time.time + specialCooldown; invincible = false; pushOff = false; Ev(failed ? "dash:failed" : "dash:perfect");
            if (!failed) yield return Groggy(); else { Play("Idle", 0.3f); yield return Wait(0.3f); }
        }
        float TrackV(float t, float v0, float up, float brake) { if (t > trackTime - brake) { float k = (trackTime - t) / brake; return trackSpeed * k * k; } return Mathf.Lerp(v0, trackSpeed, Mathf.Clamp01(t / up)); }
        IEnumerator Aim(float s) { Play("DashLoop", 0.08f); for (float t = 0; t < s; t += Time.deltaTime) { Turn(Flat(P.transform.position - transform.position), 760f * Time.deltaTime); yield return null; } }

        IEnumerator Groggy()
        {
            state = "그로기"; groggy = true; Ev("groggy:begin"); damageMul = 2f; Play("GroggyIn", 0.1f); fx.Stars(true); onGroggy.Invoke(); specialAt = Mathf.Max(specialAt, Time.time + groggyTime + wakeSpinTime + specialCooldown);
            yield return Wait(groggyTime - wakeWarnTime); if (dead) yield break; if (wakeWarnTime > 0f) { wakeWarning = true; Ev("wake:warn"); yield return Wait(wakeWarnTime); if (dead) yield break; }
            groggy = false; damageMul = 1f; fx.Stars(false); state = "회전"; wakeSpinning = true; Ev("groggy:end"); Play("WakeSpin", 0.12f); fx.Play(fx.sfxSwing, 1f, 0.6f); fx.Play(fx.sfxNeigh, 0.8f, 1.15f); pushOff = true; bool hit = false; float y0 = transform.eulerAngles.y, acc = 0f, pr = 0f;
            for (float t = 0; t < wakeSpinTime;)
            {
                yield return null; t += Time.deltaTime; float k = Mathf.Clamp01(t / wakeSpinTime), y = 1080f * (k < 0.15f ? 0.05f * k * k / 0.0225f : k > 0.8f ? 1f - 0.12f * Mathf.Pow((1f - k) / 0.2f, 2f) : Mathf.Lerp(0.05f, 0.88f, (k - 0.15f) / 0.65f)); transform.rotation = Quaternion.Euler(0f, y0 + y, 0f); acc += y - pr; pr = y; while (acc > 45f) { acc -= 45f; fx.Ring(0.5f * S, 0.35f); }
                Vector3 d = Flat(P.transform.position - transform.position); if (!hit && t > 0.12f && d.magnitude < 0.82f * S + AliceR && Low()) hit = Hit(wakeDamage, d.normalized, wakeKnock + Mathf.Max(0f, 0.82f * S + AliceR - d.magnitude));
            }
            pushOff = false; wakeWarning = wakeSpinning = false; Play("Idle", 0.2f); Ev("wake:end");
        }

        // ================================================================ 판정
        bool Low() { return P.transform.position.y - floorY < 1.5f; }
        /// <summary>보스 몸통 겉에서 앨리스까지 남은 거리</summary>
        public float Gap() { return Mathf.Max(0f, BodyDist(P.transform.position) - AliceR); }
        float BodyDist(Vector3 p) { return DistXZ(p, transform.position - transform.forward * 0.40f * S, transform.position + transform.forward * 0.40f * S) - 0.20f * S; }
        static float DistXZ(Vector3 p, Vector3 a, Vector3 b) { p.y = a.y = b.y = 0f; Vector3 ab = b - a; float k = ab.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude); return (p - a - ab * k).magnitude; }
        bool Swept(Vector3 from, Vector3 to, Vector3 dir) { return P.transform.position.y - floorY < 1.6f && DistXZ(P.transform.position, from - dir * 0.3f * S, to + dir * 0.85f * S) < 0.24f * S + AliceR; }
        /// <summary>움직이는 부위(뿔·발굽)가 앨리스 몸(캡슐)에 닿았는지</summary>
        bool TouchSeg(Vector3 a, Vector3 b, float r) { Vector3 q = P.transform.position; for (int i = 0; i <= 6; i++) { Vector3 x = Vector3.Lerp(a, b, i / 6f); float y = Mathf.Clamp(x.y, q.y + 0.25f, q.y + 1.45f); if ((x - new Vector3(q.x, y, q.z)).magnitude < r + AliceR) return true; } return false; }
        /// <summary>맞았으면 true. 회피 무적이면 false</summary>
        bool Hit(int dmg, Vector3 dir, float knock)
        {
            Vector3 at = P.transform.position; knockDir = Flat(dir).normalized; knockDistance = knock; if (!P.TryHit(dmg)) return false; bool moved = (P.transform.position - at).sqrMagnitude > 4f;     // 맞고 되살아나 자리가 바뀐 경우에는 밀지 않음
            Ev("hit:" + state + ":" + dmg);
            if (!moved && applyHitKnock) StartCoroutine(Knock(dir, knock)); fx.Play(fx.sfxHit, 1f, 0.8f); fx.Shake(0.10f, 0.2f); return true;
        }
        IEnumerator Knock(Vector3 dir, float d) { dir.y = 0f; dir.Normalize(); float g = 0f; for (float t = 0; t < 0.22f; t += Time.deltaTime) { float w = d * Ease(Mathf.Clamp01((t + Time.deltaTime) / 0.22f)); P.Push(dir * (w - g)); g = w; yield return null; } }

        // ================================================================ 도구
        void Play(string s, float fade) { anim.CrossFadeInFixedTime(s, fade, 0, 0f); }
        void Ev(string s) { if (onEvent != null) onEvent(s); }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
        static float Ease(float k) { return 1f - (1f - k) * (1f - k); }
        IEnumerator Wait(float s) { for (float t = 0; t < s && !dead; t += Time.deltaTime) yield return null; }
        void Turn(Vector3 d, float deg) { if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), deg); }
        void Move(Vector3 d) { Place(transform.position + d); }
        void Place(Vector3 p) { Vector3 o = Flat(p - center); float max = arenaRadius - 0.5f * S; if (o.magnitude > max) o = o.normalized * max; transform.position = new Vector3(center.x + o.x, floorY, center.z + o.z); }
        Vector3 OnTrack(float a, float r) { return new Vector3(center.x + Mathf.Sin(a) * r, floorY, center.z + Mathf.Cos(a) * r); }
        static Vector3 Tangent(float a, float side) { return new Vector3(Mathf.Cos(a), 0f, -Mathf.Sin(a)) * side; }
        static Vector3 Bez(Vector3 a, Vector3 b, Vector3 c, Vector3 d, float t) { float u = 1f - t; return a * u * u * u + b * 3f * u * u * t + c * 3f * u * t * t + d * t * t * t; }
        float ToWall(Vector3 from, Vector3 dir) { Vector3 o = Flat(from - center); float b = Vector3.Dot(o, dir), c = o.sqrMagnitude - arenaRadius * arenaRadius, q = b * b - c; return q < 0f ? 0f : -b + Mathf.Sqrt(q); }

        // ================================================================ 매 프레임
        void Update()
        {
            if (P == null || !ready) return;
            if (!dead)
            {
                if (!said50 && hp <= maxHp / 2) { said50 = true; onLine.Invoke("이랴, 이랴! 기억나? 네가 제일 좋아하던 소리잖아!"); }
                if (!said20 && hp <= maxHp / 5) { said20 = true; onLine.Invoke("가지 마. 다락방은 너무 깜깜해…"); }
            }
            // 몸통에 겹치면 밀어냄
            if (!dead && !pushOff && P.transform.position.y - floorY < 0.8f * S)
            {
                float d = BodyDist(P.transform.position); if (d < AliceR) { Vector3 a = transform.position - transform.forward * 0.40f * S, b = transform.position + transform.forward * 0.40f * S, p = P.transform.position; float k = Mathf.Clamp01(Vector3.Dot(p - a, b - a) / (b - a).sqrMagnitude); Vector3 n = Flat(p - Vector3.Lerp(a, b, k)); P.Push((n.sqrMagnitude < 1e-4f ? transform.right : n.normalized) * Mathf.Min(AliceR - d, 6f * Time.deltaTime)); }
            }
        }
        void LateUpdate()
        {
            if (model == null) return; float dt = Time.deltaTime; roll = Mathf.Lerp(roll, rollWant, 1f - Mathf.Exp(-9f * dt)); flinch = Mathf.MoveTowards(flinch, 0f, dt * 5f); float f = Mathf.Sin(flinch * Mathf.PI) * (groggy ? 5f : 2.6f);
            model.localRotation = Quaternion.AngleAxis(f, flinchAxis) * Quaternion.Euler(0f, 0f, roll);
        }

        IEnumerator Die()
        {
            dead = true; ClearWarnings(); box.enabled = false; fx.StopAll(); invincible = groggy = false; pushOff = true; rollWant = 0f; state = "쓰러짐"; Ev("die"); onDefeated.Invoke(); if (!isActiveAndEnabled) yield break; Play("Collapse", 0.2f); fx.Play(fx.sfxNeigh, 0.9f, 0.75f);
            yield return new WaitForSeconds(2.25f); fx.Shake(0.2f, 0.4f); fx.Ring(0.5f * S, 1f); fx.Play(fx.sfxCrash, 0.7f, 0.8f); yield return new WaitForSeconds(1.8f);     // 쓰러진 뒤에도 크기는 그대로
            foreach (var g in deactivateOnDeath) if (g != null) g.SetActive(false); foreach (var g in activateOnDeath) if (g != null) g.SetActive(true);
            onCollapsed.Invoke();
        }
    }
}
