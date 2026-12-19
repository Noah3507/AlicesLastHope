using AliceGiantRoom;
using UnityEngine;

namespace AlicesLastHope.GiantRoom
{
    /// <summary>거인의 방 화면 상태(7단계). 진행 상태에서 계산해 <see cref="GiantRoomView.Apply"/>에 넘긴다.</summary>
    public readonly struct GiantRoomViewState
    {
        /// <summary>침수 뒤인지(맵 FloodedState·대문 열림·햇빛).</summary>
        public readonly bool Flooded;
        /// <summary>접이식 자 다리를 설치했는지(원형 탁자 다리·투명벽 전환).</summary>
        public readonly bool BridgePlaced;
        /// <summary>초기 문 경로 투명벽(InvisibleWalls_DoorPath)을 열었는지(두 문 조사 완료).</summary>
        public readonly bool DoorPathOpen;
        /// <summary>책상 위 접이식 자를 챙겼는지(7-2, 자 숨김).</summary>
        public readonly bool RulerTaken;
        /// <summary>쿠키를 먹었는지(7-2, 쿠키 하나 숨김).</summary>
        public readonly bool CookieEaten;
        /// <summary>침수 후 티스푼을 챙겼는지(7-2, 떠 있는 티스푼 숨김).</summary>
        public readonly bool TeaspoonTaken;

        public GiantRoomViewState(bool flooded, bool bridgePlaced, bool doorPathOpen)
            : this(flooded, bridgePlaced, doorPathOpen, false, false, false) { }

        public GiantRoomViewState(bool flooded, bool bridgePlaced, bool doorPathOpen, bool rulerTaken, bool cookieEaten, bool teaspoonTaken)
        {
            Flooded = flooded;
            BridgePlaced = bridgePlaced;
            DoorPathOpen = doorPathOpen;
            RulerTaken = rulerTaken;
            CookieEaten = cookieEaten;
            TeaspoonTaken = teaspoonTaken;
        }

        /// <summary>문 경로 벽 상태만 바꾼 사본(개발 도구).</summary>
        public GiantRoomViewState WithDoorPathOpen(bool open) => new(Flooded, BridgePlaced, open, RulerTaken, CookieEaten, TeaspoonTaken);

        /// <summary>게임 시작 상태: 침수 전, 다리 없음, 초기 경로 벽 켬(사용자 결정 2026-12-19).</summary>
        public static GiantRoomViewState Initial => new(false, false, false);

        public override string ToString() =>
            $"flooded={Flooded} bridge={BridgePlaced} doorPathOpen={DoorPathOpen} ruler={RulerTaken} cookie={CookieEaten} teaspoon={TeaspoonTaken}";
    }

    /// <summary>
    /// 거인의 방 맵 표시 어댑터(7단계, 단방향). 진행 상태 → 맵 오브젝트 상태만 적용하고 맵 상태를 읽어 진행을 판단하지 않는다.
    /// 맵 쪽 <see cref="GiantRoomState"/>(아트 스크립트, 수정하지 않음)의 SetState로 침수·다리를 적용하고, 그 스크립트가 다루지 않는
    /// 초기 문 경로 투명벽은 여기서 직접 켜고 끈다. 같은 상태로 여러 번 불러도 결과가 같다(멱등).
    /// 맵 씬에 저장된 상태(침수 후·다리 설치)와 무관하게 Awake에서 게임 시작 상태를 적용한다. 실행 순서는 맵 스크립트(기본 0)보다 늦다:
    /// GiantRoomState.OnEnable이 저장값을 다시 적용한 뒤에 덮어쓰도록.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class GiantRoomView : MonoBehaviour
    {
        [Tooltip("맵의 상태 전환 컴포넌트(GiantRoom 루트).")]
        [SerializeField] GiantRoomState state;
        [Tooltip("초기 문 경로 투명벽 그룹(GiantRoom/DryState/InvisibleWalls_DoorPath). 맵 상태 스크립트가 다루지 않는다.")]
        [SerializeField] GameObject doorPathWalls;
        [Tooltip("책상 위 접이식 자(Bridge_BeforePlacement/ENV_Ruler_01). 획득하면 숨긴다(7-2).")]
        [SerializeField] GameObject fieldRuler;
        [Tooltip("먹는 쿠키(DryState/EatMe_ChocoCookie_01).")]
        [SerializeField] GameObject cookie;
        [Tooltip("획득하는 티스푼(FloodedState/ENV_Teaspoon_02_Red_Flooded).")]
        [SerializeField] GameObject floodedTeaspoon;

        public GiantRoomState MapState => state;
        public GameObject DoorPathWalls => doorPathWalls;
        public GameObject FieldRuler => fieldRuler;
        public GameObject Cookie => cookie;
        public GameObject FloodedTeaspoon => floodedTeaspoon;
        /// <summary>마지막으로 적용한 상태.</summary>
        public GiantRoomViewState Current { get; private set; } = GiantRoomViewState.Initial;
        public int ApplyCount { get; private set; }

        internal void Configure(GiantRoomState mapState, GameObject walls)
        {
            state = mapState;
            doorPathWalls = walls;
        }

        internal void ConfigureItems(GameObject ruler, GameObject eatenCookie, GameObject teaspoon)
        {
            fieldRuler = ruler;
            cookie = eatenCookie;
            floodedTeaspoon = teaspoon;
        }

        void Awake() => Apply(GiantRoomViewState.Initial);

        /// <summary>상태를 맵에 적용한다. 같은 값이어도 다시 적용한다(다른 코드가 바꾼 표시를 되돌리는 멱등 복구에도 쓴다).</summary>
        public void Apply(GiantRoomViewState view)
        {
            Current = view;
            ApplyCount++;
            if (state != null) state.SetState(view.Flooded, view.BridgePlaced);
            else Debug.LogWarning("[GiantRoomView] No GiantRoomState assigned; flood/bridge state not applied.", this);
            // 침수 뒤에는 DryState 전체가 꺼지므로 벽도 함께 사라진다. 침수 전에는 두 문 조사 여부만 본다.
            if (doorPathWalls != null) doorPathWalls.SetActive(!view.DoorPathOpen);
            // 획득·먹기로 사라지는 물체(부모 상태 그룹이 꺼져 있어도 자기 활성 값만 정한다).
            if (fieldRuler != null) fieldRuler.SetActive(!view.RulerTaken);
            if (cookie != null) cookie.SetActive(!view.CookieEaten);
            if (floodedTeaspoon != null) floodedTeaspoon.SetActive(!view.TeaspoonTaken);
        }
    }
}
