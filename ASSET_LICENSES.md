# 에셋 출처

| 항목 | 출처 및 사용 범위 |
| --- | --- |
| 게임 기획 | 사용자가 제공한 2026-12-02 개발 지침서. 원문은 `GAME_DESIGN.md`에 보관한다. |
| 총기 외형과 아이콘 | Wisp와 Nova는 프로젝트에서 만든 가상의 저폴리 모델이다. `FieldModel.cs`가 외형과 측면 아이콘에 같은 윤곽 데이터를 사용한다. 기존 카빈의 측면 아이콘과 보급품·샘플 아이콘도 프로젝트에서 제작했다. |
| 탐사복과 장갑 | 프로젝트에서 제작한 저폴리 형상이다. `ExplorerArms.cs`에서 1인칭과 동료 캐릭터의 소매, 손목 띠, 장갑을 생성한다. |
| 포자 버섯 | 프로젝트의 `SporeArt.cs`에서 버섯과 포자의 형상, 분출 효과음을 생성한다. |
| 테스트 맵 및 UI | 프로젝트에서 제작한 Unity 기본 도형 배치, 저폴리 암석 메시, 머티리얼, UI Toolkit 화면. 별도 서드파티 아트·폰트·음원은 반입하지 않았다. |
| 확장 분지와 수송 차량 | 프로젝트에서 제작한 지형·식생·도로·측량 장비 메시, 수송 차량 프리팹과 지형 지도. 리소스는 `Assets/Polaris/Basin`에 보관한다. |
| 협동 탐사대원 | 프로젝트에서 Unity 기본 도형과 팀원별 색상으로 만든 캐릭터다. `Assets/Polaris/Runtime/FieldTrial.TeamView.cs`에서 생성한다. |
| 분지 숲 | 프로젝트에서 생성한 수목, 관목, 양치식물 메시와 색상 팔레트를 사용한다. 외부 식생 에셋은 사용하지 않았다. |
| 탐사용 카빈 | 프로젝트용으로 제작한 저폴리 메시, 발사·명중 표시와 합성 발사음·재장전음. 리소스는 `Assets/Polaris/Weapons`에 보관한다. |
| 테스트 생물 | 프로젝트에서 만든 네발 생물의 저폴리 메시·재질·프리팹과 테스트 맵에서 구운 이동용 NavMesh. 리소스는 `Assets/Polaris/Creatures`에 보관한다. |
| 엔진 템플릿 | Unity Hub에 설치된 Universal 3D 템플릿 `com.unity.template.urp-blank` 17.2.6의 렌더링 설정과 입력 기본 에셋을 사용했다. [원본 라이선스 고지](Licenses/Unity-URP-Template.md)를 함께 보관한다. |
| Unity 패키지 | URP, Input System, UI Toolkit, Unity Transport, Multiplayer Services 및 Authentication 등은 Unity 엔진과 Package Manager로 제공된다. 직접 의존성과 해석된 버전은 `Packages/manifest.json`과 `Packages/packages-lock.json`에서 확인한다. 패키지별 라이선스와 고지는 설치된 패키지의 라이선스 파일을 따른다. |
