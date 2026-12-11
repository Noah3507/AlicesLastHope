using UnityEngine;

namespace AlicesLastHope.Tests.PlayMode
{
    /// <summary>이동(PlayerController -50) 뒤, 카메라 입력 소비(PlayerCameraController -40) 앞.</summary>
    [DefaultExecutionOrder(-45)]
    public sealed class FrameHookBeforeCamera : FrameHook { }
}
