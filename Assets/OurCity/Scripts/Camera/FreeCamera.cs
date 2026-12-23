using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.EventSystems;

namespace OurCity.CameraControl
{
    public sealed class FreeCamera : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] float movementSpeed = 12;
        [SerializeField, Min(0.01f)] float lookSensitivity = 0.12f;
        [SerializeField, Range(1, 89)] float pitchLimit = 85;
        [SerializeField, Min(1)] float mapHeight = 42;
        [SerializeField, Min(0.01f)] float transitionSeconds = 0.35f;
        public bool IsTopDown { get; private set; }
        Pose savedFreePose, fromPose, toPose;
        float blend = 1;
        bool dragBlocked;
        float yaw, pitch;
        bool looking;
        bool focused;
        CursorLockMode previousLock;
        bool previousVisible;

        Camera cityCamera;
        Pose cityOverhead;
        float cityRadius;
        Keyboard zoomKeyboard;
        string zoomKeyboardLayout;
        KeyControl layoutPlus, layoutMinus;
        public Rect OverlayPixels { get; set; }
        public System.Func<Vector2, bool> BlocksPointer { get; set; }
        public bool KeyboardCaptured { get; set; }
        public System.Func<bool> CapturesKeyboard { get; set; }
        public bool ViewLocked { get; set; }

        public void FocusCity(Vector3 target)
        {
            if (cityCamera == null) return;
            transform.position = IsTopDown
                ? new Vector3(target.x, transform.position.y, target.z)
                : target - transform.forward * Mathf.Max(25, cityRadius * 0.25f);
        }

        public void FrameCity(float radius, Bounds bounds)
        {
            cityCamera = GetComponent<Camera>();
            cityRadius = radius;
            float span = Mathf.Max(radius, bounds.size.y);
            movementSpeed = radius * 0.65f;
            cityCamera.farClipPlane = span * 15;
            float altitude = bounds.max.y + span * 2;
            cityCamera.orthographicSize = radius * 1.1f / Mathf.Min(1, cityCamera.aspect);
            cityOverhead = new Pose(new Vector3(0, altitude, 0), Quaternion.Euler(90, 0, 0));
            Vector3 eye = new Vector3(radius * 0.65f, bounds.max.y + radius * 0.8f, -radius);
            savedFreePose = new Pose(eye, Quaternion.LookRotation(bounds.center - eye));
            SetCityPose(cityOverhead, true);
        }

        void SetCityPose(Pose pose, bool overhead)
        {
            IsTopDown = cityCamera.orthographic = overhead;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            yaw = pose.rotation.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0, pose.rotation.eulerAngles.x);
            blend = 1;
        }

        void OnEnable()
        {
            focused = Application.isFocused;
            yaw = transform.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0, transform.eulerAngles.x);
        }

        void Update()
        {
            if (!focused) { ReleaseCursor(); return; }
            var keyboard = Keyboard.current;
            bool keyboardCaptured = KeyboardCaptured || (CapturesKeyboard?.Invoke() ?? false);
            if (!keyboardCaptured && keyboard != null && keyboard.tKey.wasPressedThisFrame) ToggleView();
            if (blend < 1)
            {
                blend = Mathf.MoveTowards(blend, 1, Time.unscaledDeltaTime / Mathf.Max(0.01f, transitionSeconds));
                float t = Mathf.SmoothStep(0, 1, blend);
                transform.SetPositionAndRotation(Vector3.Lerp(fromPose.position, toPose.position, t),
                    Quaternion.Slerp(fromPose.rotation, toPose.rotation, t));
                return;
            }

            var mouse = Mouse.current;
            bool overPanel = false;
            if (mouse != null && cityCamera != null)
            {
                Vector2 pixel = mouse.position.ReadValue();
                var guiPixel = new Vector2(pixel.x, Screen.height - pixel.y);
                overPanel = OverlayPixels.Contains(guiPixel) || (BlocksPointer?.Invoke(guiPixel) ?? false);
                float wheel = mouse.scroll.ReadValue().y;
                if (!keyboardCaptured && !overPanel && wheel != 0) ZoomCity(wheel > 0);
            }
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
                dragBlocked = cityCamera != null && BlocksPointer != null ? overPanel :
                    overPanel || (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject());
            bool wantsLook = !keyboardCaptured && !IsTopDown && !dragBlocked && mouse != null && mouse.rightButton.isPressed;
            if (wantsLook && !looking)
            {
                previousLock = Cursor.lockState;
                previousVisible = Cursor.visible;
                looking = true;
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (!wantsLook) ReleaseCursor();
            if (looking)
            {
                // Mouse delta already represents this frame's pixel displacement: no deltaTime here.
                Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
                yaw += delta.x;
                pitch = Mathf.Clamp(pitch - delta.y, -pitchLimit, pitchLimit);
                transform.rotation = Quaternion.Euler(pitch, yaw, 0);
            }

            if (keyboard == null || keyboardCaptured) return;
            if (cityCamera != null) ZoomFromKeyboard(keyboard);
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float vertical = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            float depth = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
            Vector3 direction = IsTopDown
                ? new Vector3(x, 0, vertical)
                : transform.right * x + Vector3.up * vertical + transform.forward * depth;
            transform.position += Vector3.ClampMagnitude(direction, 1) * (movementSpeed * Time.unscaledDeltaTime);
        }

        void ZoomFromKeyboard(Keyboard keyboard)
        {
            string layout = keyboard.keyboardLayout;
            if (zoomKeyboard != keyboard || zoomKeyboardLayout != layout)
            {
                zoomKeyboard = keyboard;
                zoomKeyboardLayout = layout;
                layoutPlus = keyboard.FindKeyOnCurrentKeyboardLayout("+");
                layoutMinus = keyboard.FindKeyOnCurrentKeyboardLayout("-");
            }
            bool closer = keyboard.numpadPlusKey.wasPressedThisFrame || keyboard.equalsKey.wasPressedThisFrame ||
                layoutPlus?.wasPressedThisFrame == true;
            bool farther = keyboard.numpadMinusKey.wasPressedThisFrame || keyboard.minusKey.wasPressedThisFrame ||
                layoutMinus?.wasPressedThisFrame == true;
            if (closer != farther) ZoomCity(closer);
        }

        void ZoomCity(bool closer)
        {
            if (IsTopDown)
            {
                cityCamera.orthographicSize = Mathf.Clamp(cityCamera.orthographicSize * (closer ? 0.85f : 1.18f),
                    5, cityRadius * 3 / Mathf.Min(1, cityCamera.aspect));
                return;
            }
            float step = Mathf.Clamp(cityRadius * 0.1f, 10, 120);
            transform.position += transform.forward * (closer ? step : -step);
        }

        public void ToggleView()
        {
            if (ViewLocked) return;
            ReleaseCursor();
            if (cityCamera != null)
            {
                var current = new Pose(transform.position, transform.rotation);
                if (IsTopDown) { cityOverhead = current; SetCityPose(savedFreePose, false); }
                else { savedFreePose = current; SetCityPose(cityOverhead, true); }
                return;
            }
            fromPose = new Pose(transform.position, transform.rotation);
            if (!IsTopDown)
            {
                // Preserve the original pose when reversing a transition already in progress.
                if (blend >= 1) savedFreePose = fromPose;
                Vector3 center = transform.position;
                var ground = new Plane(Vector3.up, Vector3.zero);
                var gaze = new Ray(center, transform.forward);
                if (ground.Raycast(gaze, out float distance) && distance < mapHeight * 4)
                    center = gaze.GetPoint(distance);
                center.y = mapHeight;
                toPose = new Pose(center, Quaternion.Euler(90, 0, 0));
            }
            else
            {
                toPose = savedFreePose;
            }
            IsTopDown = !IsTopDown;
            blend = 0;
        }

        void ReleaseCursor()
        {
            if (!looking) return;
            looking = false;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisible;
        }

        void OnApplicationFocus(bool hasFocus)
        {
            focused = hasFocus;
            if (!focused) ReleaseCursor();
        }
        void OnApplicationPause(bool paused) { if (paused) ReleaseCursor(); }
        void OnDisable() => ReleaseCursor();
        void OnDestroy() => ReleaseCursor();
    }
}
