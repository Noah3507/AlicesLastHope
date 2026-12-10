앨리스 챕터 0-1 (초원 / 토끼굴) 패키지 안내

■ 들어 있는 것
- 씬: Assets/Alice project/1. Scene/chapter 0-1_PlaneRabbit.unity
- 씬에 쓰인 모델·재질·텍스처·셰이더·스크립트
- 바르코(.usdz) 모델은 일반 유니티 에셋(메쉬 .asset + 재질 + PNG)으로 바꿔 넣었습니다. USD 임포터 패키지가 없어도 됩니다.
- 큰 바르코 모델(토끼굴 나무·Spon tree·토끼굴)은 개당 3만 삼각형 이하로 줄였습니다. (예: Spon tree 50만 → 약 2.9만)
- 거리별 LOD(LODGroup)는 아직 없습니다. 추후 적용 예정입니다.

■ 들어 있지 않은 것
- Assets/Settings (URP 파이프라인 에셋·렌더러·볼륨 프로필) — 받는 프로젝트 설정을 덮어쓰지 않도록 뺐습니다.
- 그래픽 설정을 자동으로 바꾸는 에디터 스크립트 — 뺐습니다.

■ 필요한 패키지
- Universal RP, Cinemachine, Input System (임시 플레이어는 Starter Assets 3인칭 컨트롤러 사용)
- 유니티 6.3 (6000.3) 기준으로 만들었습니다.

■ 원본 작업 화면과 똑같이 보이게 하고 싶다면 (선택, 직접 설정)
- URP 에셋: Shadow Distance 150, Cascade 4, Soft Shadows 켜기, Opaque Texture 켜기, Depth Texture 켜기, HDR 켜기, 메인 라이트 그림자 해상도 2048
- 렌더러: Screen Space Ambient Occlusion 기능 추가
- 렌더러: Full Screen Pass Renderer Feature 추가 → 재질에 Assets/Alice project/3. Objects/Meadow/BackdropBlur.mat 지정 (원경 흐림)
- Player Settings: Color Space = Linear
이 설정이 없어도 씬은 정상적으로 열리고, 원경 흐림·그림자 품질만 조금 다르게 보입니다.
