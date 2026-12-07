# Our City Delivery Drone Simulator

The first milestone is one automatic, one-way flight across a synthetic neighborhood: a drone waits on blue pad A, takes off vertically, cruises to orange pad B, lands vertically, and stays there. A free camera works independently throughout the mission.

## Open and play

1. Add this repository's root folder in Unity Hub and open it with **Unity 6000.4.4f1** (revision `360f97ecca93`). This is the exact editor version of the existing project, retained rather than migrated. The project uses **URP 17.4.0** and **Input System 1.19.0**, with the new input backend enabled.
2. Allow Unity to restore the packages and import the assets.
3. Open `Assets/OurCity/Scenes/NeighborhoodDemo.unity`, then press **Play**. All assets and scene references are saved; no setup or generator run is needed.
4. Watch the drone pause for 1.5 seconds, climb to 8 m above the higher pad, cross the 30 m gap at 4 m/s, and descend at 2 m/s. The default mission takes 17 seconds including the pause. Stop and start Play to reset to A.

| View | Camera controls |
| --- | --- |
| Free | A/D strafe, W/S rise and descend in world space, Q/E move backward and forward along the viewing direction. Hold the right mouse button and drag to look around. |
| Top-down | W/S pan toward +Z/−Z and A/D toward −X/+X, at a fixed height. |

Press **T** or use the third toolbar button to glide between the overhead map and the previous free-camera pose. The first button pauses or resumes the mission (Play after touchdown starts a fresh trip). **Reset** returns the drone to A and waits for Play. The camera stays usable while paused. The mission starts automatically on entering Play Mode.

The demo is the only enabled desktop build scene. The original template sample scene and rendering/input settings are retained separately. Unused template AI Assistant, Inference and editor Pipeline packages were removed to avoid bundling ML shaders and tools into this milestone. No external asset downloads, account, map service, or scene wiring are needed beyond normal Unity package restoration.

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

`FlightPlan` owns the five explicit phases and clamps each leg to its target, carrying remaining time across phase boundaries. `DroneMission` supplies scene inputs and writes the vehicle position. `FreeCamera` has no mission reference. Later route editors can supply anchor positions without changing the vehicle prefab. Fleet scheduling, repeat trips, birds, GIS and performance benchmarks are deferred.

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
