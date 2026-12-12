# DiskCanopy

Windows에서 어느 폴더가 공간을 많이 차지하는지 한눈에 살펴보세요. 오른쪽 트리맵에서 큰 사각형을 눌러 폴더를 열면 아래 표에서 파일별 크기를 비교할 수 있습니다. 왼쪽 트리에는 현재 위치가 표시됩니다. 스캔할 때 파일을 변경하지 않습니다.

[English](README.md) · [Fluent 2 화면 구현](docs/fluent2-compact.ko.md) · [용량 집계 기준](docs/research.md#diskcanopy-scan-contract)

![왼쪽 폴더 트리와 오른쪽 트리맵, 상세 표가 보이는 Compact 화면](docs/diskcanopy.png)

[일반 모드와 라이트 테마](docs/diskcanopy-standard.png) · [회전할 수 있는 3D 보기](docs/diskcanopy-3d.png)

## 시작하기

Windows용 압축 파일을 풀고 폴더 안의 파일을 그대로 둔 채 `DiskCanopy.exe`를 실행하세요. **Fluent 2 Compact**로 열리며 기본 테마는 Windows 설정을 따릅니다. 첫 화면에서 드라이브를 선택하거나 파란색 폴더 버튼을 누르세요. 실행하려면 Vulkan을 지원하는 그래픽 드라이버와 .NET 10 x64 런타임이 필요합니다.

| 할 일 | 조작 방법 |
| --- | --- |
| 드라이브 변경 | 폴더 옆 드라이브 아이콘을 누르거나 Ctrl+G를 누른 후 드라이브 문자를 입력하고 Enter를 누릅니다. 스캔 중이라면 기존 작업을 중지하고 선택한 드라이브를 스캔합니다. |
| 폴더 선택 또는 경로 입력 | Ctrl+O로 폴더를 선택합니다. Ctrl+L로 경로를 입력한 뒤 Enter를 누릅니다. |
| 처음 연 위치 다시 스캔 또는 중지 | F5로 다시 스캔합니다. Esc로 중지하면 그때까지 읽은 결과를 볼 수 있습니다. |
| 영역 크기 조절 | 세로선이나 가로선을 끌고, 기본 비율로 돌리려면 두 번 누릅니다. 분할선에 포커스가 있으면 방향키나 Home, End를 쓸 수 있습니다. |
| 폴더 열기 | 이름이나 타일을 누르거나 타일 위에서 휠을 위로 굴립니다. 왼쪽 화살표를 누르면 트리만 펼쳐집니다. |
| 이전 화면 복원 | 트리맵에서 마우스 오른쪽 버튼을 누르거나 휠을 아래로 굴립니다. Alt+왼쪽 화살표로도 이전 폴더, 필터, 스크롤 위치, 측정 기준과 시점을 복원합니다. |
| 상위 폴더 또는 스캔 시작 위치로 이동 | Alt+위쪽 화살표 또는 Alt+Home |
| 현재 폴더에서 찾기 | Ctrl+F를 누르고 바로 아래에 있는 파일이나 폴더의 이름을 입력합니다. 검색창에서 Esc를 누르면 필터가 지워집니다. |
| 테마 변경 | 오른쪽 끝 아이콘이나 Ctrl+T로 **다크 → 라이트 → 시스템** 순서로 바꿉니다. 달, 해, 모니터 아이콘이 현재 설정을 알려 줍니다. |
| 화면 밀도 변경 또는 상세 표 열고 닫기 | Ctrl+Shift+C 또는 Ctrl+D |
| 3D 보기와 회전 | F8을 누른 뒤 가로로 끌면 회전하고 세로로 끌면 기울기가 바뀝니다. 측정 기준 옆의 초기화 버튼으로 처음 시점으로 돌아갑니다. |

**시스템**을 선택하면 실행 중에도 Windows 앱 테마 변경을 따릅니다. 색상이 바뀌면 아이콘에서 새 색이 원형으로 퍼집니다. 동작 줄이기 설정을 적용하면 전환 효과를 생략합니다. 실행 옵션을 지정하지 않으면 다음 실행에서도 시스템 모드로 시작합니다.

**Allocated size**는 디스크 점유 크기, **File size**는 파일 크기, **File count**는 파일 수를 기준으로 면적과 비율을 계산합니다. **Name**은 이름순으로 정렬하고 점유 크기로 비교합니다. 필터를 적용하면 표시된 항목의 합계가 100%입니다. 아주 작은 항목은 한 타일로 묶일 수 있습니다. 각 항목은 표에서 확인하세요. 파일을 선택하면 정확한 바이트 수가 표시되고 Esc를 누르면 선택이 풀립니다.

## Windows에서 빌드하기

[global.json](global.json)에 지정한 SDK와 **Duxel 0.4.773 소스**를 사용하세요. 이 앱에 필요한 `Fluent2Density`, `UiImmediateContext.Splitter`, `UiSearchBoxOptions.DisplayTransformation`, `UiImmediateContext.SystemColorScheme`은 0.4.772에 없습니다. [프로젝트](DiskCanopy.csproj)는 기본적으로 `../Duxel`을 참조합니다. 다른 위치에 소스가 있다면 복원과 빌드를 시작하기 전에 현재 PowerShell 세션에서 `$env:DuxelRoot`에 절대 경로를 지정하세요.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
.\bin\Release\net10.0-windows\DiskCanopy.exe
.\bin\Release\net10.0-windows\DiskCanopy.exe 'C:\Users\Public' --standard --light
```

창을 열 때 폴더 경로와 `--standard`, `--3d`를 지정할 수 있습니다. 테마 옵션은 `--dark`, `--light`, `--system` 중 하나를 선택합니다. 창 없이 JSON을 출력하려면 콘솔에서 DLL을 실행하세요.

```powershell
dotnet .\bin\Release\net10.0-windows\DiskCanopy.dll --scan 'C:\Users\Public'
```

종료 코드는 성공 0, 시작 폴더 읽기 실패 1, 하위 폴더 읽기 실패 2, 인수 오류 64, 취소 130입니다. 바로 아래 항목과 하위 폴더를 포함한 합계, 건너뛴 링크 수, 오류 사례를 최대 16건까지 출력합니다. 같은 파일을 가리키는 하드 링크도 이름별로 셉니다.

## 검증하기

Windows 데스크톱에서 프로젝트 루트를 열고 실행합니다. 예제 파일은 `artifacts/demo`에 만듭니다.

```powershell
dotnet restore tests/DiskCanopy.Checks --locked-mode
dotnet build tests/DiskCanopy.Checks -c Release --no-restore
pwsh -NoProfile -File tests/New-Demo.ps1
pwsh -NoProfile -File tests/Test-Scan.ps1
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo
```

[입력 검사](tests/DiskCanopy.Checks/Contracts.cs)는 Duxel 프레임과 포인터 입력을 사용하고 [창 검사](tests/Test-Window.ps1)는 실제 Windows 실행 파일을 엽니다. `dotnet publish -c Release --no-restore --no-self-contained -o artifacts/DiskCanopy`로 .NET 런타임이 별도로 필요한 배포 폴더를 만듭니다.

## 라이선스

**dimohy**가 만들었습니다. DiskCanopy에는 [Apache License 2.0](LICENSE)을 적용합니다. 앱을 배포할 때는 [NOTICE](NOTICE)와 [외부 구성 요소의 고지문](THIRD-PARTY-NOTICES.txt)을 함께 넣어 주세요.
