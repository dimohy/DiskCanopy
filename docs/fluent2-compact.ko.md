# 크기를 조절할 수 있는 Fluent 2 작업 화면

[DiskCanopy](../README.ko.md) · [English](fluent2-compact.md)

[프로젝트](../DiskCanopy.csproj)는 Duxel 0.4.773 소스를 참조합니다. API의 선언은 `DuxelRoot`가 가리키는 소스에서 확인하세요. 앱은 `Duxel.Fluent2`를 사용하고 Fluent 아이콘의 일반형과 채움형 매핑을 소스 생성기에 전달합니다. [Program.cs](../Program.cs)에서 처음 적용할 테마와 창 아이콘을 고르고 최소 창 크기를 930 × 680으로 설정합니다.

## 화면 전체에 같은 밀도 적용하기

[DiskDashboard](../DiskDashboard.cs)는 현재 폴더, 탐색 기록, 검색어, 선택한 파일과 사용자가 조절한 영역의 크기를 보관합니다. 프레임을 그릴 때 `Fluent2Density.Compact` 또는 `Fluent2Density.Standard`를 골라 화면 전체에 적용합니다. 표의 값은 Duxel에서 사용하는 논리 단위입니다.

| 모드 | 가장자리 여백 | 명령 모음 높이 | 버튼 크기 | 버튼 간격 | 입력란 높이 | 행 높이 | 분할선 영역 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Compact | 8 | 40 | 28 | 4 | 24 | 26 | 8 |
| 일반 | 16 | 56 | 36 | 6 | 32 | 34 | 12 |

[명령 모음](../DiskDashboard.Toolbar.cs)은 편집할 때만 경로를 입력란으로 바꿉니다. 보기 버튼 그룹에 밀도별 `Toolbar` 설정을 전달하면 선택된 버튼의 배경이 서로 붙지 않습니다. [아이콘 버튼](../FluentCommands.cs)마다 화면 읽기 프로그램이 읽을 이름과 도구 설명을 지정합니다. 두 가상 목록에서 한 행이 차지하는 공간을 실제 행 높이에 맞춥니다. 밀도가 바뀌면 스크롤 위치를 행 단위로 환산해 같은 항목이 보이도록 합니다. [RowNamePresentation](../RowNamePresentation.cs)은 펼침 화살표, 폴더와 파일 아이콘, 키보드 포커스와 선택 상태를 그립니다.

## 각 영역의 위치를 한 번만 계산하기

1. 첫 컨트롤을 배치하기 전에 `density.BeginRoot(ui, edgeToEdge: true)`를 호출합니다. 화면의 시작 좌표와 사용 가능한 크기를 한 번씩 읽습니다. 창 전체를 가로지르는 상단과 하단의 내용, 가운데 작업 영역에 여백을 한 번씩만 적용합니다.
2. [CanopyLayout](../CanopyLayout.cs)은 `ui.Splitter`로 먼저 좌우를 나눈 뒤 오른쪽 영역을 위아래로 나눕니다. 각각 돌려받은 `First`와 `Second`를 기준으로 제목과 본문을 함께 배치합니다. 커서를 옮기면 다음 줄의 시작 위치도 달라질 수 있습니다.
3. 사용자가 조정한 비율을 다음 프레임에도 유지합니다. 트리의 초기 너비는 28%를 기준으로 밀도별 하한과 상한을 적용합니다. 상세 표가 열려 있으면 오른쪽에서 사용할 수 있는 높이의 66%를 트리맵에 배정합니다. 분할선을 끌면 비율이 바뀌고 두 번 누르면 초기화됩니다. 창이 좁아지면 최소 크기를 우선합니다.
4. 일반적인 두 뷰를 나눌 때는 비율을 바인딩한 `Dux.SplitView`를 사용할 수 있습니다. DiskCanopy에서는 트리맵을 그리는 좌표와 포인터가 가리키는 항목을 찾는 좌표가 같아야 하므로 `ui.Splitter`를 직접 호출합니다.

## 스캔 중에도 화면 조작하기

[스캐너](../DiskScan.cs)는 일정한 간격으로 진행 상황을 알리고 작업이 끝나면 화면을 갱신하도록 요청합니다. 스캔 도중 [다른 드라이브](../DiskDashboard.Drives.cs)를 고르면 다음에 읽을 위치를 따로 보관해 이전 결과가 새 선택을 덮어쓰지 않게 합니다. [트리맵](../Treemap.cs)은 그룹마다 큰 항목을 우선 배치하고 나머지를 합산합니다. 창 크기가 달라져도 크기순으로 정리한 결과를 다시 씁니다. [지도 그리기](../DiskDashboard.Map.cs)와 포인터 판정은 같은 순서로 블록을 확인합니다. 이전 화면으로 돌아가면 필터, 측정 기준, 목록의 스크롤 위치와 3D 시점이 복원됩니다.

[테마 아이콘](../DiskDashboard.Theme.cs)은 `UiToggle` 하나에 세 가지 값을 연결합니다. 달은 다크, 해는 라이트, 모니터는 시스템을 뜻합니다. 사용자가 선택한 모드와 실제 표시 색상을 따로 관리합니다. 시스템 모드에서는 `ui.SystemColorScheme`을 읽습니다. 요청해 둔 테마와 색상이 달라질 때만 버튼의 중심 좌표를 `UiThemeTransition`에 전달합니다. Windows가 다크일 때 시스템에서 다크로 바꾸면 아이콘만 바뀝니다. 고대비 색상과 동작 줄이기 설정을 우선합니다.

## 실제 창 확인하기

먼저 [검증 명령](../README.ko.md#검증하기)을 실행하세요. [입력 검사](../tests/DiskCanopy.Checks/Contracts.cs)는 두 밀도에서 100%, 125%, 150% 배율로 배치를 점검합니다. 드라이브를 바꿔 보고 Windows가 보내는 테마 값을 모의 입력으로 바꿔 동작을 확인합니다. 다음 명령을 실행하면 [검사용 앱](../tests/DiskCanopy.Checks/Program.cs)이 직접 연 Vulkan 창을 캡처합니다.

```powershell
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/compact.png 1400 880 --system
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/standard.png 1400 880 --standard --light
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/narrow.png 930 680 --standard --3d --light
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/transition.png 1400 880 --cycle
```

마지막 명령은 첫 화면이 표시된 다음 테마를 바꿉니다. 캡처된 장면은 화면 합성 시점과 애니메이션 설정에 따라 달라질 수 있습니다. 오른쪽 끝 아이콘에서 새 색상이 퍼지는지 확인하세요. 좁은 창에서는 명령이 잘리지 않는지, 트리와 트리맵이 각 제목 아래에 표시되는지 살펴보세요. 넓은 화면을 확인할 때는 `--maximized`를 추가합니다. `--welcome`이나 `--drives`로 찍은 화면에 개인 드라이브 이름이 보이면 공개하지 마세요.
