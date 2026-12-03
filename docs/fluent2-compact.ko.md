# Duxel Fluent 2로 촘촘한 데스크톱 앱 만들기

[DiskCanopy](../README.ko.md)는 공개 NuGet에 올라온 Duxel 0.4.4로 빌드하는 Windows 예제입니다. [프로젝트 파일](../DiskCanopy.csproj), [시작 코드](../Program.cs), [화면 코드](../DiskDashboard.cs)를 함께 읽으세요. 0.4.4의 Fluent 위젯은 `Duxel.Core.Fluent`에서 만듭니다. 다른 버전의 예제를 가져올 때는 해당 버전의 소스에서 참조 패키지와 API를 확인하세요. [Duxel v0.4.4 소스](https://github.com/dimohy/Duxel/tree/v0.4.4)

## 정보가 많은 곳만 촘촘하게 배치하기

도구 모음의 주요 버튼은 Fluent 기본 크기를 씁니다. 제목에는 `Fluent.Text(Text.Title2, …)`, 데이터가 많은 표에는 `Fluent.Text(Text.Caption1, …)`을 씁니다. DiskCanopy는 Compact에서 행을 26px, 일반 모드에서 34px로 배치합니다. 밀도를 바꿀 때 가상 목록의 행 높이와 이름 버튼의 높이도 같이 바꿉니다.

[복사해서 실행할 수 있는 C# 예제](fluent2-compact.md#choose-density-by-area)로 버튼과 상태 바인딩을 확인할 수 있습니다. [DiskDashboard](../DiskDashboard.cs)의 `PickFolder`에는 실제 실행 중인 창에 Windows 폴더 선택기를 연결하는 코드가 있습니다. 색을 바꾸려면 먼저 호스트 기본값에서 시스템 라이트, 다크, 고대비 모드를 확인하세요.

## 화면에 보이는 행만 만들기

`Dux.VirtualList`에 각 항목을 식별할 키를 넘깁니다. DiskCanopy는 스캔 순번과 항목 ID를 키로 사용합니다. 같은 스캔 결과를 정렬하거나 걸러도 항목 ID는 그대로 유지됩니다. `Create`에서 행을 만들고, `Bind`에서 기존 행에 새 값을 채웁니다. 표시할 목록이 바뀌면 `ItemCount`를 갱신한 뒤 `Refresh()`를 호출합니다.

행의 `Build`는 레이아웃 루트 하나를 반환합니다. 열마다 폭을 나눠 주려면 `Dux.Row`, `Dux.Expanded`, `Dux.SizedBox`를 조합하세요. 행이 소유한 자식은 빌드할 때마다 `context.Child(key, factory)`로 반환합니다. 이름 버튼의 [그리기 코드](../RowNamePresentation.cs)는 Fluent의 글자 스타일과 테마 색을 사용하며, 클릭과 키보드 입력은 `UiReleaseButtonBehavior`가 처리합니다.

## 스캔 결과가 도착하면 화면 갱신하기

파일 시스템을 읽는 작업은 백그라운드에서 실행합니다. 새 진행 상태나 결과가 준비되면 `DuxelApp.RequestFrame()`을 호출합니다. 렌더 콜백에서 그 값을 읽고 위젯에 반영합니다. 이렇게 구성하면 화면이 유휴 상태에서 입력을 기다리는 동안에도 스캔 결과가 표시됩니다.

## 바꾼 앱 확인하기

`dotnet restore --locked-mode`와 `dotnet build -c Release --no-restore`를 실행한 뒤 실제 창을 엽니다. 행 간격, 키보드 포커스, 스크롤, 창 크기 변경, 데이터 갱신을 확인하세요. [Windows UI 자동화 테스트](../tests/Test-Window.ps1)에서 목록 탐색과 밀도 전환을 검증하는 방식을 볼 수 있습니다.
