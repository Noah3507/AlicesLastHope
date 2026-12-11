using System.Runtime.CompilerServices;

// 테스트 전용 internal 주입 지점(예: DialogueRunner 시작 예외 재현)을 테스트 어셈블리에만 공개한다. 공개 런타임 API는 늘리지 않는다.
[assembly: InternalsVisibleTo("AlicesLastHope.Tests.PlayMode")]
[assembly: InternalsVisibleTo("AlicesLastHope.Tests.EditMode")]
