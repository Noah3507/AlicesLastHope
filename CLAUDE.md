# AlicesLastHope Claude Code 지침

공통 개발 규칙의 원본은 `AGENTS.md`다. 아래 import로 그 규칙을 그대로 적용하며, AGENTS.md의 "Codex 작업" 규칙은 Claude Code 작업에도 동일하게 적용한다. 공통 규칙은 이 파일에 복사하지 말고 AGENTS.md에서 관리한다.

@AGENTS.md

## Claude Code 전용 지침

이 절은 AGENTS.md에 없는 Claude Code 사용 방식만 다룬다.

### 기획 문서

- 최신 기획서도 승인되지 않은 내용을 포함할 수 있다. 구현 근거는 `Docs/DESIGN_DECISIONS.md`의 승인된 결정이며, 초안 내용은 승인 전까지 미확정으로 취급한다.
- 임시 가정은 `Docs/OPEN_QUESTIONS.md`에 질문 ID와 함께 기록하고, 코드와 데이터에서도 확정 기획과 구분되도록 표시한다.
- 기획 담당자에게 전달하는 질문은 한국어로 작성하고 우선순위, 선택지, 추천안과 이유, 구현 영향을 포함한다.

### 구현 방향

- 이동·전투 로직과 시각 모델·애니메이션을 분리해 에셋을 교체해도 로직이 바뀌지 않도록 한다.
- Varco 등으로 제작할 캐릭터·애니메이션·환경 에셋의 형식과 리깅 방식은 실제 에셋이 확인되기 전까지 확정하지 않는다(`Docs/OPEN_QUESTIONS.md`의 Q-003).
- 테스트 가능성을 고려하되, 현재 필요하지 않은 추상화와 과도한 아키텍처는 만들지 않는다.

### Unity MCP

- 프로젝트 공유 MCP 설정은 `.mcp.json`, 공유 권한 설정은 `.claude/settings.json`에 있다. 개인 설정은 git에 추적되지 않는 `.claude/settings.local.json`에 둔다.
- 서버는 `unity mcp --project-path .`이며 Codex(`.codex/config.toml`)와 같은 22개 도구만 노출한다. 상대 경로를 쓰므로 Claude Code는 저장소 루트에서 실행한다.
- 조회 도구는 자동 허용하고, 씬·GameObject·프리팹을 바꾸는 도구는 매번 확인을 받는다.
- 기존 게임 씬과 에셋을 MCP로 수정하기 전에 AGENTS.md의 씬·프리팹 담당 규칙을 따른다. 도구 동작 확인은 임시 폴더에서 하고 끝나면 직접 만든 파일만 정리한다.

### 다른 AI 도구와의 인계

Codex와 Claude Code는 같은 저장소를 쓰지만 대화 기록은 공유되지 않는다. 인계 규칙은 [팀 협업 가이드](Docs/TEAM_COLLABORATION.md#ai-개발-도구-인계)를 따른다.
