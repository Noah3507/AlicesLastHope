using UnityEngine;

namespace AlicesLastHope.UI
{
    /// <summary>
    /// 잡몹 체력바의 크기, 색, 시간 [초안]. 크기는 1080p 화면 기준 px이며 화면 높이에 비례해 커진다.
    /// 화면 표시만 정한다. 실제 HP와 판정은 <see cref="AlicesLastHope.Combat.EnemyHealth"/>가 맡는다.
    /// </summary>
    [CreateAssetMenu(menuName = "AlicesLastHope/UI/Enemy Hp Bar Style", fileName = "EnemyHpBarStyle")]
    public sealed class EnemyHpBarStyle : ScriptableObject
    {
        [Header("막대 크기 (1080p px)")]
        [Tooltip("색 막대의 길이. 테두리는 이 바깥에 더해진다.")]
        [Min(10f)] public float fillWidth = 210f;
        [Min(1f)] public float fillHeight = 8f;
        [Tooltip("바깥 금색 줄의 굵기.")]
        [Min(0f)] public float borderWidth = 1f;
        [Tooltip("금색 줄과 색 막대 사이의 어두운 틈.")]
        [Min(0f)] public float gap = 2f;

        [Header("색 (앨리스 체력바와 같음)")]
        public Color healthColor = new(0.639f, 0.125f, 0.125f, 1f);
        [Tooltip("방금 잃은 체력.")]
        public Color trailColor = new(0.847f, 0.718f, 0.416f, 1f);
        [Tooltip("빈 부분과 틈.")]
        public Color backColor = new(0.102f, 0.071f, 0.071f, 1f);
        public Color borderColor = new(0.52f, 0.435f, 0.29f, 1f);

        [Header("피해 숫자 (1080p px)")]
        [Tooltip("숫자 0~9를 같은 폭으로 이어 붙인 그림.")]
        public Texture2D digitsTexture;
        public Color digitColor = new(1f, 0.957f, 0.851f, 1f);
        [Tooltip("숫자 한 칸 그림의 높이.")]
        [Min(1f)] public float digitHeight = 36f;
        [Tooltip("숫자 사이 간격(한 글자마다 오른쪽으로 가는 거리).")]
        [Min(1f)] public float digitAdvance = 14f;
        [Tooltip("막대의 왼쪽 위에서 첫 숫자 칸의 왼쪽 위까지. 숫자 칸에는 그림자용 빈 둘레가 있다.")]
        public Vector2 digitOffset = new(-1f, 10f);

        [Header("시간 (초)")]
        [Tooltip("맞은 뒤 금색 부분이 줄기 시작할 때까지. 줄기 전에 또 맞아도 처음 맞은 때부터 센다.")]
        [Min(0f)] public float trailHold = 0.7f;
        [Tooltip("금색 부분이 1초에 줄어드는 양(1 = 막대 전체).")]
        [Min(0.01f)] public float trailSpeed = 0.87f;
        [Tooltip("살아 있는 적: 마지막으로 맞은 뒤 막대가 남는 시간.")]
        [Min(0f)] public float visibleTime = 5f;
        [Tooltip("쓰러진 적: 마지막으로 맞은 뒤 막대가 남는 시간.")]
        [Min(0f)] public float deadVisibleTime = 1.5f;
        [Tooltip("마지막으로 맞은 뒤 피해 숫자가 남는 시간. 사라지면 다음 숫자는 0부터 더한다.")]
        [Min(0f)] public float numberTime = 2f;

        [Header("위치")]
        [Tooltip("몸 또는 머리 장식의 꼭대기에서 막대까지의 높이(m).")]
        public float headGap = 0.22f;
    }
}
