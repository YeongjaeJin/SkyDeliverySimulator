using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
        readonly Dictionary<MapFlightPoint, Button> markers = new Dictionary<MapFlightPoint, Button>();
        VisualElement flightSide, flightMenu, searchResults, flightSearch;
        Button playControl, resetControl, viewControl, placeControl;
        Label clockLabel, markerHint;

        void BuildFlightUI()
        {
            world = new VisualElement();
            Fill(world);
            root.Add(world);
            world.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.target != world || evt.button != 0) return;
                if (searchOpen) { CloseSearch(); return; }
                if (!placing) return;
                var pixel = new Vector2(evt.position.x * Screen.width / root.resolvedStyle.width,
                    Screen.height - evt.position.y * Screen.height / root.resolvedStyle.height);
                if (terrain.Raycast(lens.ScreenPointToRay(pixel), out var hit, lens.farClipPlane))
                {
                    var point = flight.Add(hit.point);
                    RefreshClearance(point);
                    AddMarker(point);
                }
            });
            markers.Clear();
            foreach (var point in flight.points) AddMarker(point);

            var bar = Styled(Styled(Row(), "surface"), "toolbar");
            bar.style.paddingBottom = bar.style.paddingTop = 4;
            root.Add(bar);
            playControl = Button(bar, "Play", () => { PlayPause(); RefreshInspector(); });
            resetControl = Button(bar, "Reset", () => { ResetFlight(); RefreshInspector(); });
            viewControl = Button(bar, "", navigation.ToggleView);
            placeControl = Button(bar, "➚ Add Flight Point", () => { TogglePlacement(); RefreshInspector(); });
            placeControl.tooltip = "Click terrain to add a flight point. Click the tool again to finish.";
            var searchField = Field(bar, "", search, value => { search = value; OpenSearch(); });
            searchField.textEdition.placeholder = "Search Flight Points";
            searchField.RegisterCallback<FocusInEvent>(_ => OpenSearch());
            flightSearch = searchField;
            clockLabel = Label(bar, "");
            Spacer(bar);
            Button(bar, "Menu", () =>
            {
                menuOpen = !menuOpen;
                flightMenu.style.display = menuOpen ? DisplayStyle.Flex : DisplayStyle.None;
            });

            flightMenu = Overlay(240, 55, right: 8);
            flightMenu.style.display = DisplayStyle.None;
            Button(flightMenu, "Map Details", () =>
            {
                menuOpen = false;
                flightMenu.style.display = DisplayStyle.None;
                detailsOpen = !detailsOpen;
                var details = root.Q("flight-map-details");
                if (details != null) { details.RemoveFromHierarchy(); return; }
                details = Overlay(385, 65, left: 8, bottom: 8, scroll: true);
                details.name = "flight-map-details";
                Button(details, "Close Details", () => { detailsOpen = false; details.RemoveFromHierarchy(); });
                Metadata(details, selected);
            });
            Button(flightMenu, "Save Flight Points and Exit", SaveAndExit);
            searchResults = Overlay(245, 55, left: 0, scroll: true);
            searchResults.style.maxHeight = 250;
            searchResults.style.display = DisplayStyle.None;
            flightSide = Overlay(330, 65, right: 8, bottom: 8, scroll: true);
            flightSide.SendToBack();
            world.SendToBack();
            markerHint = Label(root, "");
            markerHint.pickingMode = PickingMode.Ignore;
            markerHint.AddToClassList("surface");
            markerHint.style.position = Position.Absolute;
            markerHint.style.top = 65; markerHint.style.left = 8; markerHint.style.maxWidth = 380;
            markerHint.style.display = DisplayStyle.None;
            placeControl.RegisterCallback<PointerEnterEvent>(_ =>
            {
                markerHint.text = placeControl.tooltip;
                markerHint.style.display = DisplayStyle.Flex;
            });
            placeControl.RegisterCallback<PointerLeaveEvent>(_ => markerHint.style.display = DisplayStyle.None);
            errorLabel = Label(root, "");
            errorLabel.AddToClassList("surface");
            errorLabel.AddToClassList("error");
            errorLabel.style.position = Position.Absolute;
            errorLabel.style.left = 8; errorLabel.style.bottom = 8; errorLabel.style.maxWidth = 550;
            SetError(error);
            RefreshInspector();
        }

        VisualElement Overlay(float width, float top, float? left = null, float? right = null,
            float? bottom = null, bool scroll = false)
        {
            VisualElement element = scroll ? new ScrollView() : new VisualElement();
            element.AddToClassList("surface");
            element.style.position = Position.Absolute;
            element.style.width = width;
            element.style.maxWidth = new Length(96, LengthUnit.Percent);
            element.style.top = top;
            if (left.HasValue) element.style.left = left.Value;
            if (right.HasValue) element.style.right = right.Value;
            if (bottom.HasValue) element.style.bottom = bottom.Value;
            root.Add(element);
            return element;
        }

        void LateUpdate()
        {
            if (page != Page.View || world?.panel == null) return;
            playControl.text = playing ? "Pause" : "Play";
            resetControl.SetEnabled(loops != null);
            viewControl.text = navigation.IsTopDown ? "Free camera (T)" : "Top-down (T)";
            viewControl.SetEnabled(!placing);
            placeControl.SetEnabled(loops == null);
            placeControl.EnableInClassList("pressed", placing);
            clockLabel.text = loops == null ? "" : FormattableString.Invariant($"{elapsed:F1} s");
            foreach (var pair in markers)
            {
                var point = pair.Key;
                var position = point.Position;
                if (navigation.IsTopDown) position.y = cityBounds.max.y;
                var pixel = lens.WorldToScreenPoint(position);
                var marker = pair.Value;
                marker.style.display = pixel.z >= lens.nearClipPlane && pixel.z <= lens.farClipPlane &&
                    pixel.x >= 0 && pixel.x <= Screen.width && pixel.y >= 0 && pixel.y <= Screen.height
                    ? DisplayStyle.Flex : DisplayStyle.None;
                var panel = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(pixel.x, Screen.height - pixel.y));
                marker.style.left = panel.x - 15; marker.style.top = panel.y - 14;
                marker.text = point.purpose + (point.Blocked ? "!" : point.enabled ? "" : "−");
                marker.EnableInClassList("marker-selected", point == activePoint);
                marker.EnableInClassList("marker-blocked", point.Blocked);
                marker.EnableInClassList("marker-disabled", !point.enabled && !point.Blocked);
            }
        }

        void AddMarker(MapFlightPoint point)
        {
            var marker = Button(world, "", () =>
            {
                if (placing) return;
                SelectPoint(point, false);
                RefreshInspector();
            });
            marker.AddToClassList("marker");
            marker.RegisterCallback<PointerEnterEvent>(_ =>
            {
                markerHint.text = $"{point.name} · {point.Status}\n{point.clearance}";
                markerHint.style.display = DisplayStyle.Flex;
            });
            marker.RegisterCallback<PointerLeaveEvent>(_ => markerHint.style.display = DisplayStyle.None);
            markers.Add(point, marker);
        }

        void OpenSearch()
        {
            if (searchResults == null) return;
            searchOpen = true;
            searchResults.style.left = flightSearch.worldBound.xMin;
            searchResults.style.top = flightSearch.worldBound.yMax;
            searchResults.style.display = DisplayStyle.Flex;
            searchResults.Clear();
            var matches = flight.points.Where(p => p.name.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(p => p.name, StringComparer.OrdinalIgnoreCase).ToArray();
            if (matches.Length == 0) Label(searchResults, "No matching flight points");
            foreach (var point in matches) Button(searchResults, $"{point.name} · {point.Status}", () =>
            {
                CloseSearch();
                SelectPoint(point, true);
                RefreshInspector();
            });
        }

        void CloseSearch()
        {
            searchOpen = false;
            (root.focusController?.focusedElement as VisualElement)?.Blur();
            searchResults.style.display = DisplayStyle.None;
        }

        void DismissFlightSearch(PointerDownEvent evt)
        {
            if (page != Page.View || !searchOpen || !(evt.target is VisualElement target) ||
                flightSearch.Contains(target) || searchResults.Contains(target) || target == world) return;
            CloseSearch();
        }

        void RefreshInspector()
        {
            var point = activePoint;
            flightSide.Clear();
            flightSide.style.display = point == null || placing ? DisplayStyle.None : DisplayStyle.Flex;
            if (point == null || placing) return;
            var header = Row();
            flightSide.Add(header);
            Label(header, "Flight Point", "section");
            Spacer(header);
            Button(header, "Close", () => { activePoint = null; RefreshInspector(); });
            var edit = new VisualElement();
            flightSide.Add(edit);
            edit.SetEnabled(loops == null);
            var name = Field(edit, "Name", point.nameInput, v => point.nameInput = v);
            var nameError = Label(edit, flight.NameError(point) ?? "");
            name.RegisterValueChangedCallback(_ => nameError.text = flight.NameError(point) ?? "");
            Button(edit, "Apply Name", () => { flight.Rename(point); RefreshInspector(); });
            var altitude = Field(edit, "Altitude (m)", point.altitudeInput, v => point.altitudeInput = v);
            var altitudeError = Label(edit, "");
            var enabled = new Toggle("Enabled") { value = point.enabled };
            edit.Add(enabled);
            var status = Label(flightSide, "");
            var purpose = new DropdownField("Purpose", new List<string> { "W Waypoint", "S Sender", "R Receiver", "C Company/depot" },
                (int)point.purpose);
            purpose.SetEnabled(loops == null);
            flightSide.Add(purpose);
            purpose.RegisterValueChangedCallback(_ =>
            {
                confirmWaypoint = purpose.index == 0 && point.Group != null;
                if (!confirmWaypoint) point.purpose = (FlightPurpose)purpose.index;
                RefreshInspector();
            });
            if (confirmWaypoint)
            {
                Label(flightSide, "Switching to W requires removing the group.");
                Button(flightSide, "Remove Group and Switch to W", () =>
                {
                    point.groups.Clear(); point.purpose = FlightPurpose.W; confirmWaypoint = false; RefreshInspector();
                });
                Button(flightSide, "Keep Existing Purpose", () => { confirmWaypoint = false; RefreshInspector(); });
            }
            var groupForm = new VisualElement();
            flightSide.Add(groupForm);
            groupForm.SetEnabled(loops == null);
            Label routeError = point.purpose == FlightPurpose.W ? null : GroupInspector(groupForm, point);
            void Refresh()
            {
                status.text = $"Status · {point.Status}\n{point.clearance}";
                if (routeError != null) routeError.text = flight.RouteError(point, out _) ?? "";
            }
            enabled.RegisterValueChangedCallback(evt => { point.enabled = evt.newValue; Refresh(); });
            void CheckAltitude()
            {
                bool valid = MapFlightData.Integer(point.altitudeInput, 0, out int value);
                altitudeError.text = valid ? "" : "Enter a nonnegative integer above local ground.";
                if (valid && point.altitude != value) { point.altitude = value; RefreshClearance(point); }
                Refresh();
            }
            altitude.RegisterValueChangedCallback(_ => CheckAltitude());
            CheckAltitude();
        }

        Label GroupInspector(VisualElement form, MapFlightPoint point)
        {
            Label(form, "Flight Group", "section");
            var group = point.Group;
            if (group == null)
            {
                Button(form, "Add Group", () =>
                {
                    point.groups.Add(new MapFlightGroup { name = point.name, countInput = "1", routeInput = point.name + ", " });
                    RefreshInspector();
                });
                return null;
            }
            Field(form, "Group Name", group.name, v => group.name = v);
            var count = Field(form, "Drone Count", group.countInput, v => group.countInput = v);
            string CountError() => MapFlightData.Integer(group.countInput, 1, out _) ? "" : "Enter a positive integer.";
            var countError = Label(form, CountError());
            count.RegisterValueChangedCallback(_ => countError.text = CountError());
            var input = Field(form, "Route", group.routeInput, v => group.routeInput = v);
            Label(form, "Separate point names with commas.");
            var error = Label(form, flight.RouteError(point, out _) ?? "");
            input.RegisterValueChangedCallback(evt => error.text = flight.RouteError(point, out _) ?? "");
            Button(form, "Remove Group", () => { point.groups.Clear(); confirmWaypoint = false; RefreshInspector(); });
            return error;
        }
    }
}
