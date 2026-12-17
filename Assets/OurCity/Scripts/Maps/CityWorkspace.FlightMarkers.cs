using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        readonly Dictionary<MapFlightPoint, Label> markers = new Dictionary<MapFlightPoint, Label>();
        MapFlightPoint pressedPoint;
        int markerPointer = -1;
        bool pressedInTopDown, markerMoved;
        Vector2 markerPress, dragPointer, dragOffset;
        Vector3 dragPreview;

        bool CanDragMarker => navigation.IsTopDown && !placing && loops == null;

        Ray FlightMapRay(Vector2 pointer)
        {
            Rect area = root.worldBound;
            return lens.ScreenPointToRay(new Vector2(
                (pointer.x - area.xMin) * Screen.width / area.width,
                Screen.height - (pointer.y - area.yMin) * Screen.height / area.height));
        }

        Vector3 MarkerPlanePosition(Vector2 pointer)
        {
            var ray = FlightMapRay(pointer);
            var plane = new Plane(Vector3.up, new Vector3(0, cityBounds.max.y, 0));
            plane.Raycast(ray, out float distance);
            return ray.GetPoint(distance);
        }

        void AddMarker(MapFlightPoint point)
        {
            var marker = Styled(new Label { focusable = true, tabIndex = 0 }, "marker");
            world.Add(marker);
            markers.Add(point, marker);
            marker.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (placing || markerPointer != -1 || evt.button != 0 ||
                    evt.pointerType != UnityEngine.UIElements.PointerType.mouse) return;
                marker.Focus();
                pressedPoint = point;
                markerPointer = evt.pointerId;
                markerPress = evt.position;
                pressedInTopDown = navigation.IsTopDown;
                if (CanDragMarker)
                {
                    Vector3 position = MarkerPlanePosition(markerPress);
                    dragOffset = new Vector2(point.x - position.x, point.z - position.z);
                }
                marker.CapturePointer(markerPointer);
                evt.StopPropagation();
            });
            marker.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (evt.pointerId != markerPointer || pressedPoint != point) return;
                if (!markerMoved && ((Vector2)evt.position - markerPress).sqrMagnitude < 16) return;
                markerMoved = true;
                dragPointer = evt.position;
                evt.StopPropagation();
            });
            marker.RegisterCallback<PointerUpEvent>(evt =>
            {
                if (evt.button != 0 || evt.pointerId != markerPointer || pressedPoint != point) return;
                bool moved = markerMoved || ((Vector2)evt.position - markerPress).sqrMagnitude >= 16;
                bool sameView = pressedInTopDown == navigation.IsTopDown;
                var target = root.panel.Pick(evt.position);
                bool onMap = target == world || (target != null && world.Contains(target));
                bool drop = moved && sameView && onMap && CanDragMarker;
                if (drop) PreviewMarker(evt.position);
                CancelMarkerGesture();
                if (sameView && (drop || (!moved && target == marker)))
                {
                    SelectPoint(point, false);
                    if (drop) Run(() => MovePoint(point, dragPreview.x, dragPreview.z, point.altitude));
                    RefreshInspector();
                }
                evt.StopPropagation();
            });
            marker.RegisterCallback<PointerCaptureOutEvent>(evt =>
            {
                if (evt.pointerId == markerPointer && pressedPoint == point) CancelMarkerGesture();
            });
            marker.RegisterCallback<PointerCancelEvent>(evt =>
            {
                if (evt.pointerId == markerPointer && pressedPoint == point) CancelMarkerGesture();
            });
            marker.RegisterCallback<KeyDownEvent>(evt =>
            {
                if (placing || (evt.keyCode != KeyCode.Return && evt.keyCode != KeyCode.Space)) return;
                SelectPoint(point, false);
                RefreshInspector();
                evt.StopPropagation();
            });
            marker.RegisterCallback<PointerEnterEvent>(_ =>
            {
                markerHint.text = $"{point.name} · {point.Status}\nPurpose · " +
                    (point.purposeLabel.Length == 0 ? "—" : point.purposeLabel) + "\n" + point.clearance;
                markerHint.style.display = DisplayStyle.Flex;
            });
            marker.RegisterCallback<PointerLeaveEvent>(_ => markerHint.style.display = DisplayStyle.None);
        }

        void PreviewMarker(Vector2 pointer)
        {
            dragPreview = MarkerPlanePosition(pointer);
            dragPreview.x += dragOffset.x;
            dragPreview.z += dragOffset.y;
        }

        void CancelMarkerGesture()
        {
            if (pressedPoint == null) return;
            var marker = markers[pressedPoint];
            int pointerId = markerPointer;
            pressedPoint = null;
            markerPointer = -1;
            markerMoved = false;
            if (marker.HasPointerCapture(pointerId)) marker.ReleasePointer(pointerId);
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelMarkerGesture();
        }

        void UpdateMarkers()
        {
            if (pressedPoint != null && (pressedInTopDown != navigation.IsTopDown ||
                Keyboard.current?.escapeKey.wasPressedThisFrame == true))
                CancelMarkerGesture();

            if (markerMoved && pressedInTopDown && CanDragMarker) PreviewMarker(dragPointer);
            float panelUnitsPerPixel = root.worldBound.width / Screen.width;
            foreach (var pair in markers)
            {
                var point = pair.Key;
                var marker = pair.Value;
                var position = point == pressedPoint && markerMoved && CanDragMarker ? dragPreview : point.Position;
                if (navigation.IsTopDown) position.y = cityBounds.max.y;
                var pixel = lens.WorldToScreenPoint(position);
                bool visible = pixel.z >= lens.nearClipPlane && pixel.z <= lens.farClipPlane &&
                    pixel.x >= 0 && pixel.x <= Screen.width && pixel.y >= 0 && pixel.y <= Screen.height;
                // Keep the captured element present while the pointer crosses the viewport edge.
                marker.style.display = visible || point == pressedPoint ? DisplayStyle.Flex : DisplayStyle.None;
                var panel = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(pixel.x, Screen.height - pixel.y));
                float diameter = Mathf.Lerp(24, 48, Mathf.Clamp01(point.altitude / 120f)) * panelUnitsPerPixel;
                marker.style.width = marker.style.height = diameter;
                marker.style.left = panel.x - diameter / 2;
                marker.style.top = panel.y - diameter / 2;
                Color32 fill = point.color switch
                {
                    FlightPointColor.Blue => new Color32(129, 188, 252, 255),
                    FlightPointColor.Gold => new Color32(248, 207, 112, 255),
                    FlightPointColor.Pink => new Color32(247, 162, 188, 255),
                    FlightPointColor.Violet => new Color32(201, 178, 249, 255),
                    _ => new Color32(149, 225, 199, 255)
                };
                marker.style.backgroundColor = (Color)fill;
                marker.text = point.Blocked ? (point.enabled ? "!" : "!−") : point.enabled ? "" : "−";
                marker.EnableInClassList("marker-selected", point == activePoint);
            }
        }
    }
}
