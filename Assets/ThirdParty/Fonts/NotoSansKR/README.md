# Noto Sans KR (Regular, Bold) — 임시 UI 폰트

| 항목 | 내용 |
| --- | --- |
| 출처 | Noto CJK 공식 저장소 https://github.com/notofonts/noto-cjk (Google·Adobe 공동 제작) |
| 릴리스 | `Sans2.004` (2022-01-27 공개) |
| 내려받은 날 | 2026-12-12 |
| 원본 URL | https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/Sans/SubsetOTF/KR/NotoSansKR-Regular.otf<br>https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/Sans/SubsetOTF/KR/NotoSansKR-Bold.otf<br>https://raw.githubusercontent.com/notofonts/noto-cjk/Sans2.004/LICENSE (→ `OFL.txt`) |
| 라이선스 | SIL Open Font License 1.1, 동봉한 `OFL.txt` 참고(원본 `LICENSE` 파일과 같은 내용, 이름만 바꿈) |
| 사용 목적 | 대사·HUD 한국어 텍스트의 임시 폰트(DD-039). TextMeshPro 동적 SDF 폰트 에셋 `Assets/_Game/UI/Fonts/`의 원본 |
| 수정 여부 | 폰트 파일은 수정하지 않았고 이름도 원본 그대로다(OFL의 Reserved Font Name 조항 준수). |

## 파일과 SHA-256

| 파일 | 크기(바이트) | SHA-256 |
| --- | --- | --- |
| `NotoSansKR-Regular.otf` | 4,644,748 | `69975a0ac8472717870aefeab0a4d52739308d90856b9955313b2ad5e0148d68` |
| `NotoSansKR-Bold.otf` | 4,816,044 | `5a6ceb287ed2fc6cfc6213144ebea68cbd94b20fc9eb873d8486493bf02d9bda` |
| `OFL.txt` | 4,301 | `6a73f9541c2de74158c0e7cf6b0a58ef774f5a780bf191f2d7ec9cc53efe2bf2` |

두 OTF의 Git blob 해시는 GitHub API의 태그 기준 값과 같음을 확인했다(Regular `b8c11425a25c74dac1b51b28341ff1ef379f2ffa`, Bold `497914abec9fcf714fedebb7b893e63657d19124`).
`SubsetOTF/KR`는 Noto Sans CJK의 한국어용 부분 집합 OTF다(대사 원문 글리프 포함 여부는 EditMode 테스트로 확인). 일반 Git으로 관리한다(.otf는 LFS 규칙 대상이 아니다).

## 교체 후 제거 조건

최종 UI 폰트가 정해지면 `Assets/_Game/UI/Fonts/UiFontSet.asset`의 참조를 새 폰트 에셋으로 바꾸고, 이 폴더와 `NotoSansKR-* SDF.asset`을 `.meta`와 함께 삭제한다.
