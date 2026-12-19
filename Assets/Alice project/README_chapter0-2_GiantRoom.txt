거인방 (chapter 0-2_1_GiantRoomBF) 아트 이식 메모 — 개발 담당용
=====================================================================

씬: Assets/Alice project/1. Scene/chapter 0-2_1_GiantRoomBF.unity
에셋: Assets/Alice project/3. Objects/GiantRoom/
  - GiantRoom.fbx                 방 + 바깥 초원/숲 전체 (블렌더 거인방.blend 에서 그대로)
  - GiantRoom_TreeLOD0.fbx        숲 나무 가까이용 원본 해상도 (LODGroup LOD0)
  - Materials/, Textures/ (GR_*)  재질 138개, 텍스처
  - Meshes_Fix/                   벽 아래 나무판넬(웨인스코팅) 분리 메쉬
  - giantroom_manifest.json       재질/조명/카메라/마커 정보 (임포터가 읽음)
  - giantroom_bounds.json         블렌더 오브젝트 위치 검증용
  - GR_LightingSettings.lighting  라이트 프로브 굽기 설정
  - GR_VolumeProfile.asset        톤매핑(Neutral) + 채도 -10
  - GiantRoomTerrain.shader       초원 지형 셰이더(잔디/흙 타일 섞기)
에디터 스크립트: Assets/Alice project/Editor/GiantRoom*.cs
  Assets/Settings 는 건드리지 않았습니다.


1. 좌표
-------
- 루트 GiantRoom 은 X축 -90° 로 세워져 있습니다(FBX가 Z-위로 들어와서 루트에서 한 번만 세움).
  자식들은 건드리지 말고 루트째로 옮겨 주세요.
- 블렌더 → 유니티 월드 좌표 = (-x, z, -y). 바닥 높이 = -14.


2. 상태 그룹 (침수 전 / 침수 후 / 자 다리)
-----------------------------------------
GiantRoom 아래:
  CommonEnvironment          항상 켜짐 (벽, 바닥, 가구, 문, 코트, 바깥 지형/숲)
  DryState                   침수 전에만 켜짐
  FloodedState               침수 후에만 켜짐
  BridgeState
    Bridge_BeforePlacement   침수 전 + 자 설치 전에만 켜짐 (책상 위 접힌 자)
    Bridge_AfterPlacement    침수 후이거나 자를 설치했으면 켜짐 (펼쳐진 자 다리)

규칙 (GiantRoomImporter.ApplyState 와 같음):
  DryState.active               = !flooded
  FloodedState.active           = flooded
  Bridge_BeforePlacement.active = !flooded && !bridgePlaced
  Bridge_AfterPlacement.active  = flooded || bridgePlaced

에디터 미리보기 메뉴: Alice > Giant Room > Preview: Dry / Dry + Bridge / Flooded
씬 저장 상태: 침수 전 + 자 설치 전 (기본값).

문(대문/방문)과 코트는 CommonEnvironment 에 있어서 침수 전/후 둘 다 같은 모습입니다.
(침수 후 대문 짝은 Door_Main_Leaf_Flooded 로 FloodedState 쪽에 따로 있습니다.)


3. 레벨 마커 (유니티 월드 좌표, m)
---------------------------------
- Dialogue_DeskArrival       (6.60, -6.40, 5.20) / 트리거 상자 15.0 x 2.0 x 7.2 m
- Dialogue_TableArrival      (-44.60, -8.90, 43.60) / 트리거 상자 2.8 x 2.0 x 2.8 m
- Event_BridgeCrossed        (-41.60, -7.00, 41.20) / 트리거 상자 2.0 x 1.2 x 2.0 m
- Interact_BridgePlacement   (-44.00, -8.55, 43.00)
- Interact_Cookie            (-39.12, -7.41, 39.47)
- Interact_Door_Large        (-16.60, -14.00, 4.00)
- Interact_Door_Small        (-22.55, -14.00, 3.00)
- Interact_Potion            (-38.75, -7.41, 39.89)
- Interact_Ruler             (11.26, -6.98, 6.89)
- Interact_Teacup            (-41.92, -7.90, 33.36)
- Interact_Teaspoon          (-41.81, -7.90, 35.40)
- PlayerSpawn                (-17.00, -14.00, 38.60)   ← 쿠션 앞 스폰
- StageExit                  (-16.60, -7.90, 0.60)
트리거 상자는 BoxCollider(isTrigger) 이고 레이어는 Default 입니다(Ignore Raycast 아님).


4. 폴리곤 / 경량화
------------------
- 15만 삼각형이 넘던 14개 오브젝트는 10만으로 줄였습니다(지형 제외).
- GiantRoom.fbx 는 유니티 6 "Generate Mesh LODs" 를 켜 두었습니다.
  화면에서 작게 보이면 자동으로 성긴 단계를 씁니다. 가까이서는 원본 그대로입니다.
- 면 방향이 뒤집혀 있던 메쉬(쿠션, 벽난로 굴뚝, 책, 천 더미, 찻숟가락 등)는 뒤집은 면을 하나 더 붙인 메쉬(Meshes_Fix/*_2s)로 교체.
  블렌더는 뒷면도 그려서 멀쩡했지만 유니티에선 구멍처럼 보였음. 재질은 일반 URP Lit 그대로. 대상 목록: giantroom_doublesided.json
- 숲 나무 363그루: LODGroup (LOD0 원본 1.5만 삼각형 / LOD1 저폴리 약 2.9천).
- 30k 규칙을 넘는 소품(쿠션 더미, 책 더미, 쿠키 등)이 아직 있습니다. 본편 최적화 때 교체 대상입니다.


5. 충돌체
---------
- FBX 임포트에서 Generate Colliders 를 켜서 모든 메쉬에 MeshCollider 가 붙어 있습니다(맵 테스트용).
  작은 소품(책, 찻잔, 쿠키 등)은 본편에서 단순 콜라이더로 바꾸거나 빼는 걸 권장합니다.
- 벽은 판넬 분리 메쉬(Meshes_Fix)로 콜라이더도 같이 바뀌어 있습니다.
- 계단/턱: 걸어 올라가야 하는 턱은 0.3m 이하, 떨어지는 단차는 0.5m 이상 기준으로 테스트해 주세요.


6. killHeight
-------------
거인방 전용 값이 필요합니다. 맵 테스트 캐릭터는 "바깥 지형 최저점 - 10m" 로 잡혀 있습니다.
(MapTest > Alice_MapTest > AliceMapTestController.killHeight 에서 확인)


7. 조명 / 하늘
--------------
- 하늘: Skybox/Panoramic (GR_sky_forest, 원본 1376x768, 회전 90°, 노출 0.9).
- 블렌더 조명을 그대로 옮김: 태양은 S/π, 포인트는 P/(4π²), 면광원은 넓은 스포트로 근사.
  직접광은 실시간. 반사광(간접광)만 라이트 프로브로 구웠습니다(Mixed / Indirect Only, 반사 세기 0.35).
- 라이트 프로브는 침수 전 + 자 설치 전 상태로 구웠습니다(침수 후에도 같은 프로브 사용). 다시 구울 때: Alice > Giant Room > Bake Light Probes.
- 방 안 반사 프로브 2개(큰 방, 칸막이 옆 방), Baked + Box Projection.
- 침수 후 물은 블렌더보다 조금 덜 투명하게 보입니다(유니티 기본 투명 재질 한계). 필요하면 물 셰이더로 교체.


8. 다시 만들기 (아트 수정 후)
-----------------------------
1) 블렌더에서 GiantRoom.fbx / giantroom_manifest.json / Textures 를 다시 내보냄
2) Alice > Giant Room 메뉴, 또는 GiantRoomImporter.SetupTextures → BuildMaterials → RebuildScene
   (RebuildScene 이 GiantRoomPostFix 를 자동으로 돌려서 나무 회전, 판넬, 그림자, LOD, 반사 프로브, 지형 재질을 맞춤)
3) Alice > Giant Room > Bake Light Probes
4) (선택) Alice > Giant Room > Setup Map Test Player
주의: RebuildScene 은 이 씬의 기존 오브젝트를 전부 지우고 새로 만듭니다.


9. 맵 테스트 캐릭터 (본편 아님, 지워도 됨)
-----------------------------------------
씬의 "MapTest" 오브젝트 하나만 지우면 끝납니다.
Starter Assets 3인칭 패키지 그대로: PlayerArmature(로봇, 1.65m로 축소) + PlayerFollowCamera(Cinemachine) + MainCamera.
입력/카메라/애니메이터는 패키지 것을 쓰고, ThirdPersonController 만 AliceMapTestController 로 바꿨습니다
(Assets/Alice project/Scripts/MapTest/, namespace AliceMapTest).
수치: 걷기 3.5 / 달리기 6 m/s, 가속 0.10초, 감속 0.12초, 걷기↔달리기 0.10초, 180° 회전 0.18초, 이동 방향 즉시 전환,
      점프 높이 1m / 체공 0.7초 (중력 16.33 m/s², 점프 속도 5.71 m/s), 공중 가속 35 m/s²,
      제자리 점프 공중 최대 3.5 m/s, 코요테 0.1초, 2단 점프 없음, 공중 Shift 무시,
      키 1.65m, 지름 0.5m, 계단 0.3m, 경사 45°, 지면 하강 보정 0.35m
조작: WASD 이동, Shift 달리기, Space 점프, 마우스 시점, R 리스폰


10. 이후 추가 수정 (12/14)
--------------------------
- 상태 전환은 GiantRoom 루트의 GiantRoomState 컴포넌트로 함 (게임 중에도 사용):
    GetComponent<AliceGiantRoom.GiantRoomState>().SetState(flooded, bridgePlaced)
  · 침수 전: 햇빛(태양)·스카이박스 끔 → 가볍게. 방 안 광원은 난로 불 + 샹들리에 2개뿐.
  · 침수 후: 햇빛·스카이박스 켬 + 대문 틈으로 새는 빛(DoorLeak_Light, FloodedState). 난로 불/연기/불빛은 DryState 안이라 자동으로 꺼짐.
- 방 밀폐: SealShell(그림자만 드리우는 보이지 않는 상자, 충돌 없음). 대문 구멍만 열려 있음.
- 토끼굴: 굴 안쪽 검게(양면 Unlit) + 위 뚜껑.
- 샹들리에: 아래로 비추는 넓은 스포트 + 천장용 약한 빛무리. 밝기는 원본의 4.5%(난로 불이 더 잘 느껴지도록), 전구색.
  샹들리에 자체 메쉬는 그림자를 안 드리움(전등갓이 빛을 막던 문제).
- 방 안 라이트 프로브: 메모리 문제로 다시 굽지 못해 기존 값을 방 안에서만 12%로 낮춤 (GiantRoomAmbient 컴포넌트).
  낮춘 값은 LightingData.asset 에 저장되므로, 컴포넌트는 '이미 적용됨'을 지문으로 확인해 두 번 곱하지 않음.
  (이전 버전은 재시작/저장 때마다 한 번 더 곱해 방이 점점 어두워지는 문제가 있었음 → 원래 밝기로 되돌림)
  Alice > Giant Room > Bake Light Probes 로 다시 구우면 이 값은 덮어써짐(굽기는 메모리 16GB 이상 필요할 수 있음).
- 거울: 실시간 평면 반사(AlicePlanarMirror, 화면에 보일 때만 렌더).
- 난로: 불꽃/불길/빛무리/불티/연기 파티클 + 깜빡이는 불빛. 편집 화면에서도 움직이게 AliceFXEditorPreview.
- 쿠키+접시, DrinkMe 물약 원래의 3배 (침수 전/후).
- 먼 숲 나무 232그루 삭제 (목록: giantroom_removed_trees.json, 씬 재구성 때도 자동 삭제).
- 떠 있던 빨간 책(ENV_Book_Loose_06) 러그 위에 눕힘 (giantroom_book_fix.json).
- 면 방향 뒤집힌 메쉬 266개 → 양면 메쉬(Meshes_Fix/*_2s).
- 난로 옆 파란 모자 삭제 (giantroom_removed_objects.json).
- 바닥 나무: 반사 줄임(smoothness 0.1, 환경 반사 끔).
- 자 다리: 책상 위 접이식 자를 3단으로 펼친 길이로 늘림. 원형탁자와 탁자 위 물건들을 그만큼 멀리 옮김.
  의자 좌판 가장자리와 탁자 가장자리에 걸치고(관통 없음), 탁자 쪽 걸침 약 0.35m.
  위치/회전/크기: giantroom_transforms.json (씬 재구성 때도 자동 적용).
- 침수 물: 단색 반투명 판 → Alice/Water 셰이더 (GR_FloodWater.mat).
  · URP 에는 HDRP 같은 기본 물 시스템이 없어서 직접 만든 물 셰이더임.
  · 흐르는 두 겹 물결, 물속 굴절, 깊이에 따라 맑다가 탁해지는 색, 프레넬 반사, 물체 닿는 곳 거품, 조명 반짝임.
  · 반사: flood_water 의 AlicePlanarMirror 가 수면 기준 실시간 반사를 그려 방 밖 물(flood_water_outside)과 같이 씀.
    물이 화면에 보일 때 장면을 한 번 더 그리므로 침수 후 Batches 가 늘어남.
    무거우면 AlicePlanarMirror 를 끄면 반사 프로브 반사로 바뀜 (textureHeight 를 낮춰도 가벼워짐).
  · 수치 조절: GR_FloodWater 머티리얼 (물결 세기, 색, 깊이, 굴절, 반사, 거품).
- 침수 후 원형탁자 위에 세워 둔 크기 비교용 티스푼 삭제 (giantroom_removed_objects.json).
- 침수 후 떠 있는 티컵 2세트·티스푼 2개: 탁자 옮긴 만큼 같이 옮김 (상호작용 지점과 일치). 대문은 75°로 활짝 열림.
- 하늘: Alice/SkyPanorama 셰이더 (GR_Skybox), 밝기(_Exposure) 1.3. 한 장짜리 풍경화를 앞 180°에 펼치고 뒤는 거울로 이어 이음선 없앰,
  그림 속 먼 산 능선을 지평선에 맞춤(_HorizonV), 그림 위쪽 너머는 하늘색으로 이어짐.
- 집 밖 흐림: PC_Renderer 의 AliceOutsideBlur 렌더러 기능 + FloodedState/OutsideBlurZone (침수 후에만 켜짐).
  방 상자 밖(숲, 하늘, 바깥 물)이 카메라에서 8m~28m 사이에서 점점 흐려짐. 문틀·문짝은 번지지 않음.
  흐림 정도: OutsideBlurZone 의 spread / iterations, 거리: blurStart / blurFull.
- 초원(챕터 0-1)용 BackdropBlur 렌더러 기능은 거인방에서 꺼짐 (GiantRoomState 가 전역 값 _AliceNoBackdropBlur 설정).
- 볼륨 프로파일(톤매핑·채도·화이트밸런스·비네트): 저장 누락으로 사라져 있던 것을 저장하되, 지금 화면을 유지하려고 꺼 둠.
  GR_VolumeProfile 에서 체크하면 켜짐 (켜면 전체가 조금 어둡고 차분해짐).

11. 게임 진행용 투명벽 · 상호작용 지점 · 대사 트리거 구역 (기획서 0장 거인방)
------------------------------------------------------------------------------
투명벽: 레이어 Ignore Raycast, 충돌체만 있음(안 보임). 카메라 충돌·레이캐스트에는 안 걸림.
- DryState/InvisibleWalls_Fireplace : 난로 전체를 감싸는 상자 (앞·옆 어디로도 불에 못 들어감). 침수 전만.
- Bridge_BeforePlacement/InvisibleWalls_RoundTable : 원형 탁자 상판 둘레 24조각, 상판 위 7m 높이 (점프로 못 올라감).
  자 다리를 설치하면(GiantRoomState.PlaceBridge) 그룹째 꺼짐.
- FloodedState/InvisibleWalls_RoundTable_Flooded : 침수 후 같은 위치에 항상 (탁자 위에서 물로 못 내려감).
- DryState/InvisibleWalls_DoorPath : 쿠션 스폰 → 대문/작은 문 사이 통로만 열림 (x -27.5 ~ -12.2, z 1.2 ~ 40.5, 천장까지).
  큰 문·작은 문 둘 다 상호작용하면 LevelMarkers/Gate_DoorsChecked 가 끔.

대사는 맵에서 출력하지 않음 (개발 쪽 구현). 맵은 위치와 발동만 제공:
- AliceInteractable(F키 지점: radius, requires=먼저 끝나야 하는 지점, hideOnInteract, onInteract)
- AliceTriggerZone(대사 트리거 구역: BoxCollider 범위, 들어오면 onEnter)
- AliceProgressGate(조건 모두 끝나면 실행)
- 발동하면 AliceLevelEvents.OnTriggered(지점) 호출 → 지점 이름(마커 이름)으로 대사 연결. 콘솔에 "[Level] 발동: 이름".
지점 목록:
- Interact_Door_Large / Interact_Door_Small : 문 (각 1회)
- Dialogue_DeskArrival : 책상 위 도착 대사 구역
- Dialogue_RulerNear : 접이식 자 근처 대사 구역 (새 마커)
- Interact_Ruler : 자 획득 → 책상 위 ENV_Ruler_01 사라짐
- Dialogue_TableArrival : 자 다리 설치 지점(쓰러진 의자 좌석 위) 바로 앞 구역
- Interact_BridgePlacement : 자 획득 후에만, 설치 → 다리 생김 + 탁자 투명벽(침수 전) 꺼짐
- Event_BridgeCrossed : 다리 건넌 직후 (1회)
- Interact_Cookie → Interact_Potion : 물약은 테스트용으로 바로 침수 후 전환 (onInteract 의 GiantRoomState.Flood, 실제 게임에선 컷씬 뒤로 옮기면 됨)
- Interact_Teaspoon (침수 후) : 쿠션 쪽에 떠 있는 빨간 티스푼(ENV_Teaspoon_02_Red_Flooded). 획득하면 맵에서 사라짐
- Interact_Teacup : 쿠션 쪽 빨간 찻잔(ENV_TeaSet_Table_2_Cup_Flooded), 티스푼 다음에만. 둘 다 탁자 가장자리에서 닿음(반경 2.4m)
- PlayerSpawn : 테스트 캐릭터 자리 (-17, -14, 38.6), 대문 쪽을 봄

12. 최적화 (12/14, 화면 차이 없는 것만)
--------------------------------------
- 침수 전: 바깥 물체 182개(숲, 지형, 경기장, 바위, 길 돌 등)를 끔 → GiantRoomState.outdoorOnly (침수 후에만 켜짐).
  방이 닫혀 있어 안 보이던 것들인데 샹들리에 그림자에까지 그려지고 있었음.
- 숲 나무 131그루: 고해상도 LOD0(나무당 20만 삼각형) 제거, LOD1 만 사용 + 그림자 끔 + 메쉬 LOD +2. 항상 흐림 처리되는 배경이라 차이 없음.
- 방 안 물체: 메쉬 LOD 선택을 한 단계 거칠게(meshLodSelectionBias 1). 양면 보정 메쉬(*_2s)는 제외(얼룩 생김).
  굴뚝은 자동 LOD 에서도 얼룩이 보여 LOD0 고정(forceMeshLod 0).
- 수면 반사 카메라: 그릴 때만 메쉬 LOD 4배 거칠게 (AlicePlanarMirror.lodScale = 4).
측정 (에디터 플레이, 같은 시점):        batches      삼각형      프레임
  침수 전 스폰 → 대문               1084 → 573   19.9M → 12.3M   29.3 → 21.0ms
  침수 전 거실 전체                 1041 → 669   24.5M → 18.0M   31.9 → 23.1ms
  침수 후 대문 앞                    901 → 583   13.8M →  3.6M   33.7 → 17.0ms
  침수 후 거실 전체(수면 반사)       1417 → 1225  29.9M → 20.6M   38.2 → 27.9ms

13. 최적화 2차 (12/14)
---------------------
- 샹들리에 그림자 방별 분리 (렌더링 레이어 1 LivingRoom / 2 Bedroom / 3 Outdoor):
  거실 샹들리에 = 거실 물체 + Default, 침대방 샹들리에 = 침대방 물체 + Default 만 그림자 계산.
  방 사이 벽·바닥·천장은 양쪽. 캐릭터·NPC 는 Default 레이어라 두 샹들리에 모두에 그림자가 생김.
  조명 밝기(빛을 받는 대상)는 그대로 전부. Light.renderingLayerMask 가 그림자 컬링에 쓰이므로 직접 맞춰 둠.
- 햇빛(침수 후) 그림자: 바깥 물체 + 방 상자 밖으로 나온 것(밀폐 상자, 벽 바깥면, 열린 대문) + Default 만.
  방 안은 밀폐 상자가 통째로 그늘을 만들어서 방 안 물건 하나하나의 햇빛 그림자는 필요 없었음.
- 수면 반사: 해상도 360, 2프레임마다 갱신, 반사 화면은 햇빛 끄고 그림자 없이, 메쉬 LOD 4배 거칠게.
- 거울·수면 반사: 메인 카메라 화면 안에 있을 때만 그림 (전에는 그림자/다른 반사 카메라에 걸려도 그렸음).
  거울은 해상도 540, 반사 속 메쉬 LOD 2배 (그림자 유지).
- 원형 탁자 · 작업 책상 · 쓰러진 의자: 자동 메쉬 LOD 가 낮아지면 윗면에 검은 삼각형 조각이 생겨서 항상 LOD0 고정.
측정 (에디터 플레이):                 처음 → 지금
  침수 전 스폰 → 대문     batches 1084 → 516,  삼각형 19.9M → 9.8M,  29 → 14ms
  침수 전 거실 전체       batches 1041 → 579,  삼각형 24.5M → 14.2M, 32 → 16ms
  침수 후 대문 앞          batches  901 → 503~866, 삼각형 13.8M → 3.0M, 34 → 10ms
  침수 후 거실(수면 반사)  batches 1830 → 922~1524 (반사 갱신 프레임만 높음), 38 → 18ms

14. 번들거림 · 침수 후 끄기 · 거울 (12/14)
------------------------------------------
- 가구 번들거림 원인: 방 안 간접광은 12% 로 낮췄는데(GiantRoomAmbient) 반사(반사 프로브·하늘 반사)는 100% 그대로라
  가구·모자걸이 표면에 회색 광택 막이 씌워졌음. → RenderSettings.reflectionIntensity 0.15, 반사 프로브 intensity 0.15.
- 블렌더에서 거칠기를 텍스처로 쓰던 재질이 기본값 0.5 로 들어와 있던 것: 나무 가구·몰딩·모자걸이·들보·쿠키 등 0.2~0.3 으로 (MaterialTweaks).
- 침수 후 끄기(GiantRoomState.dryOnly): 수면보다 2m 이상 아래 잠긴 물체 + 침대방 거울·침대·작업책상·책상 위 물건·박스·옷감. 러그는 물 아래로 무늬가 보여서 유지.
- 거울 반사: 벽·문에 가려 실제로 안 보이면 그리지 않음 (카메라→거울 9개 지점 레이 검사, AlicePlanarMirror.occlusionCheck).
  대문에서 침대방 쪽을 볼 때 1161 → 357 batches.
- 방 안 간접광을 난로 불빛 기준으로 새로 만듦 (GiantRoomAmbient):
  구운 프로브는 천장이 뚫려 있던 때 하늘빛이 섞여 난로 쪽이 오히려 어둡고 먼 곳이 밝았음(이질적으로 밝음).
  침수 전: 원본 × 0.05 + 난로에서 튕겨 퍼지는 불빛(fireBounce 0.8, 11m 에서 절반, 불빛 색). 침수 후: 원본 × 0.15 (불 꺼짐).
  원본 프로브 값은 GR_InteriorProbes_Original.bytes 에 보관하고 매번 원본에서 계산 → 저장/재시작/여러 번 적용해도 같음.
  라이트 프로브를 새로 구우면 GiantRoomLighting 이 자동으로 원본을 다시 저장함.
  침대방(벽 x > -6 쪽)은 난로에서 멀어 어두우므로 따뜻한 간접광을 조금 더함 (bedroomBoost 0.06, 문턱 3m 에 걸쳐 서서히).
- 거울 반사 해상도 360.
- 거울/수면 반사 최적화 (AlicePlanarMirror):
  · cropToVisible: 거울·수면이 화면에 실제로 보이는 영역만 반사 카메라로 그림 (투영을 그 영역으로 잘라서 그 밖 물체는 컬링, 해상도도 그만큼만).
  · minScreenSize: 반사 속에서 (크기 ÷ 거리)가 이보다 작은 물체는 반사에서만 뺌. 거울 0.05, 수면 0.06.
  · 거울 반사 그림자는 유지 (끄면 거울 속 방이 실제보다 밝아져 어색).
  · 침대방 거울 정면 배치 약 650 → 약 400, 침수 후 수면 반사 몫 약 10~30% 감소.
