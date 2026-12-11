namespace AlicesLastHope.GameFlow
{
    /// <summary>
    /// 게임플레이 입력 제한이 풀린 직후 점프 키가 점프로 이어지지 않게 한다(DD-008 점프 버퍼 없음 유지).
    /// 해제 때 <see cref="Arm"/>하면, 점프 키가 눌려 있지 않고 이번 프레임에 눌리지도 않은 프레임을 한 번 본 뒤에야 풀린다.
    /// 그래서 해제 프레임의 입력, 같은 프레임에 눌렀다 뗀 입력, 누른 채 해제된 입력은 모두 무시되고, 뗀 뒤 새로 누른 입력만 점프가 된다.
    /// 프레임 번호를 비교하지 않으므로 해제가 입력 판독(PlayerInputReader) 앞뒤 어디에서 일어나도 결과가 같다.
    /// </summary>
    public struct JumpReleaseGuard
    {
        public bool Armed { get; private set; }

        public void Arm() => Armed = true;
        public void Clear() => Armed = false;

        /// <summary>이번 프레임 점프 입력을 걸러 낸다. pressed = 키가 눌려 있음, pressedThisFrame = 이번 프레임에 새로 눌림.</summary>
        public bool Filter(bool pressed, bool pressedThisFrame)
        {
            if (Armed)
            {
                if (pressed || pressedThisFrame) return false;
                Armed = false;
            }
            return pressedThisFrame;
        }
    }
}
