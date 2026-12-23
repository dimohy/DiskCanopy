# 크기를 조절할 수 있는 Fluent 2 작업 화면

[DiskCanopy](../README.ko.md) · [English](fluent2-compact.md)

[프로젝트](../DiskCanopy.csproj)는 NuGet에서 Duxel 0.6.5를 받습니다. API는 [같은 버전의 소스](https://github.com/dimohy/Duxel/tree/v0.6.5/src)에서 확인하세요. `Duxel.Fluent2`에서 제공하는 아이콘과 컨트롤을 사용합니다. [Program.cs](../Program.cs)에서 처음 적용할 테마와 창 아이콘을 고르고 최소 창 크기를 930 × 680으로 설정합니다.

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

[스캐너](../DiskScan.cs)는 [상위 두 단계의 집계](../ScanPreview.cs)를 별도로 관리합니다. [화면](../DiskDashboard.Scan.cs)은 가장 최근 집계만 받아 트리와 표, 트리맵에 함께 표시합니다. 작업 중인 폴더의 자식 목록은 읽지 않습니다. 스캔 중 [드라이브를 바꾸면](../DiskDashboard.Drives.cs) 이전 스캔이 끝나는 대로 새 위치를 읽습니다. [상태 표시줄](../DiskDashboard.Chrome.cs)은 경과 시간과 마지막으로 집계한 경로를 보여 줍니다. 버전은 창 제목에 표시해 아래쪽에는 제작자와 라이선스를 끝까지 읽을 수 있는 공간을 남깁니다.

두 목록에서는 행의 왼쪽 가장자리부터 사용량 비율만큼 옅은 회색을 칠한 뒤 아이콘과 텍스트를 그립니다. 들여쓰기는 배경의 시작점에 영향을 주지 않습니다. 트리의 기준은 바로 위 폴더의 합계이고 표의 기준은 필터를 통과한 항목의 합계입니다. 합계가 0이거나 Windows에서 대비 테마를 사용하면 배경을 생략합니다.

[트리맵](../Treemap.cs)은 큰 항목부터 배치하고 작은 항목은 묶습니다. 창 크기가 달라져도 크기순으로 정리한 결과를 다시 씁니다. [MapCamera](../MapCamera.cs)는 돌리는 동안 같은 축척을 유지하고, 위에서 내려다볼 때만 조금 물러납니다. 끌기를 시작하면 `Grab`이 포인터 아래 지점을 찾고, 그 지점이 포인터를 따라가도록 끈 거리를 회전과 기울기로 바꿉니다. 중심 근처와 좌우 끝에서는 정확히 따라갈 수 없으므로 속도를 제한합니다. [기둥](../DiskDashboard.Columns.cs)의 높이는 넓이와 다른 기준을 나타냅니다. 크기와 파일 수는 폴더 안에서 비례하고, 마지막 변경 후 지난 시간은 화면 전체에 한 눈금을 씁니다. `Lift`는 평면 트리맵을 3D로 세우는 동작이며, 동작 줄이기를 설정하면 생략합니다. [트리맵 위의 휠 입력](../DiskDashboard.Map.cs)은 3D에서 포인터를 중심으로 배율을 바꾸고 2D에서 폴더를 오갑니다. 타일을 그리는 순서에 맞춰 포인터 아래의 항목을 판별합니다. 이전 화면으로 돌아가면 필터, 집계 기준, 스크롤 위치, 3D 각도와 배율도 복원됩니다.

[테마 아이콘](../DiskDashboard.Theme.cs)은 `UiToggle` 하나에 세 가지 값을 연결합니다. 달은 다크, 해는 라이트, 모니터는 시스템을 뜻합니다. 사용자가 선택한 모드와 실제 표시 색상을 따로 관리합니다. 시스템 모드에서는 `ui.SystemColorScheme`을 읽습니다. 요청해 둔 테마와 색상이 달라질 때만 버튼의 중심 좌표를 `UiThemeTransition`에 전달합니다. Windows가 다크일 때 시스템에서 다크로 바꾸면 아이콘만 바뀝니다. 고대비 색상과 동작 줄이기 설정을 우선합니다.

## 실제 창 확인하기

먼저 [검증 명령](../README.ko.md#검증하기)을 실행하세요. [입력 검사](../tests/DiskCanopy.Checks/Contracts.cs)는 두 밀도에서 100%, 125%, 150% 배율로 배치를 점검합니다. 드라이브를 바꿔 보고 Windows가 보내는 테마 값을 모의 입력으로 바꿔 동작을 확인합니다. 다음 명령을 실행하면 [검사용 앱](../tests/DiskCanopy.Checks/Program.cs)이 직접 연 Vulkan 창을 캡처합니다.

```powershell
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/compact.png 1400 880 --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/standard.png 1400 880 --standard --light --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/3d.png 1400 880 --3d --age --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/preview.png 1400 880 --scanning --sample --frame
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/narrow.png 930 680 --standard --3d --light
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build -- --render artifacts/transition.png 1400 880 --cycle
```

마지막 명령은 첫 화면이 표시된 다음 테마를 바꿉니다. 캡처된 장면은 화면 합성 시점과 애니메이션 설정에 따라 달라질 수 있습니다. 오른쪽 끝 아이콘에서 새 색상이 퍼지는지 확인하세요. 좁은 창에서는 명령이 잘리지 않는지, 트리와 트리맵이 각 제목 아래에 표시되는지 살펴보세요. 넓은 화면을 확인할 때는 `--maximized`를 추가합니다. `--welcome`이나 `--drives`로 찍은 화면에 개인 드라이브 이름이 보이면 공개하지 마세요.

`--sample`은 예제 파일을 실제로 읽고 경로만 `C:\Example\demo`로 표시합니다. `--frame`은 창 제목까지 포함합니다. `--scanning`은 중간 집계 하나를 고정해 스캔 중 화면을 보여 줍니다. 갱신이 늦어지는 상황은 `--waiting`으로 확인하세요.
