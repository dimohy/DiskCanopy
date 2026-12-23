# DiskCanopy

DiskCanopy는 [Duxel](https://github.com/dimohy/Duxel)의 Fluent 2 컨트롤로 만든 Windows용 디스크 사용량 분석 앱입니다. 드라이브를 선택하면 폴더별 용량에 따라 트리맵이 채워집니다. 큰 사각형을 열어 어떤 파일이 공간을 많이 차지하는지 확인해 보세요. 스캔은 읽기 전용이며, 항목을 삭제할 때만 파일이 바뀝니다.

**[Windows x64용 v0.4.1 다운로드](https://github.com/dimohy/DiskCanopy/releases/download/v0.4.1/DiskCanopy-v0.4.1-win-x64.zip)** · [릴리스 노트와 SHA-256](https://github.com/dimohy/DiskCanopy/releases/tag/v0.4.1) · [English](README.md)

이 문서는 저장소에 있는 0.4.2 버전을 기준으로 합니다. v0.4.1 다운로드에는 탐색기와 휴지통 메뉴, 빨라진 스캔, 3D 높이 기능이 들어 있지 않습니다.

![DiskCanopy v0.4.1에서 예제 폴더를 연 Fluent 2 Compact 화면. 왼쪽에 폴더 트리, 오른쪽에 트리맵과 하위 항목 표가 보입니다.](docs/diskcanopy.png)

[일반 모드와 라이트 테마](docs/diskcanopy-standard.png) · [3D 트리맵](docs/diskcanopy-3d.png) · [스캔 중 화면](docs/diskcanopy-scanning.png)

## 시작하기

ZIP 파일의 압축을 모두 풀고 `DiskCanopy.exe`를 실행하세요. Windows x64와 Vulkan을 지원하는 그래픽 드라이버가 필요합니다. .NET은 따로 설치할 필요가 없습니다. 처음에는 **Fluent 2 Compact** 모드로 열리며 Windows 테마를 따릅니다. 파란색 폴더 버튼이나 옆의 드라이브 아이콘을 눌러 스캔할 위치를 고르세요.

**스캔 중에도** 폴더 트리와 트리맵, 표에서 집계 결과를 볼 수 있습니다. 선택한 위치에서 두 단계 아래까지 먼저 보여 줍니다. 항목이 많으면 일부를 *Other folders*나 *Other files*로 묶습니다. 상태 표시줄에서 경과 시간, 파일과 폴더 수, 마지막으로 집계한 경로를 확인할 수 있습니다. 2초 이상 새 집계가 없으면 마지막 갱신 후 얼마나 지났는지도 표시합니다. 스캔을 마치거나 중지하면 폴더를 열어 결과를 살펴볼 수 있습니다.

**용량을 비교할 때는** 행 뒤에 깔린 옅은 회색 배경의 길이를 보세요. 트리에서는 상위 폴더에서 차지하는 비율을, 표에서는 현재 보이는 항목의 합계에서 차지하는 비율을 나타냅니다. 표에 필터를 적용하면 비율도 바뀝니다. **Allocated size**는 디스크 할당량, **File size**는 파일 크기, **File count**는 파일 수를 기준으로 삼습니다. **Name**을 고르면 이름순으로 정렬하고 할당량으로 면적과 비율을 계산합니다. 트리맵에서 너무 작아 이름이 보이지 않는 항목은 표에서 확인하세요.

| 작업 | 사용 방법 |
| --- | --- |
| 드라이브 바꾸기 | Ctrl+G를 누르고 드라이브 문자를 입력한 뒤 Enter를 누릅니다. 진행 중인 스캔을 멈추고 새 드라이브를 읽습니다. |
| 폴더 선택 또는 경로 입력 | Ctrl+O로 폴더를 선택합니다. 직접 입력하려면 Ctrl+L을 누르고 경로를 입력한 뒤 Enter를 누릅니다. |
| 처음 선택한 위치 다시 스캔 또는 중지 | F5로 다시 스캔합니다. Esc로 중지하면 그때까지 읽은 결과가 남습니다. |
| 폴더 열기 또는 파일 정보 보기 | 이름이나 타일을 클릭합니다. 트리에서 화살표를 누르면 현재 위치를 유지한 채 하위 폴더를 펼칩니다. |
| 2D 트리맵 탐색 | 폴더 위에서 휠을 올리면 해당 폴더가 열리고, 내리면 이전 화면으로 돌아갑니다. |
| 3D 트리맵 회전과 확대·축소 | F8로 전환한 뒤 아무 곳이나 잡고 끕니다. 잡은 지점이 포인터를 따라 움직이므로 옆으로 끌면 돌아가고 위아래로 끌면 기울어집니다. 휠을 돌리면 포인터를 중심으로 35~800%까지 확대·축소합니다. 초기화 아이콘을 누르면 처음 시점으로 돌아갑니다. |
| 3D 높이 기준 고르기 | 트리맵 위의 **Height** 목록에서 크기, 파일 수, 마지막 변경 중 하나를 고르거나 F9를 누릅니다. |
| 탐색기에서 열기 또는 삭제 | 스캔이 끝난 뒤 표의 행, 트리맵의 타일, 트리의 폴더를 오른쪽 클릭합니다. **Open in File Explorer**(파일은 **Show in File Explorer**)나 **Move to Recycle Bin**을 고릅니다. |
| 이전 화면으로 돌아가기 | Alt+Left를 누르거나, 트리맵을 오른쪽 클릭하고 **Go back**을 고릅니다. 폴더, 필터, 스크롤 위치, 집계 기준과 3D 시점이 복원됩니다. |
| 상위 폴더 또는 처음 선택한 위치로 이동 | Alt+Up 또는 Alt+Home |
| 바로 아래 항목 검색 | Ctrl+F를 누릅니다. Esc로 필터나 파일 선택을 해제합니다. |
| 영역 크기 조절 | 경계선을 끌어서 조절하고 두 번 클릭해 초기화합니다. 경계선에 포커스를 두고 방향키, Home, End를 써도 됩니다. |
| 일반·Compact 모드 전환 또는 표 표시·숨기기 | Ctrl+Shift+C 또는 Ctrl+D |
| 테마 전환 | 오른쪽 끝 아이콘을 누르거나 Ctrl+T로 다크 → 라이트 → 시스템 순으로 바꿉니다. |

**3D에서는 두 가지 기준을 한 번에 비교할 수 있습니다.** 기둥의 넓이는 지금 고른 집계 기준을 나타내고, 높이는 다른 기준을 나타낼 수 있습니다. **Height: last change**를 고르면 오랫동안 바뀌지 않은 큰 파일이 넓고 높은 기둥으로 드러납니다. 폴더는 안에서 가장 최근에 바뀐 파일의 날짜를 따릅니다. 높이의 최대값은 보이는 파일에 맞춰 4주, 1년, 3년 중에서 정해지고, 기둥의 가로선이 그 기간을 나눕니다. **Height: size**와 **Height: files**에서는 같은 폴더에서 가장 큰 항목과 비교해 높이를 정합니다. 큰 항목에는 이름표가 붙고, 기둥을 가리키면 다른 기둥에 가려진 부분까지 윤곽선이 나타납니다.

**Move to Recycle Bin**은 확인 창 없이 항목을 휴지통으로 옮깁니다. 옮긴 항목은 휴지통에서 복원할 수 있습니다. 휴지통이 없는 위치에 있거나 휴지통 한도보다 큰 항목은 영구 삭제할지 묻습니다. **Delete permanently**를 누르면 복원할 수 없게 삭제하고, **Cancel**을 누르면 그대로 둡니다. 처음 스캔한 위치 자체는 삭제할 수 없습니다. 공간을 확보하려면 휴지통을 비우세요.

달, 해, 모니터 아이콘은 각각 다크, 라이트, 시스템 설정을 뜻합니다. 색상이 달라지면 아이콘에서 새 테마가 원형으로 퍼집니다. Windows에서 동작 줄이기를 설정하면 이 효과를 생략합니다. 실행할 때 폴더 경로와 함께 `--standard`, `--3d`를 지정할 수 있습니다. 테마 옵션은 `--dark`, `--light`, `--system` 중 하나를 사용하세요.

PowerShell에서 JSON 결과를 보려면 압축을 푼 폴더에서 다음 명령을 실행하세요.

```powershell
.\DiskCanopy.exe --scan 'C:\Users\Public' | ConvertFrom-Json
```

종료 코드는 성공하면 0, 선택한 위치를 읽지 못하면 1, 일부 하위 폴더를 읽지 못하면 2, 인수가 잘못되면 64, 취소하면 130입니다. 결과에는 바로 아래 항목, 하위 폴더를 포함한 합계, 건너뛴 링크 수가 표시됩니다. 오류가 있으면 최대 16건까지 예시를 보여 줍니다. 하드 링크는 이름마다 따로 집계합니다.

## Windows에서 빌드하기

개발용 빌드에는 [global.json](global.json)에 지정한 .NET SDK와 .NET 10 런타임이 필요합니다. [프로젝트](DiskCanopy.csproj)는 기본적으로 NuGet에서 [Duxel 0.6.5](https://github.com/dimohy/Duxel/releases/tag/v0.6.5) 패키지를 받습니다.

```powershell
dotnet restore --locked-mode
dotnet build -c Release --no-restore
.\bin\Release\net10.0-windows\DiskCanopy.exe 'C:\Users\Public' --standard --light
dotnet .\bin\Release\net10.0-windows\DiskCanopy.dll --scan 'C:\Users\Public'
```

Duxel을 함께 개발한다면 `dotnet build -c Release -p:DuxelRoot=../Duxel`처럼 호환되는 기존 소스 경로를 지정하세요. 이때는 `obj` 아래에 별도의 패키지 잠금 파일을 씁니다.

## 검증하기

Windows 데스크톱에서 프로젝트 루트로 이동해 다음 명령을 실행하세요. 예제 파일은 `artifacts/demo` 아래에 만듭니다.

```powershell
dotnet restore tests/DiskCanopy.Checks --locked-mode
dotnet build tests/DiskCanopy.Checks -c Release --no-restore
pwsh -NoProfile -File tests/New-Demo.ps1
pwsh -NoProfile -File tests/Test-Scan.ps1
dotnet run --project tests/DiskCanopy.Checks -c Release --no-build
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo
```

[입력 검사](tests/DiskCanopy.Checks/Contracts.cs) · [스캔 중 집계 검증](tests/DiskCanopy.Checks/PreviewChecks.cs) · [Fluent 2 화면 구현과 캡처](docs/fluent2-compact.ko.md) · [용량 집계 기준](docs/research.md#diskcanopy-scan-contract)

## Windows 배포본 만들기

Visual Studio의 C++를 사용한 데스크톱 개발 워크로드 등 [Native AOT 빌드에 필요한 도구](https://learn.microsoft.com/dotnet/core/deploying/native-aot/)를 설치하세요. [배포 스크립트](scripts/New-WindowsRelease.ps1)는 잠금 파일에 지정한 패키지로 Windows x64용 실행 파일을 빌드하고 사용하지 않는 코드를 제거합니다. [UPX 5.3.1](https://github.com/upx/upx/releases/tag/v5.3.1) 배포 파일의 해시를 확인한 뒤 `-9` 옵션으로 EXE 자체를 압축하고 무결성을 검사합니다. 이어서 ZIP으로 묶고 다시 풀어 명령줄 동작을 검사합니다. 아래 명령으로 압축을 푼 앱의 창도 확인하세요.

```powershell
pwsh -NoProfile -File scripts/New-WindowsRelease.ps1
$release = 'artifacts/DiskCanopy-v0.4.2-win-x64'
Expand-Archive "$release/DiskCanopy-v0.4.2-win-x64.zip" -DestinationPath $release
pwsh -NoProfile -File tests/Test-Window.ps1 -Folder artifacts/demo -Executable "$release/DiskCanopy/DiskCanopy.exe"
```

### 탐색기 드라이브 메뉴에 추가하기

앱을 계속 둘 폴더에 압축을 푼 뒤 PowerShell 7에서 [메뉴 등록 스크립트](scripts/Set-DriveMenu.ps1)를 실행하세요. 현재 사용자의 드라이브 오른쪽 클릭 메뉴에 DiskCanopy가 추가됩니다. Windows 11에서는 **추가 옵션 표시**(Shift+F10) 안에 나타납니다. 메뉴에서 빼려면 `-Remove`를 붙여 실행하세요.

```powershell
pwsh -NoProfile -File scripts/Set-DriveMenu.ps1 -Executable 'C:\Tools\DiskCanopy\DiskCanopy.exe'
```

## 라이선스

**dimohy**가 만들었습니다. DiskCanopy는 [Apache License 2.0](LICENSE)을 따릅니다. 앱을 배포할 때 [NOTICE](NOTICE)와 [타사 라이선스 안내](THIRD-PARTY-NOTICES.txt)를 함께 제공하세요.

이 버전은 [Duxel 0.6.5](https://github.com/dimohy/Duxel/tree/v0.6.5)를 사용합니다. ZIP 파일에는 Duxel의 [Apache 2.0 전문](https://github.com/dimohy/Duxel/blob/v0.6.5/LICENSE)과 [dimohy 저작권 고지](https://github.com/dimohy/Duxel/blob/v0.6.5/NOTICE)를 각각 `Duxel.LICENSE.txt`와 `Duxel.NOTICE.txt`로 넣었습니다. 외부 아이콘과 글꼴, 라이브러리에는 각각의 라이선스가 적용됩니다.
