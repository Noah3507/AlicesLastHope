using UnityEngine;

namespace AlicesLastHope.Combat
{
    /// <summary>
    /// 화면 일렁임과 줌인의 지금 상태. 게임 쪽이 값을 쓰고, 그리는 쪽(AlicesLastHope.ScreenEffects)이 읽는다.
    /// <see cref="Amount"/>가 0이면 아무것도 그리지 않으므로 화면은 원래 그대로다. 카메라 위치와 시야각은 바꾸지 않는다.
    /// </summary>
    public static class SlowLens
    {
        /// <summary>0이면 꺼짐, 1이면 후보에 정한 세기 그대로.</summary>
        public static float Amount { get; private set; }
        public static ParryLensPreset Preset { get; private set; }
        public static Shader Shader { get; private set; }
        /// <summary>일렁임과 줌인의 중심(화면 비율 0~1, 왼쪽 아래가 0).</summary>
        public static Vector2 Focus { get; private set; }
        /// <summary>시작 뒤 지난 실제 시간 s.</summary>
        public static float Seconds { get; private set; }

        public static void Show(in ParryLensPreset preset, Shader shader, Vector2 focus, float seconds, float amount)
        {
            Preset = preset;
            Shader = shader;
            Focus = new Vector2(Mathf.Clamp01(focus.x), Mathf.Clamp01(focus.y));
            Seconds = seconds;
            Amount = shader != null ? Mathf.Clamp01(amount) : 0f;
        }

        public static void Clear() => Amount = 0f;

        /// <summary>
        /// 다음 프레임의 진행도(0~1). 슬로우모션이 끝나는 순간 0이 되도록 미리 줄이기 시작한다.
        /// 슬로우모션이 중간에 끊겨도 easeOut 안에 0으로 돌아온다.
        /// </summary>
        public static float Step(float level, bool slowing, float remaining, float easeIn, float easeOut, float dt)
        {
            bool rise = slowing && remaining > easeOut;
            float time = rise ? easeIn : easeOut;
            return time > 0f ? Mathf.MoveTowards(level, rise ? 1f : 0f, dt / time) : rise ? 1f : 0f;
        }
    }
}
