# Our City Delivery Drone Simulator

The first milestone is one automatic, one-way flight across a synthetic neighborhood: a drone waits on blue pad A, takes off vertically, cruises to orange pad B, lands vertically, and stays there. A free camera works independently throughout the mission.

## Open and play

1. Add this repository's root folder in Unity Hub and open it with **Unity 6000.4.4f1** (revision `360f97ecca93`). This is the exact editor version of the existing project, retained rather than migrated. The project uses **URP 17.4.0** and **Input System 1.19.0**, with both input backends enabled. Flight controls and the demo toolbar use the Input System. The runtime map form uses IMGUI keyboard and pointer events.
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

### Windows 수동 인수 테스트

이 PC의 프로젝트 루트는 `C:\Users\yjjin\SkyDeliverySimulator`입니다. Unity Hub에서 이 폴더를 열고 `Assets/OurCity/Scenes/NeighborhoodDemo.unity`를 실행합니다. 앱 재시작 검사는 같은 프로젝트로 빌드한 Windows 플레이어에서 진행합니다.

1. 두 샘플 입력을 임시 폴더에 복사합니다. **Saved Maps → Create Map**에서 샘플 버튼으로 중심과 출처를 채운 뒤 복사한 CSV와 ASC를 선택합니다. 파일 변경 시 출처 입력란을 다시 확인합니다. 이름은 `우리동네123`, 날짜는 `2026-12-08`, 반경은 500 m로 지정합니다.
2. **Review map → Back**에서 초안 값이 유지되는지 확인합니다. 저장하지 않고 목록으로 나가 새 지도가 없는지 확인한 뒤 같은 값으로 다시 작성하고 **Confirm and Create**를 누릅니다.
3. 지도 상세에서 중심 E 1000000 / N 2000000, 중심 표고 100 m, 건물 3개, 높이 미상 1개와 두 출처를 확인합니다. 아래 표의 건물 간 거리와 안뜰을 대조하고, WASD·휠·T·우클릭 드래그로 두 시점을 왕복합니다.
4. 비교용 지도를 하나 더 만듭니다. 플레이어를 완전히 종료하고 임시 입력 파일 두 개를 다른 폴더로 옮긴 뒤 재실행합니다. 첫 지도를 열고 이름을 바꾼 다음 날짜·중심·반경·출처와 형상이 그대로인지 확인합니다.
5. 새 초안에서 WKT가 잘못된 CSV 사본으로 생성을 시도합니다. 정상 CSV로 복구한 뒤 샘플 DEM으로 반경 2,000 m를 선택해 범위 부족도 확인합니다. 각각 오류가 표시되고 초안이 유지되며 저장 목록에 실패 항목이 생기지 않아야 합니다.
6. 첫 지도 삭제를 취소한 뒤 다시 삭제하고 확정합니다. 비교용 지도는 열리고 옮겨 둔 입력 파일도 남아 있어야 합니다. **Return to flight**로 돌아가 드론이 B에 착륙하는지 확인합니다.

Launch the Windows player or play the NeighborhoodDemo scene, then choose **Saved Maps** on the flight toolbar. **Return to flight** takes you back to the same demo. For a first import:

1. Choose **Create Map → Use synthetic sample files and center**. This selects the two files shipped in `Assets/StreamingAssets/SyntheticCity/` and fills their provenance. In a player, these files are under `SkyDeliverySimulator_Data/StreamingAssets/SyntheticCity/`.
2. Enter `우리동네123`, set the creation date to `2026-12-08`, and keep the 500 m radius. The default creation date for a new draft is the computer's local date.
3. Choose **Review map**. Check the file names, center, radius and both source records. **Back** returns to the draft. **Confirm and Create** generates the terrain and buildings and saves the map. An import error returns you to the filled draft.
4. The map opens facing north from above. Use **WASD** to pan and the **mouse wheel** to zoom over the map. **T** or the view button switches to perspective. Use **A/D** to strafe, **W/S** to rise/descend, **Q/E** to move backward/forward and **right-drag** to look. Switching back recalls the previous pose in each mode. **Map details** displays the elevation reference and layer metadata.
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

Each map has a generated ID and a folder under `Application.persistentDataPath/CityMaps`. With the current Windows project settings this is `%USERPROFILE%/AppData/LocalLow/DefaultCompany/SkyDeliverySimulator/CityMaps/<id>/`. The JSON manifest holds the two provenance records, coordinates, transform, center elevation reference and counts. The binary mesh holds the generated surface and volumes, so you can move or remove the original inputs and reopen the map after restarting. Creation publishes a completed temporary directory in one move. Rename atomically replaces the manifest. Delete removes the selected ID's generated files. Imported maps are for observation; the first flight runs in its original neighborhood.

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

`FlightPlan` owns the five explicit phases and clamps each leg to its target, carrying remaining time across phase boundaries. `DroneMission` supplies scene inputs and writes the vehicle position. `FreeCamera` has no mission reference. Later route editors can supply anchor positions without changing the vehicle prefab. Fleet scheduling, repeat trips, birds and performance benchmarks are deferred.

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

Run one editor process at a time. On Windows, launching a GUI executable with `&` returns immediately; wait for that Unity process to exit (or use `Start-Process -Wait`) before the next command. Test runs intentionally omit `-quit`, allowing the test runner to finish and exit itself. Build output goes to ignored `Builds/Windows/`. Logs and XML test output are local and ignored.

**Our City > Rebuild Demo Assets** regenerates the included scene, three prefabs and named materials with the defaults above. It replaces those generated assets, so save custom scene/prefab changes elsewhere first. It never runs on import. For a batch rebuild, use `-executeMethod OurCity.Editor.DemoBuilder.Generate -quit`.

## Assets and scope

All new neighborhood and drone visuals are Unity primitives with original colors and geometric A/B labels. No fonts, third-party models or research datasets were added. Existing Unity template assets and package dependencies are retained under their existing terms. No repository license has been selected; the owner can choose the public-release license. This synthetic demo makes no research, collision-avoidance or fleet-performance claim.
