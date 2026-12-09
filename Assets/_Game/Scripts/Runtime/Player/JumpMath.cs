namespace AlicesLastHope.Player
{
    /// <summary>점프 높이 h와 체공 시간 T로부터 중력과 초기 상승 속도를 구한다.</summary>
    public static class JumpMath
    {
        /// <summary>g = 8h / T²</summary>
        public static float Gravity(float height, float airTime) => 8f * height / (airTime * airTime);

        /// <summary>v0 = 4h / T</summary>
        public static float LaunchVelocity(float height, float airTime) => 4f * height / airTime;
    }
}
