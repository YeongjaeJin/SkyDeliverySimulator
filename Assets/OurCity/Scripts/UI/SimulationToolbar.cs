using OurCity.CameraControl;
using OurCity.Flight;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace OurCity.UI
{
    public sealed class SimulationToolbar : MonoBehaviour
    {
        [SerializeField] DroneMission mission;
        [SerializeField] FreeCamera view;
        Text playLabel, viewLabel;

        void Awake()
        {
            var overlay = new GameObject("Simulation UI", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(GraphicRaycaster));
            overlay.transform.SetParent(transform, false);
            overlay.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = overlay.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(960, 540);
            scaler.matchWidthOrHeight = 0.5f;

            if (FindAnyObjectByType<EventSystem>() == null)
            {
                var events = new GameObject("UI Input", typeof(EventSystem), typeof(InputSystemUIInputModule));
                events.transform.SetParent(overlay.transform, false);
            }

            var bar = new GameObject("Toolbar", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup));
            var rect = (RectTransform)bar.transform;
            rect.SetParent(overlay.transform, false);
            rect.anchorMin = Vector2.up;
            rect.anchorMax = Vector2.one;
            rect.pivot = Vector2.up;
            rect.sizeDelta = new Vector2(0, 44);
            bar.GetComponent<Image>().color = new Color(0.08f, 0.12f, 0.15f, 0.97f);
            var row = bar.GetComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(8, 8, 6, 6);
            row.spacing = 5;
            row.childAlignment = TextAnchor.MiddleLeft;
            row.childForceExpandWidth = false;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            playLabel = MakeButton(rect, font, "Pause", 80, mission.TogglePlayback);
            MakeButton(rect, font, "Reset", 80, mission.ResetToStart);
            viewLabel = MakeButton(rect, font, "Top-down (T)", 124, view.ToggleView);
            MakeButton(rect, font, "Saved Maps", 110, Maps.CityWorkspace.Launch);
        }

        static Text MakeButton(Transform row, Font font, string title, float width,
            UnityEngine.Events.UnityAction action)
        {
            var obj = new GameObject(title, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            obj.transform.SetParent(row, false);
            obj.GetComponent<LayoutElement>().preferredWidth = width;
            var fill = obj.GetComponent<Image>();
            fill.color = new Color(0.19f, 0.28f, 0.34f);
            var button = obj.GetComponent<Button>();
            button.targetGraphic = fill;
            button.onClick.AddListener(action);

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
            label.transform.SetParent(obj.transform, false);
            label.rectTransform.anchorMin = Vector2.zero;
            label.rectTransform.anchorMax = Vector2.one;
            label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
            label.alignment = TextAnchor.MiddleCenter;
            label.font = font;
            label.fontSize = 15;
            label.raycastTarget = false;
            label.text = title;
            return label;
        }

        void LateUpdate()
        {
            playLabel.text = mission.IsPaused || mission.Phase == FlightPhase.LandedAtB ? "Play" : "Pause";
            viewLabel.text = view.IsTopDown ? "Free view (T)" : "Top-down (T)";
        }
    }
}
