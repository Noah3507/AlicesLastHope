using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 앱 실행 중에만 유지되는 세션 상태(T-12, Q-047). 저장 파일에 기록하지 않는다.
    /// - 앱 실행·Editor Play 시작: 초기화(도메인 리로드 설정과 무관하게 SubsystemRegistration에서).
    /// - 스테이지 재시작·씬 전환: 유지.
    /// - 이후 타이틀 메뉴의 "새 게임"은 <see cref="StartNewGame"/>을 호출한다(메뉴는 아직 없음).
    /// </summary>
    public static class GameSessionState
    {
        /// <summary>이번 실행에서 오프닝을 끝까지 봤는지. 오프닝 단계(3단계)에서 <see cref="MarkOpeningSeen"/>로 켠다.</summary>
        public static bool OpeningSeen { get; private set; }

        /// <summary>
        /// 이번 실행에서 거인의 방 도착 연출(GR-01~03)을 끝까지 봤는지(7단계). 같은 거인의 방 스테이지를 다시 시작하면 도착 연출을 생략한다.
        /// 다음 스테이지 재진입·저장 정책은 미결(7단계 문서)이며 여기서는 세션 범위만 다룬다.
        /// </summary>
        public static bool GiantRoomArrivalSeen { get; private set; }

        /// <summary>현재 세션 번호. 새 게임마다 1씩 오른다(진단용).</summary>
        public static int SessionSerial { get; private set; }

        public static void MarkOpeningSeen() => OpeningSeen = true;
        public static void MarkGiantRoomArrivalSeen() => GiantRoomArrivalSeen = true;

        /// <summary>앱을 끄지 않고 새 게임을 시작할 때 세션 상태를 처음으로 돌린다.</summary>
        public static void StartNewGame()
        {
            OpeningSeen = false;
            GiantRoomArrivalSeen = false;
            SessionSerial++;
        }

        /// <summary>테스트 전용: 실행 직후 상태로 되돌린다(정적 상태가 테스트 순서에 영향을 주지 않게 TearDown에서 쓴다).</summary>
        internal static void ResetForTests() => ResetOnLaunch();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnLaunch()
        {
            OpeningSeen = false;
            GiantRoomArrivalSeen = false;
            SessionSerial = 0;
        }
    }
}
