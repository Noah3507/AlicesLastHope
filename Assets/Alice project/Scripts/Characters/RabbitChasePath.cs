using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 초원 스테이지 흰토끼 추격 경로.
/// 좌표는 전부 월드 좌표(미터). 이 오브젝트의 위치/회전은 쓰지 않는다.
/// 토끼는 물리 없이 Transform으로만 움직인다 (투명벽/콜라이더 무시).
///
/// 한 홉 = 웅크림(groundTime, 제자리) + 체공(airTime, 이동)
/// 체공 중 위치: Lerp(from, to, u) + up * 4 * jumpHeight * u * (1 - u)   (u = 0~1)
/// </summary>
public class RabbitChasePath : MonoBehaviour
{
    [Serializable]
    public class Hop
    {
        [Tooltip("착지 지점 (월드 좌표, 발바닥)")] public Vector3 to;
        [Tooltip("코드로 더하는 포물선 높이(m). 클립 자체의 발 높이 0.21m가 여기에 더해진다")] public float jumpHeight = 0.55f;
        public float groundTime = 0.1875f;
        public float airTime = 0.3125f;
        public float Duration { get { return groundTime + airTime; } }
    }

    [Serializable]
    public class Leg
    {
        public string name;
        public Vector3 start;
        [Tooltip("대기 중 플레이어가 이 거리(수평, m) 안에 들어오면 출발. 0이면 바로 출발")] public float triggerDistance;
        public List<Hop> hops = new List<Hop>();
    }

    public Transform rabbit;
    [Tooltip("비우면 Player 태그로 찾는다")] public Transform player;
    [Tooltip("켜면 씬 시작과 동시에 출발. 컷씬에서 시작할 땐 끄고 Begin() 호출")] public bool playOnStart = true;
    public string hopState = "RBT_Hop_F";
    [Tooltip("대기 중 재생할 상태. Animator에 없으면 홉 첫 프레임으로 서 있는다")] public string waitState = "RBT_LookWatch";
    [Tooltip("클립에서 발이 떨어지는 지점 (0.25초 / 0.667초)")] public float takeoffNormalized = 0.375f;
    public List<Leg> legs = new List<Leg>();

    public event Action<int> LegStarted;
    public event Action<int> LegFinished;
    /// <summary>토끼굴로 사라진 순간</summary>
    public event Action Finished;

    public int CurrentLeg { get; private set; }
    public bool IsWaiting { get; private set; }
    public bool IsDone { get; private set; }

    Animator anim;
    int hopIndex;
    float time;
    bool running;
    Quaternion hopStartRotation;

    void Start()
    {
        if (player == null)
        {
            var p = GameObject.FindGameObjectWithTag("Player");
            if (p != null) player = p.transform;
        }
        anim = rabbit.GetComponentInChildren<Animator>();
        if (anim != null) anim.applyRootMotion = false;
        rabbit.position = legs[0].start;
        EnterWait(0);
        if (playOnStart) Begin();
    }

    /// <summary>첫 구간 출발. 컷씬/타임라인에서 호출.</summary>
    public void Begin()
    {
        if (!running && !IsDone && CurrentLeg == 0) StartLeg();
    }

    void EnterWait(int leg)
    {
        CurrentLeg = leg;
        running = false;
        IsWaiting = true;
        if (anim == null) return;
        int wait = Animator.StringToHash(waitState);
        if (anim.HasState(0, wait)) { anim.speed = 1f; anim.Play(wait, 0, 0f); }
        else { anim.speed = 0f; anim.Play(hopState, 0, 0f); }
    }

    void StartLeg()
    {
        IsWaiting = false;
        running = true;
        hopIndex = 0;
        time = 0f;
        hopStartRotation = rabbit.rotation;
        if (anim != null) anim.speed = 0f;
        if (LegStarted != null) LegStarted(CurrentLeg);
    }

    void Update()
    {
        if (IsDone) return;
        var leg = legs[CurrentLeg];

        if (!running)
        {
            // triggerDistance 0 = 플레이어를 기다리지 않고 바로 다음 구간 출발
            if (CurrentLeg > 0 && leg.triggerDistance <= 0f) { StartLeg(); return; }
            if (player == null) return;
            Vector3 d = player.position - rabbit.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
                rabbit.rotation = Quaternion.RotateTowards(rabbit.rotation, Quaternion.LookRotation(d), 540f * Time.deltaTime);
            if (CurrentLeg > 0 && d.magnitude <= leg.triggerDistance) StartLeg();
            return;
        }

        time += Time.deltaTime;
        while (time >= leg.hops[hopIndex].Duration)
        {
            time -= leg.hops[hopIndex].Duration;
            rabbit.position = leg.hops[hopIndex].to;
            hopStartRotation = rabbit.rotation;
            hopIndex++;
            if (hopIndex < leg.hops.Count) continue;

            if (LegFinished != null) LegFinished(CurrentLeg);
            if (CurrentLeg + 1 < legs.Count) { EnterWait(CurrentLeg + 1); return; }
            IsDone = true;
            running = false;
            rabbit.gameObject.SetActive(false);
            if (Finished != null) Finished();
            return;
        }

        var hop = leg.hops[hopIndex];
        Vector3 from = hopIndex == 0 ? leg.start : leg.hops[hopIndex - 1].to;
        Vector3 dir = hop.to - from;
        dir.y = 0f;
        Quaternion look = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir) : rabbit.rotation;

        float normalized;
        if (time < hop.groundTime)
        {
            float k = time / hop.groundTime;
            rabbit.position = from;
            rabbit.rotation = Quaternion.Slerp(hopStartRotation, look, k);
            normalized = k * takeoffNormalized;
        }
        else
        {
            float u = (time - hop.groundTime) / hop.airTime;
            rabbit.position = Evaluate(from, hop, u);
            rabbit.rotation = look;
            normalized = Mathf.Lerp(takeoffNormalized, 0.999f, u);
        }
        if (anim != null) anim.Play(hopState, 0, normalized);
    }

    public static Vector3 Evaluate(Vector3 from, Hop hop, float u)
    {
        return Vector3.Lerp(from, hop.to, u) + Vector3.up * (4f * hop.jumpHeight * u * (1f - u));
    }

    void OnDrawGizmos()
    {
        Color[] colors = { new Color(1f, 0.35f, 0.2f), new Color(0.2f, 0.6f, 1f), new Color(1f, 0.2f, 0.9f) };
        for (int i = 0; i < legs.Count; i++)
        {
            Gizmos.color = colors[i % colors.Length];
            Vector3 from = legs[i].start;
            Gizmos.DrawWireSphere(from, 0.5f);
            foreach (var hop in legs[i].hops)
            {
                Vector3 prev = from;
                for (int k = 1; k <= 12; k++)
                {
                    Vector3 p = Evaluate(from, hop, k / 12f);
                    Gizmos.DrawLine(prev, p);
                    prev = p;
                }
                Gizmos.DrawSphere(hop.to, 0.12f);
                from = hop.to;
            }
            if (legs[i].triggerDistance <= 0f) continue;
            Vector3 c = legs[i].start + Vector3.up * 0.3f;
            for (int k = 0; k < 48; k++)
            {
                float a = k / 48f * Mathf.PI * 2f, b = (k + 1) / 48f * Mathf.PI * 2f;
                Gizmos.DrawLine(c + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * legs[i].triggerDistance,
                                c + new Vector3(Mathf.Cos(b), 0, Mathf.Sin(b)) * legs[i].triggerDistance);
            }
        }
    }
}
