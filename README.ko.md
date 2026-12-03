# DiskCanopy

DiskCanopy는 [Duxel](https://github.com/dimohy/Duxel/tree/v0.4.4)과 Fluent 2로 만든 Windows 디스크 사용량 분석기입니다. 드라이브나 폴더를 스캔해 파일의 논리 크기와 디스크 점유 크기를 비교하고, 공간을 많이 쓰는 하위 폴더를 열어 볼 수 있습니다. 기본은 촘촘한 Compact 모드이며 도구 모음에서 여유 있는 간격으로 바꿀 수 있습니다.

[English](README.md) · [에이전트용 Fluent 2 가이드](docs/fluent2-compact.ko.md) · [TreeSize 조사와 스캔 범위](docs/research.md)

![시험 데이터를 연 DiskCanopy Compact 화면](docs/diskcanopy.png)

## 실행

`global.json`에서 지정한 .NET 11 SDK, .NET 10 런타임, Vulkan을 지원하는 그래픽 드라이버가 필요합니다. Duxel 패키지는 지정된 버전을 NuGet에서 받습니다.

```powershell
dotnet restore --locked-mode
dotnet run -c Release
dotnet run -c Release -- 'C:\Users\Public'
```

**Choose folder**로 폴더를 고르거나 경로를 입력한 뒤 **Scan**을 누릅니다. **Stop**을 누르면 그때까지 읽은 결과를 표시합니다. **Measure by**에서 정렬과 비율에 쓸 기준을 바꿀 수 있습니다. 검색창은 현재 폴더 안의 항목을 이름으로 거릅니다. 폴더 목록이나 차트에서 폴더를 선택하면 그 안으로 이동합니다. 파일을 선택하면 전체 경로와 바이트 수를 확인할 수 있습니다.

화면을 열지 않고 JSON만 출력할 수도 있습니다.

```powershell
dotnet run -c Release -- --scan 'C:\Users\Public'
```

빌드와 스캔·Windows UI 자동화 검증 명령은 [영문 README](README.md#verify)에, 집계 기준은 [스캔 계약](docs/research.md#diskcanopy-scan-contract)에 있습니다.
