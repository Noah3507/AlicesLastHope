using System;
using UnityEngine;

namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 사용자 설정(Step 18-2, DD-178): 전체 음량과 시점 감도. 타이틀과 게임 씬이 같은 값을 쓴다.
    /// 게임 진행(<see cref="GameSessionState"/>)과 따로 PlayerPrefs에 저장하므로 새 게임·재시작으로 바뀌지 않는다.
    /// 키는 제공된 정식 UI(<c>AliceSystemMenu</c>)와 같다. 읽을 수 없거나 범위를 벗어난 값은 기본값으로 본다.
    /// </summary>
    public static class GameSettings
    {
        public const string VolumeKey = "AliceUI.Volume";
        public const string LookKey = "AliceUI.Look";
        public const float Default = 1f;
        public const float MinVolume = 0f, MaxVolume = 1f;
        /// <summary>시점 감도는 기존 마우스 감도에 곱하는 값이다(1 = 승인된 조작감).</summary>
        public const float MinLook = 0.2f, MaxLook = 3f;
        public const float Step = 0.1f;

        /// <summary>값이 바뀌었을 때. 씬의 카메라가 새 감도를 받는다.</summary>
        public static event Action Changed;

        public static float Volume => Read(VolumeKey, MinVolume, MaxVolume);
        public static float Look => Read(LookKey, MinLook, MaxLook);

        static float Read(string key, float min, float max)
        {
            float v = PlayerPrefs.GetFloat(key, Default);
            return v >= min && v <= max ? v : Default; // NaN도 여기서 걸러진다
        }

        public static void StepVolume(int steps) => Write(VolumeKey, Volume, steps, MinVolume, MaxVolume);
        public static void StepLook(int steps) => Write(LookKey, Look, steps, MinLook, MaxLook);

        static void Write(string key, float current, int steps, float min, float max)
        {
            PlayerPrefs.SetFloat(key, Mathf.Clamp(Mathf.Round(current / Step + steps) * Step, min, max));
            PlayerPrefs.Save();
            ApplyVolume();
            Changed?.Invoke();
        }

        /// <summary>전체 음량을 실제 출력에 적용한다. 씬이 시작될 때와 값이 바뀔 때 부른다.</summary>
        public static void ApplyVolume() => AudioListener.volume = Volume;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Changed = null;
    }
}
