마력숲 맵 (MagicForest_Map)

[필요한 환경]
- Unity 6000.3 (만든 버전 6000.3.30f1), URP 17.3, Color Space = Linear
- 쓰고 있는 URP 에셋에서 켜야 하는 것
  · Depth Texture, Opaque Texture  → 꺼져 있으면 호수와 시냇물이 깨져 보임
  · LOD Cross Fade                 → 나무가 멀어질 때 자연스럽게 바뀜

[여는 법]
Assets > Import Package > Custom Package 로 가져온 뒤
Assets/Alice project/1. Scene/MagicForest_Map.unity 를 열기

[플레이어 연결]
- 시작 위치: PlayerSpawn 오브젝트 (바라보는 방향까지 맞춰져 있음)
- 플레이어에 태그 Player 를 붙일 것 (컷씬 트리거가 이 태그로 찾음)
- 게임 카메라에 태그 MainCamera 를 붙일 것 (안개·밝기가 이 카메라 위치를 따라 바뀜)

[컷씬 트리거]
MagicForest > Triggers > TRG_Cutscene_AfterLastBridge
- 마지막 통나무 다리를 건너면 한 번만 발동
- 인스펙터의 On Enter 에 컷씬 재생 함수를 연결하거나,
  코드에서 AliceLevel.AliceLevelEvents.OnTriggered 를 받아 처리

[주요 오브젝트]
- InvisibleWalls (투명벽): 길 양옆과 호수 앞을 막는 벽. 씬 화면에서만 하늘색으로 보임. 레이어 2(Ignore Raycast)
- ChasePath: 길을 따라 놓인 WP_000 ~ WP_090 지점. 어두워지는 효과가 이 지점으로 진행도를 계산하므로 지우지 말 것
- MagicForest 의 Magic Forest Atmosphere: 안개 (숲길 / 호수 쪽 따로)
- MagicForest 의 Magic Forest Mood: 뒤로 갈수록 어두워지는 정도와 구간
- MF_Terrain: 충돌은 이 오브젝트, 보이는 땅은 자식 Chunks

[참고]
- 물은 보이기만 하고 물리 효과는 없음
- 테스트용 플레이어와 유니콘은 들어 있지 않음
