# 500 m 핀 지도 생성 진단

## 확인한 결과

`main`의 HEAD는 `283b737`이며 작업 시작 시 미커밋 변경사항이 없었습니다. 이 커밋에는 WFS 총수 누락 시 실제 결과 조회, 지형 우선 생성, **Partial** 미리보기가 들어 있습니다.

최근 두 실행 로그가 공통으로 가리키는 `Builds/Windows-x64`의 런타임 DLL은 수정 전 빌드입니다. DLL에서 과거 오류 문구 `VWorld did not report a numeric WFS hits count`를 찾았고, 수정 후에 추가된 `Save Partial Map` 문구는 확인되지 않았습니다. 로컬 산출물에 수정이 빠져 있다는 판단의 신뢰도는 높습니다. 로그에는 커밋이나 빌드 ID가 없어 각 실행이 사용한 DLL의 해시까지는 대조할 수 없습니다.

이번 재현에서 처음 실패한 단계는 **미확인**입니다. 두 로그에는 지도 생성 단계, WFS 응답, 표고 오류, 예외가 기록되지 않았습니다. 이전 부천 오류는 과거 증거로만 사용했습니다.

| 로컬 증거 | 확인 내용 |
| --- | --- |
| `Player.log:1,7,18,38–39` · 12월 21일 11:38 KST | 저장소의 `Builds/Windows-x64` 관리 어셈블리 경로, Unity 6000.4.4f1, 그래픽 초기화 경고와 물리 정리. |
| `Player-prev.log:1,7,18,38–39` · 12월 18일 02:33 KST | 같은 출력 경로와 엔진 버전. 두 로그의 D3D12 경고는 초기화 단계에 있어 지도 생성 실패와 연결할 증거가 없습니다. |
| `Logs/map-usability-build.log:8177` · 12월 17일 | 기존 빌드 성공 기록. 런타임 DLL의 내용과 12월 17일 생성 시각이 일치합니다. `Builds/Windows`의 12월 8일 산출물은 최근 두 로그와 경로가 다릅니다. |
| Editor·진단·크래시 경로 | 관련 Editor 로그에는 씬 로드 기록이 있었습니다. 표준 임시 크래시 경로와 Windows CrashDumps 조회에서 이 실패에 대응하는 증거를 찾지 못했습니다. |

원본 Player 로그 두 개는 버전 관리 밖에 복사했고, 배치 빌드 후 원본과 복사본의 SHA-256이 각각 일치했습니다.

## 코드에서 확인한 경로

- **핀과 시작.** 타일이 로드된 위치에서 클릭을 놓으면 지도 위치를 핀으로 적용합니다. 주소 검색을 거치지 않아도 시작할 수 있습니다. 진행이 시작된 뒤에는 **Cancel**로 취소할 수 있습니다. [CityWorkspace.Online.cs](../Assets/OurCity/Scripts/Maps/CityWorkspace.Online.cs#L223)
- **표고.** 현재 코드는 EPSG:5179 좌표에서 10 m 간격으로 표고를 샘플링합니다. 핀 표고를 뺀 정점의 Y를 렌더링과 충돌 메시에서 사용합니다. 사각형 샘플링 단계에서 타일 알파가 255 미만이면 원형 범위 검사 전에 실패할 수 있습니다. 실제 부천 응답에 그런 샘플이 있었는지는 확인되지 않았습니다. [OnlineCityImporter.cs](../Assets/OurCity/Scripts/Maps/OnlineCityImporter.cs#L176) · [ElevationGrid.cs](../Assets/OurCity/Scripts/Maps/ElevationGrid.cs#L104)
- **건물.** 새 코드는 숫자 총수를 얻지 못해도 피처 응답을 조회합니다. 투영한 형상의 범위, 중복, 무효 기록, 원형 범위 밖의 건물을 각각 처리합니다. VWorld가 제공한 실제 응답과 건물 정합은 Windows에서 확인해야 합니다. [OnlineBuildings.cs](../Assets/OurCity/Scripts/Maps/OnlineBuildings.cs) · [Footprints.cs](../Assets/OurCity/Scripts/Maps/Footprints.cs#L246)
- **미리보기와 저장.** 지형과 건물 메시를 받은 뒤 카메라를 프레이밍하고 미리보기를 엽니다. 저장은 별도 단계에서 스냅샷을 작성합니다. 현재 로그로는 미리보기나 저장 단계에 도달했는지 알 수 없습니다. [CityWorkspace.cs](../Assets/OurCity/Scripts/Maps/CityWorkspace.cs#L158) · [MapStore.cs](../Assets/OurCity/Scripts/Maps/MapStore.cs#L119)

## 검증과 재시험 빌드

Unity 6.4 배치 빌드가 성공했습니다. 기존 릴리스를 보존하고 `Builds/Diagnosis-283b737/SkyDeliverySimulator.exe`에 별도 Windows 패키지를 생성했습니다. EXE와 UnityPlayer.dll의 x64 형식, 관리 DLL의 수정 후 미리보기 문구를 확인했습니다. 앱 소스 변경은 없었습니다.

실제 WFS 파서와 지형 코드를 격리한 오프라인 검사 5건이 통과했습니다. 합성 응답으로 **총수 누락 후 피처 조회**, **확정된 0건**, **잘못된 피처 옆 정상 피처 보존**, **잘린 XML에서 앞선 정상 피처 보존**을 확인했습니다. 높이 32 m의 핀과 주변 12 m·65 m 표고는 각각 로컬 **0·−20·+33 m** 정점이 됐습니다. 실시간 API 응답과 Windows 화면 결과는 모두 보류 상태입니다.

확인용 빌드를 다시 만들려면 저장소에서 아래 명령을 실행합니다. 출력 폴더 이름을 매번 새 이름으로 지정하세요. [Unity 배치 빌드 옵션](https://docs.unity3d.com/6000.4/Documentation/Manual/EditorCommandLineArguments.html)

```powershell
$project = (Resolve-Path .).Path
$out = Join-Path $project 'Builds\Diagnosis-283b737-rebuild'
if (Test-Path -LiteralPath $out) { throw 'Choose a new build folder.' }
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.4.4f1\Editor\Unity.exe'
& $unity -batchmode -nographics -quit -projectPath $project -buildTarget Win64 `
    -buildWindows64Player (Join-Path $out 'SkyDeliverySimulator.exe') `
    -logFile (Join-Path $project 'Logs\diagnosis-283b737-rebuild.log') | Out-Null
if ($LASTEXITCODE) { throw "Unity build failed: $LASTEXITCODE" }
```

## Windows 수동 확인

새 확인용 EXE에서 **Create Map → Online Map**을 열고 부천시청 부근의 공개 위치에 핀을 둡니다. 반경 **500 m**로 **Generate Preview**를 한 번 누르세요. 실패하면 클릭 직후 마지막으로 보인 단계 또는 화면 오류 문구를 기록하고, 아래 로그에서 마지막 `[CityMaps WFS]`, 표고 오류 또는 예외 주변 5~10줄을 함께 보내 주세요. 관련 줄이 없으면 화면 문구와 발생 시각만 있으면 됩니다. 공유할 때 키, 전체 URL, 주소와 개인 경로를 가려 주세요.

`%USERPROFILE%\AppData\LocalLow\DefaultCompany\SkyDeliverySimulator\Player.log`

부천에서 미리보기와 저장·재열기까지 작동하면 나머지 세 곳도 같은 500 m로 확인합니다. 지형만 표시되면 **Partial**로 기록합니다. 건물 재현은 건물이 기대되는 위치에서 표시와 정합을 확인해야 합니다. 아래 시험은 각 위치의 결과만 보여 줍니다.

| 공개 확인 위치 | 미리보기 상태·경과 시간 | 건물 정합·건물 수·제외 수 | 상대 최저·최고 높이 | 저장·재열기 |
| --- | --- | --- | --- | --- |
| 부천시청 부근 | 보류 | 보류 | 보류 | 보류 |
| 서울 명동 밀집 지역 | 보류 | 보류 | 보류 | 보류 |
| 인천 송도 | 보류 | 보류 | 보류 | 보류 |
| 부산 감천동 경사지 | 보류 | 보류 | 보류 | 보류 |
