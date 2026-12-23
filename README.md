# Our City Delivery Drone Simulator

The Windows player opens the saved-map library. Pick a Korean address or point on the online map, import local city files, or open a saved snapshot. Place flight points and dispatch groups of drones on looping routes. The original one-way flight across the synthetic neighborhood remains available in the Unity Editor.

## Open and play

1. Add this repository's root folder in Unity Hub and open it with **Unity 6000.4.4f1** (revision `360f97ecca93`). This was the installed project editor with Windows standalone support. Unity 6.7 LTS was unavailable in the build environment. The project uses **URP 17.4.0**, **Input System 1.19.0** and **Input System Package (New)**. The map workspace uses UI Toolkit and the demo toolbar uses uGUI with `InputSystemUIInputModule`.
2. Allow Unity to restore the packages and import the assets.
3. Open `Assets/OurCity/Scenes/NeighborhoodDemo.unity`, then press **Play**. All assets and scene references are saved; no setup or generator run is needed.
4. Watch the drone pause for 1.5 seconds, climb to 8 m above the higher pad, cross the 30 m gap at 4 m/s, and descend at 2 m/s. The default mission takes 17 seconds including the pause. Stop and start Play to reset to A.

| View | Camera controls |
| --- | --- |
| Free | A/D strafe, W/S rise and descend in world space, Q/E move backward and forward along the viewing direction. Hold the right mouse button and drag to look around. |
| Top-down | W/S pan toward +Z/−Z and A/D toward −X/+X, at a fixed height. |

Press **T** or use the third toolbar button to glide between the overhead map and the previous free-camera pose. The first button pauses or resumes the mission (Play after touchdown starts a fresh trip). **Reset** returns the drone to A and waits for Play. The camera stays usable while paused. The mission starts automatically on entering Play Mode.

The demo is the only enabled desktop build scene. The original template sample scene and rendering/input settings are retained separately. Unused template AI Assistant, Inference and editor Pipeline packages were removed to avoid bundling ML shaders and tools into this milestone. No external asset downloads, account, map service, or scene wiring are needed beyond normal Unity package restoration.

## City maps in the Windows app

### Windows 온라인 지도 수동 테스트

탐색기에서 `Builds/Windows-x64/SkyDeliverySimulator.exe`를 실행합니다. 다른 PC로 옮길 때는 `Windows-x64` 폴더 전체를 복사합니다. Windows 로그는 `%USERPROFILE%\AppData\LocalLow\DefaultCompany\SkyDeliverySimulator\Player.log`에 있습니다.

**Saved Maps** 상단 또는 지도 화면의 **Menu**에서 **Toggle Fullscreen**을 누르면 현재 모니터를 채웁니다. 다시 누르면 1024 × 768 창으로 돌아갑니다.

1. **Saved Maps → Settings → Map Providers**에서 Geoapify 프로젝트의 **Forward Geocoding / Map Tiles** 키와 VWorld **GIS건물통합WFS조회** 서비스에 접근할 수 있는 키를 입력합니다. Geoapify 키는 브라우저 출처 헤더 없이 요청하는 Windows 앱에서 사용할 수 있어야 합니다. VWorld 키에 등록 도메인이 필요한 경우 발급 시 등록한 값 그대로 **VWorld registered domain**에 넣고 **Save Settings**를 누릅니다. 키는 현재 Windows 사용자의 Unity PlayerPrefs에 로컬로 저장됩니다. [Geoapify 설정](https://myprojects.geoapify.com/) · [VWorld 서비스 안내](https://www.vworld.kr/dtna/dtna_apiSvcFc_s001.do?apiNum=76)
2. **Create Map → Online Map**에서 `서울특별시 중구 세종대로 110`처럼 도로명과 건물 번호를 입력하고 **Search Address**를 누릅니다. 결과에서 주소를 고르면 핀과 반경이 표시되는지 확인합니다. 다른 위치를 클릭해 핀을 옮기고, 드래그와 줌이 위치 선택과 구분되는지도 확인합니다.
3. **Generate Preview**를 눌러 지형, 건물, 중심·반경, 건물 수, 추정 높이, 제외 건물 수, 표고 범위 및 출처를 확인합니다. 사용자 지도 날짜와 출처 날짜, 조회 시각을 구분해 표시하는지도 확인합니다. **Save Map** 후 목록에서 **Open**을 누릅니다. 새 지도에 비행점·드론이 없고 탑다운 및 자유 카메라를 전환할 수 있어야 합니다.
4. **Add Flight Point**로 건물 밖에 두 점을 놓고 `Bakery`와 `School`로 이름을 적용합니다. Bakery의 **Purpose**를 비워 둔 채 **Add Group**에서 `Bakery, School, Bakery` 경로를 설정합니다. **Play**로 비행을 확인하고 **Menu → Save Flight Points and Exit**를 누릅니다. 앱을 종료하고 네트워크를 끈 뒤 다시 열어 지도와 저장한 경로를 확인합니다.
5. 온라인 미리보기 생성 중 **Cancel**을 누르거나 네트워크 연결을 끊어 실패 메시지를 확인합니다. 목록에 미완성 지도가 생기지 않아야 합니다. 연결을 복구하고 같은 핀에서 다시 생성한 지도는 이전 저장본과 별도로 표시되어야 합니다. **Create Map → Import Local Files**로 기존 CSV/ASC 가져오기도 확인합니다.

| 확인 항목 | 결과 / 메모 |
| --- | --- |
| 주소 후보와 지도 클릭 | |
| 지형·건물과 3D 미리보기 | |
| 드론 경로와 오프라인 재열기 | |
| 실패·취소 후 재시도 / 로컬 파일 가져오기 | |

### Windows 한국 지도 생성 수동 테스트

1. 부천에서 문제가 있었던 핀을 다시 선택하고 반경 500 m로 **Generate Preview**를 누릅니다. WFS 총수 정보가 없어도 미리보기가 열려야 합니다. 건물 위치를 2D 지도와 비교하고, 총수를 확인할 수 없는 경우 **Partial** 표시를 확인합니다.
2. 건물이 밀집한 지역에서 반경 1,000 m와 2,000 m를 각각 시도합니다. 중복 건물이 보이는지, 누락·응답 한도가 있으면 미확인 구역 수와 설명이 표시되는지 확인합니다. 처리 중 **Cancel**을 누르면 저장되지 않고 같은 핀과 반경으로 재시도할 수 있어야 합니다.
3. 주변에 낮은 곳과 높은 곳이 있는 경사지에 핀을 둡니다. 핀의 지면은 로컬 0 m이고, 지도 상세의 최저·최고 높이에 각각 음수와 양수가 표시되어야 합니다. 탑다운과 자유 카메라에서 지형 굴곡과 건물 바닥을 확인합니다.
4. VWorld 요청이 실패하면 지형 미리보기와 **Partial** 경고가 표시되어야 합니다. **Save Map → Save Partial Map**으로 확인한 뒤 다시 열어 경고와 높이 범위를 확인합니다. 표고 타일을 받을 수 없으면 **Failed**가 표시되고 핀과 반경이 유지되어야 합니다. 이전 저장 지도 하나도 열어 보세요. 기존 지형은 표시되고 데이터 상태는 **Coverage not assessed**로 남아야 합니다.

### Windows 지도 진행과 키보드 확인

테스트 빌드 식별자는 `MapProgress-20261223.1`입니다. 아래 Windows 확인은 모두 보류 상태입니다.

1. 이전과 같은 공개 핀에 반경 **500 m**를 설정하고 **Generate Preview**를 누릅니다. 진행 표시가 바로 나타나는지, 경과 시간과 단계가 바뀌는지 확인합니다. 한 번 취소한 뒤 재시도하고 가장 오래 걸린 단계와 **Partial**의 실제 사유를 기록합니다.
2. 낮은 창에서 **Save Map**을 눌러 **Save Partial Map**과 **Cancel Save**가 바로 보이는지 확인합니다. 한 번 취소해 미리보기가 남는지 확인한 뒤, 다시 열어 저장을 두 번 클릭합니다. **Saving map…**이 표시되고 목록에 항목 하나만 생겨야 합니다. 저장본을 열어 건물, 음수·양수 상대 높이, 경고를 비교합니다. **Verified** 미리보기가 있으면 확인 창 없이 저장되는 흐름도 확인합니다.
3. 검색창 클릭 또는 Tab으로 텍스트를 입력합니다. 검색 결과 선택, Escape, 지도 클릭, **T** 시점 전환과 WASD를 10회 반복합니다. 검색을 닫기만 한 지도 클릭으로 점을 만들거나 선택하는지 확인합니다. 두 뷰에서 `=`, `Shift+=`, `-`, 숫자패드 `+`/`-`와 휠을 확인합니다. 텍스트나 숫자 필드를 편집하는 동안 카메라가 움직이지 않아야 합니다.
4. 공유할 때는 `%USERPROFILE%\AppData\LocalLow\DefaultCompany\SkyDeliverySimulator\Player.log`의 `[CityMapAttempt]`로 시작하는 줄 중 해당 생성·저장 시도만 복사합니다. `stages_ms`는 처리 단계별 시간이고, `confirmation_ms`는 저장 결정을 기다린 시간입니다. 확인한 화면 문구와 빌드 식별자를 함께 적어 주세요.

### Online data contract

- Geoapify address search applies the South Korea country filter. Geoapify OSM Bright raster tiles are for pin placement. The app credits Geoapify, OpenMapTiles and OpenStreetMap on the 2D view. [Search API](https://apidocs.geoapify.com/docs/geocoding/forward-geocoding/) · [Tile API and attribution](https://apidocs.geoapify.com/docs/maps/map-tiles/)
- The official VWorld GIS Building WFS uses `/ned/wfs/getBldgisSpceWFS`, `dt_d010`, `ag_geom`, and `hg` in meters. The EPSG:4326 bounding box is latitude/longitude and the documented GML2 geometry uses longitude/latitude. The service documents a 1,000-feature response limit. The app checks numeric hits against returned records and subdivides capped boxes. If hits metadata is unusable, it reads the results directly and preserves usable records. Missing totals, unresolved boxes and rejected geometry can result in **Partial** coverage. [VWorld WFS contract](https://www.vworld.kr/dtna/dtna_apiSvcFc_s001.do?apiNum=76) · [MOLIT dataset and license](https://www.data.go.kr/data/15123970/openapi.do)
- Mapzen Terrarium z14 supplies raw elevation pixels from AWS. The app uses adjacent tiles for bilinear interpolation onto an EPSG:5179 grid with 10 m sample spacing. Source resolution and accuracy vary by location. Missing elevation stops generation. The mesh and building bases use the pin's ground elevation as the local vertical origin. [Mapzen on AWS](https://registry.opendata.aws/terrain-tiles/) · [Terrarium format](https://github.com/tilezen/joerd/blob/master/docs/formats.md)
- **Verified** means the preview passed the implemented coverage checks. These checks cannot establish real-world obstacle completeness. **Partial** maps can be inspected and require explicit confirmation before saving. Their warning appears again on reopening. Earlier snapshots have no coverage assessment.
- Provider data is fetched at preview time. Source dates stay **unknown** when absent from responses. Saved snapshots contain processed geometry and map-local flight data. Keep source attribution when sharing snapshots under the applicable dataset terms. The map reference tiles and credentials are absent from the snapshots.

### Windows 수동 인수 테스트

이 PC의 프로젝트 루트는 `C:\Users\yjjin\SkyDeliverySimulator`입니다. Unity Hub에서 이 폴더를 열고 `Assets/OurCity/Scenes/NeighborhoodDemo.unity`를 실행합니다. 앱 재시작 검사는 같은 프로젝트로 빌드한 Windows 플레이어에서 진행합니다.

1. 이 버전의 Windows 플레이어를 빌드·실행합니다. **Saved Maps**가 먼저 열리는지 확인하고 **Exit App**을 누릅니다. 다시 실행해 **Create Map → Import Local Files**에서 샘플을 가져옵니다. 새 지도에서 점·그룹·드론이 비어 있고 **Menu → Map Details**에 기존 메타데이터가 표시되어야 합니다.
2. 자유 시점에서 **Add Flight Point**를 누릅니다. 강조 표시가 유지되고 위에서 보는 시점으로 고정되며 WASD와 휠은 동작해야 합니다. 지도 바깥, 툴바, 기존 마커 위를 클릭해도 점이 추가되지 않는지 확인합니다. 점 두 개를 배치하고 도구를 끕니다. 검색에 이름 일부를 대소문자를 바꿔 입력한 뒤 결과를 선택하면 현재 시점 모드로 해당 점에 초점을 맞춰야 합니다.
3. 탑다운에서 키보드 `Shift+=`와 `-`, 숫자패드 `+`와 `-`, 마우스 휠로 확대·축소합니다. 키 한 번에 한 단계만 동작하는지 확인합니다. 자유 카메라에서는 같은 키로 시선 방향을 따라 앞뒤로 이동합니다. 검색창, 좌표, **Purpose** 입력란에 부호를 입력할 때는 카메라가 움직이지 않아야 합니다.
4. 마커를 클릭해 **Flight Point Details**를 엽니다. **X**는 중심 기준 동쪽, **Y**는 중심 기준 북쪽, **Z**는 현지 지면 기준 높이입니다. 음수 X나 Y를 넣고 **Apply Position**을 누른 뒤, 지도 밖 좌표나 음수 Z가 기존 위치를 유지한 채 거절되는지 확인합니다. 지붕 경계값은 `ground.asc` 사본의 표고를 모두 100으로 설정한 뒤 서쪽 홀 내부로 옮겨 확인합니다. **Apply Position** 후 Z 21 m는 **Blocked**, 22 m는 **Active**여야 합니다.
5. 평탄화하지 않은 샘플 지도에서 탑다운 마커를 경사지로 드래그합니다. 미리보기 위치에 놓으면 X/Y만 바뀌고 Z는 유지되어야 합니다. 지도 밖에 놓거나 드래그 중 **Esc**를 누르거나 시점을 전환하면 기존 위치로 돌아와야 합니다. 자유 카메라와 점 추가 중에는 드래그로 위치를 바꿀 수 없어야 합니다. 두 카메라 모드에서 고정된 Z의 마커가 확대·축소해도 화면에서 같은 크기인지 확인합니다. Z가 높은 점은 더 크게 표시되어야 합니다.
6. 지붕 밖의 두 점을 `Bakery`와 `School`로 지정하고 **Apply Name**으로 적용합니다. `school` 같은 중복 이름과 열린 경로 `Bakery, School`이 거절되어야 합니다. Bakery의 목적은 비워 두고 그룹에 드론 3대와 `Bakery, School, Bakery`를 설정합니다. **Play** 후 0·5·10초 출발과 반복 순회를 확인합니다. 실행·일시정지 중에는 줌을 사용할 수 있고, 위치·목적·색상 편집과 드래그는 **Reset** 후 다시 가능해야 합니다.
7. 점 하나에 **Purpose**와 **Color**를 지정하고 다른 점에서 **Reuse Purpose**를 사용합니다. 선택 테두리와 차단·비활성 기호를 확인합니다. **Menu → Save Flight Points and Exit** 후 다시 열어 새 점의 위치·목적·색상과 경로 순서가 복원되는지 확인합니다. 업데이트 전 `flight.json`이 있는 지도에서도 기존 위치·그룹·경로가 유지되고 W/S/R/C가 편집 가능한 목적과 기본 색상으로 표시되는지 확인합니다. 해당 지도를 저장하고 한 번 더 엽니다.

Launch the Windows player to open **Saved Maps**. In the Unity Editor, open NeighborhoodDemo and choose **Saved Maps** from the demo toolbar. For a first import:

1. Choose **Create Map → Import Local Files → Use synthetic sample files and center**. This selects the two files shipped in `Assets/StreamingAssets/SyntheticCity/` and fills their provenance. In a player, these files are under `SkyDeliverySimulator_Data/StreamingAssets/SyntheticCity/`.
2. Enter `우리동네123`, set the creation date to `2026-12-08`, and keep the 500 m radius. The default creation date for a new draft is the computer's local date.
3. Choose **Review map**. Check the file names, center, radius and both source records. **Back** returns to the draft. **Confirm and Create** generates the terrain and buildings and saves the map. An import error returns you to the filled draft.
4. The map opens facing north from above. Use **WASD** to pan and the **mouse wheel**, **Shift+=** / **−**, or numpad **+** / **−** to zoom. **T** or the view button switches to perspective. Use **A/D** to strafe, **W/S** to rise/descend, **Q/E** to move backward/forward, and **right-drag** to look. In Free Camera, the zoom keys move along the viewing direction. The keyboard shortcuts pause when a text field has focus. **Menu → Map Details** displays the elevation reference and layer metadata.
5. In **Saved Maps**, use **Open**, **Rename** or **Delete**. Only the display name is editable. Deletion asks for confirmation and identifies the map by name.

### Prepare local files in QGIS

Use **EPSG:5179 (Korea 2000 / Unified CS)** throughout. Enter easting first and northing second, in meters. CSV and ASCII Grid carry no reliable embedded CRS for this importer. Reproject the data in QGIS and check that both layers overlap at the entered center.

- **Buildings.** Load the SHP and its sidecar files. Check the source layer CRS and run **Check validity**. Repair invalid polygons and inspect the results. Clip to the neighborhood with a margin. Use Field Calculator to prepare a field named `height_m` with above-ground building height in meters. Use the literal `unknown` for missing values (a text field can contain both numbers and this marker). Use the building register as a height reference only when you can match the exact building. [MOLIT Integrated GIS Building Information](https://www.data.go.kr/data/15083092/fileData.do) · [Building register](https://www.data.go.kr/data/15134735/openapi.do)
- Right-click the building layer and choose **Export → Save Features As…**. Select **Comma Separated Value [CSV]**, **UTF-8**, CRS **EPSG:5179**, comma separator and the geometry option **AS_WKT**. Export 2D geometry, keep the field name `height_m`, and check that the output has a `WKT` header. Retain one physical line per building, quoting WKT with double quotes. Additional columns are allowed. Supported shapes include concave polygons, disjoint multipolygon parts and strictly interior, disjoint holes. Split parts that touch before exporting. [QGIS layer export](https://docs.qgis.org/testing/en/docs/user_manual/managing_data_source/create_layers.html)
- **Elevation.** Load the DEM. Verify that the source elevations use meters. Run **Processing → GDAL → Warp (reproject)** with target CRS **EPSG:5179**, bilinear resampling for continuous elevations, and a square target cell size appropriate to the source resolution. Clip to the center ± radius with at least one extra cell on each side. Use **GDAL → Translate (convert format)** to export the elevation band as **Arc/Info ASCII Grid (AAIGrid)** with a `.asc` extension. Keep the NoData value and check for gaps in the chosen disk. [NGII Digital Elevation Model](https://www.data.go.kr/data/15059920/fileData.do) · [QGIS raster reprojection](https://docs.qgis.org/testing/en/docs/user_manual/processing_algs/gdal/rasterprojections.html)
- ASCII Grid uses `ncols`, `nrows`, `cellsize`, matched `xllcorner/yllcorner` or `xllcenter/yllcenter`, and optional `NODATA_value` (default −9999). Rows run north to south. Each row must contain exactly `ncols` finite, space-separated values. Clip large rasters before import (32 million cells maximum).
- Browse to the two files, enter the numeric center, and choose a radius of **500, 1,000 or 2,000 m**. Record each layer's source name, URL if available, dataset/file name, source reference date (`YYYY-MM-DD` or `unknown`), and applicable attribution. The importer records the actual import timestamp separately from the editable map creation date.

### Synthetic survey and geometry conventions

The fixture is entirely synthetic. Its center is **E 1,000,000 / N 2,000,000**. The 13 × 13 grid has 100 m cell spacing and 100 m center elevation. At local east offset x and north offset z its elevation is `100 + 0.01x + 0.02z` meters. Local Unity coordinates are `(easting − centerE, elevation − centerElevation, northing − centerN)`. One unit equals one meter. The terrain mesh samples bilinear elevation on a disk, with 48–512 intervals across the diameter according to DEM resolution.

| Sample feature | Expected at 500 m |
| --- | --- |
| West hall | 40 × 40 m, centered 100 m west. Height 20 m, roof at local Y = 19.6 m. |
| East courtyard | 80 × 60 m, centered 100 m east. Height 45 m, roof at Y = 47 m. The open courtyard is 20 × 20 m. Hall and courtyard centers are 200 m apart. |
| North annexes | One building record with two parts, one L-shaped. Unknown height gives both parts a 10 m visual fallback. |
| Boundary crossing | Spans 490–510 m east and is excluded. The saved map reports three buildings and one unknown height. |

The importer keeps an entire building when every exterior vertex of every part is inside or on the circle. It omits a record that crosses the boundary. Each part has a flat roof at the highest footprint vertex elevation plus its height. Walls start at the sampled elevation of each vertex. Terrain outside the circular perimeter is omitted.

### Local map storage

Each map has a generated ID and a folder under `Application.persistentDataPath/CityMaps`. With the current Windows project settings this is `%USERPROFILE%/AppData/LocalLow/DefaultCompany/SkyDeliverySimulator/CityMaps/<id>/`. The JSON manifest holds provenance, coordinates, transform, center elevation reference and counts. The binary mesh holds terrain and buildings, so the map can reopen after moving the original inputs. New maps also retain footprint rings and estimated-roof flags. Older maps use their saved roof triangles for clearance and can report estimated heights at map level.

**Menu → Save Flight Points and Exit** atomically saves `flight.json` with the point and group definitions. Routes store point IDs and display the current names. A map without this file starts with no points. A run schedules one drone per group immediately, then one every five simulated seconds. Drones fly directly between stops at 20 m/s and repeat the loop. Point clearance applies at the stops. Delete removes the selected map's generated files, including its saved flight definitions.

In Flight Point Details, **X** maps to Unity X and **Y** maps to Unity Z. **Z** adds a whole number of meters to the sampled ground to obtain Unity Y. Saved coordinates retain the same convention used by earlier builds. Older flight files open with editable labels for their W/S/R/C purposes and the default Mint color. Saving writes version 2 with the same point IDs and route order. Purpose is optional for every point, including group owners.

## Files and conventions

| Location | Purpose |
| --- | --- |
| `Assets/OurCity/Scenes/NeighborhoodDemo.unity` | Saved playable neighborhood, mission references, camera and lighting |
| `Assets/OurCity/Prefabs/Drone.prefab` | Reusable visual vehicle; no scene references or movement controller |
| `Assets/OurCity/Prefabs/Building.prefab` | Static building with editable footprint and height |
| `Assets/OurCity/Prefabs/Tree.prefab` | Static trunk and crown with approximate colliders |
| `Assets/OurCity/Materials/` | Original URP/Lit materials |
| `Assets/OurCity/Scripts/Flight/` | Time-driven flight model and scene-owned mission component |
| `Assets/OurCity/Scripts/Camera/` | New Input System free camera |
| `Assets/OurCity/Scripts/Environment/` | Building dimensions and grounded volume |
| `Assets/OurCity/Editor/` | Explicit scene/prefab regeneration and Windows build commands |
| `Assets/OurCity/Tests/` | Edit Mode and Play Mode acceptance tests |
| `Packages/`, `ProjectSettings/` | Package lock, retained rendering pipeline, input and editor settings |

Distances are meters, time is seconds, and Y is up. Ground is Y = 0. Each pad has a child **Ground Contact Anchor** exactly on its top surface (default Y = 0.2) and a static mesh collider matching the cylinder. The drone root is its ground-contact pivot: the bottom of its skids is local Y = 0. Only `DroneMission` moves that root; there is no Rigidbody or competing movement authority. Colliders are omitted from the visual vehicle because collision response is outside this preset mission.

The building root is its base center. `BuildingDimensions` scales and offsets the child cube so its base stays at ground and its BoxCollider matches the occupied volume. Edit **Footprint** (X/Z) and **Height** in the Inspector, leaving the root scale at one. The tree root is the trunk base; a box approximates the trunk and a sphere approximates the crown. These scenery roots and their geometry are static. Route-clearance tests use a conservative vehicle envelope; this milestone does not plan around newly placed obstacles.

To change endpoints, move the **Pad A / Pad B parent objects** before Play. The mission stores their anchor Transforms as serialized data and snapshots their positions on start. Set **Cruise Height**, **Horizontal Speed**, **Vertical Speed** and **Departure Delay** on **Preset Mission**. Set movement speed and look sensitivity on **Free Camera**. Select the mission in Scene view to see its route gizmo. Avoid zero/negative speeds. Moving a pad during flight does not retarget a running mission.

`FlightPlan` owns the demo's five phases and clamps each leg to its target, carrying remaining time across phase boundaries. `DroneMission` supplies scene inputs and writes the demo vehicle position. The map simulator instantiates the same drone visual for each scheduled departure. `FreeCamera` has no mission reference.

## Verification and developer commands

Run **Window > General > Test Runner > EditMode > Run All**, then **PlayMode > Run All**. Tests cover unequal pad heights, phase geometry, several simulation step sizes, overshoot, serialized references, missing scripts/materials, clear route volume, an actual saved-scene flight, three simulation seconds stationary after landing, camera-transform independence and scene reload reset. Camera tests inject Input System keyboard/mouse events and simulate the focus callback; physical input and real OS focus changes remain interactive checks.

First-flight baseline, before the toolbar update, verified on **2026-12-07** using Unity 6000.4.4f1: **6/6 Edit Mode tests and 2/2 Play Mode tests passed**. The default saved-scene mission completes at B and resets on reload; the camera responds to input independently. The input test temporarily routes input to the hidden batch Game view and restores the original settings afterward.

The **Windows x64 Development player build succeeded** and the player launched. The interactive visual check was stopped with Escape, so visual appearance, physical right-drag input and real OS focus transitions remain manual checks. The build is generated locally, not stored in Git.

PowerShell batch commands, from the repository root (change the editor path if necessary):

```powershell
$editor = 'C:\Program Files\Unity\Hub\Editor\6000.4.4f1\Editor\Unity.exe'
$project = (Get-Location).Path
New-Item -ItemType Directory -Path Logs,TestResults -Force | Out-Null
& $editor -batchmode -nographics -projectPath $project -runTests -testPlatform EditMode -testResults "$project/TestResults/editmode.xml" -logFile "$project/Logs/editmode.log"
& $editor -batchmode -projectPath $project -runTests -testPlatform PlayMode -testResults "$project/TestResults/playmode.xml" -logFile "$project/Logs/playmode.log"
& $editor -batchmode -projectPath $project -executeMethod OurCity.Editor.DemoBuilder.BuildWindows -quit -logFile "$project/Logs/build.log"
```

Run one editor process at a time. On Windows, wait for Unity to exit before the next command. Test runs omit `-quit` so the test runner can finish and exit itself. Build output goes to ignored `Builds/Windows-x64/`. Logs and XML test output are local and ignored.

**Our City > Rebuild Demo Assets** regenerates the included scene, three prefabs and named materials with the defaults above. It replaces those generated assets, so save custom scene/prefab changes elsewhere first. It never runs on import. For a batch rebuild, use `-executeMethod OurCity.Editor.DemoBuilder.Generate -quit`.

## Assets and scope

All new neighborhood and drone visuals are Unity primitives with original colors and geometric A/B labels. No fonts, third-party models or research datasets were added. Existing Unity template assets and package dependencies are retained under their existing terms. No repository license has been selected; the owner can choose the public-release license. This synthetic demo makes no research, collision-avoidance or fleet-performance claim.
