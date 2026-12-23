using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace OurCity.Maps
{
    public sealed partial class CityWorkspace
    {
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
                if (!placing) return;
                if (terrain.Raycast(FlightMapRay(evt.position), out var hit, lens.farClipPlane))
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
            viewControl = Button(bar, "", () => { CloseSearch(); navigation.ToggleView(); });
            placeControl = Button(bar, "➚ Add Flight Point", () => { TogglePlacement(); RefreshInspector(); });
            placeControl.tooltip = "Click terrain to add a flight point. Click the tool again to finish.";
            var searchField = Field(bar, "", search, value => { search = value; OpenSearch(); });
            searchField.textEdition.placeholder = "Search Flight Points";
            searchField.RegisterCallback<FocusInEvent>(_ => OpenSearch(true));
            searchField.RegisterCallback<FocusOutEvent>(evt =>
            {
                var next = evt.relatedTarget as VisualElement;
                if (next != null && !WithinSearch(next) && !Within(searchResults, next)) CloseSearch(false);
            });
            flightSearch = searchField;
            clockLabel = Label(bar, "");
            if (selected.coverage == MapCoverage.Partial)
                Label(bar, "Partial · Building coverage", "error");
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
            AddFullscreenControl(flightMenu);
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
            UpdateMarkers();
        }

        void OpenSearch(bool focusEntering = false)
        {
            if (searchResults == null ||
                (!focusEntering && !WithinSearch(root.focusController?.focusedElement as VisualElement))) return;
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

        static bool Within(VisualElement container, VisualElement element) =>
            container != null && element != null && (container == element || container.Contains(element));

        bool WithinSearch(VisualElement element) => Within(flightSearch, element);

        void CloseSearch(bool releaseFocus = true)
        {
            if (!searchOpen) return;
            searchOpen = false;
            var focused = root.focusController?.focusedElement as VisualElement;
            if (releaseFocus && (WithinSearch(focused) || Within(searchResults, focused))) focused.Blur();
            searchResults.style.display = DisplayStyle.None;
        }

        void DismissFlightSearch(PointerDownEvent evt)
        {
            if (page != Page.View || !searchOpen || !(evt.target is VisualElement target) ||
                WithinSearch(target) || Within(searchResults, target)) return;
            CloseSearch();
            if (Within(world, target)) evt.StopImmediatePropagation();
        }

        void DismissFlightSearchOnEscape(KeyDownEvent evt)
        {
            if (page != Page.View || !searchOpen || evt.keyCode != KeyCode.Escape) return;
            CloseSearch();
            evt.StopImmediatePropagation();
        }

        void RefreshInspector()
        {
            var point = activePoint;
            flightSide.Clear();
            flightSide.style.display = point == null || placing ? DisplayStyle.None : DisplayStyle.Flex;
            if (point == null || placing) return;
            var header = Row();
            flightSide.Add(header);
            Label(header, "Flight Point Details", "section");
            Spacer(header);
            Button(header, "Close", () => { activePoint = null; RefreshInspector(); });
            var edit = new VisualElement();
            flightSide.Add(edit);
            edit.SetEnabled(loops == null);
            var name = Field(edit, "Name", point.nameInput, v => point.nameInput = v);
            var nameError = Label(edit, flight.NameError(point) ?? "");
            name.RegisterValueChangedCallback(_ => nameError.text = flight.NameError(point) ?? "");
            Button(edit, "Apply Name", () => { flight.Rename(point); RefreshInspector(); });
            var eastField = Field(edit, "X — East (m)", point.x.ToString("R", CultureInfo.InvariantCulture), _ => { });
            var northField = Field(edit, "Y — North (m)", point.z.ToString("R", CultureInfo.InvariantCulture), _ => { });
            var heightField = Field(edit, "Z — Height above ground (m)", point.altitude.ToString(CultureInfo.InvariantCulture), _ => { });
            heightField.labelElement.style.whiteSpace = WhiteSpace.Normal;
            var positionError = Label(edit, "", "error");
            Button(edit, "Apply Position", () =>
            {
                try
                {
                    if (!float.TryParse(eastField.value, NumberStyles.Float, CultureInfo.InvariantCulture, out float eastOffset) ||
                        !float.TryParse(northField.value, NumberStyles.Float, CultureInfo.InvariantCulture, out float northOffset) ||
                        !MapFlightData.Integer(heightField.value, 0, out int aboveGround))
                        throw new System.IO.InvalidDataException("Enter signed numbers for X and Y, and a nonnegative whole number for Z.");
                    MovePoint(point, eastOffset, northOffset, aboveGround);
                    RefreshInspector();
                }
                catch (System.IO.InvalidDataException ex) { positionError.text = ex.Message; }
            });
            var enabled = new Toggle("Enabled") { value = point.enabled };
            edit.Add(enabled);
            var status = Label(flightSide, "");
            var purpose = Field(edit, "Purpose", point.purposeLabel, value => point.purposeLabel = value.Trim());
            var purposes = flight.points.Where(other => other != point && !string.IsNullOrWhiteSpace(other.purposeLabel))
                .Select(other => other.purposeLabel).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(label => label, StringComparer.OrdinalIgnoreCase).ToList();
            if (purposes.Count > 0)
            {
                purposes.Insert(0, "");
                var reuse = Styled(new DropdownField("Reuse Purpose", purposes, 0), "field");
                reuse.RegisterValueChangedCallback(evt =>
                {
                    if (evt.newValue.Length == 0) return;
                    purpose.value = evt.newValue;
                    reuse.SetValueWithoutNotify("");
                });
                edit.Add(reuse);
            }
            var palette = Enum.GetNames(typeof(FlightPointColor)).ToList();
            var color = Styled(new DropdownField("Color", palette, (int)point.color), "field");
            color.RegisterValueChangedCallback(_ => point.color = (FlightPointColor)color.index);
            edit.Add(color);
            var groupForm = new VisualElement();
            flightSide.Add(groupForm);
            groupForm.SetEnabled(loops == null);
            GroupInspector(groupForm, point);
            void RefreshStatus() => status.text = $"Status · {point.Status}\n{point.clearance}";
            enabled.RegisterValueChangedCallback(evt => { point.enabled = evt.newValue; RefreshStatus(); });
            RefreshStatus();
        }

        void GroupInspector(VisualElement form, MapFlightPoint point)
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
                return;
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
            Button(form, "Remove Group", () => { point.groups.Clear(); RefreshInspector(); });
        }
    }
}
