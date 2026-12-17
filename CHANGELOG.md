# Changelog

## 2026-12-17

- Added keyboard zoom using the main keyboard and numpad. Top-Down View shares the wheel limits. Free Camera moves in bounded steps along the viewing direction.
- Added **Apply Position** to Flight Point Details for signed east X and north Y offsets and whole-meter Z height above terrain. Valid moves resample the ground and check building clearance.
- Added top-down marker dragging with a preview, drop validation, and cancellation. A move preserves the point ID, height above terrain, group, and route references.
- Sized markers by height above ground in screen pixels. Selected, blocked, and disabled indicators remain visible alongside the chosen color.
- Added optional purpose labels, reuse from other points on the map, and a per-point color palette. Any point can own a closed-loop group. Earlier flight files retain their coordinates, IDs, groups, and route order. Their W/S/R/C values become editable labels with the default Mint color.
- Included the Windows **Toggle Fullscreen** control from the preceding local update.

### Verification

- Focused source and whitespace checks passed. Unity 6000.4.4f1 completed batch compilation, asset import, and Windows x64 packaging.
- Manual testing remains pending for zoom and text focus, point edits, drag and cancellation, marker sizing, group routing, and reopening both generations of saved flight data. [Manual test instructions](README.md#windows-수동-인수-테스트)
