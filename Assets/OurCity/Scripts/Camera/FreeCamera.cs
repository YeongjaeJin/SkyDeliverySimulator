using UnityEngine;
using UnityEngine.InputSystem;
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
            if (keyboard != null && keyboard.tKey.wasPressedThisFrame) ToggleView();
            if (blend < 1)
            {
                blend = Mathf.MoveTowards(blend, 1, Time.unscaledDeltaTime / Mathf.Max(0.01f, transitionSeconds));
                float t = Mathf.SmoothStep(0, 1, blend);
                transform.SetPositionAndRotation(Vector3.Lerp(fromPose.position, toPose.position, t),
                    Quaternion.Slerp(fromPose.rotation, toPose.rotation, t));
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null && mouse.rightButton.wasPressedThisFrame)
                dragBlocked = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool wantsLook = !IsTopDown && !dragBlocked && mouse != null && mouse.rightButton.isPressed;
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

            if (keyboard == null) return;
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float vertical = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            float depth = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
            Vector3 direction = IsTopDown
                ? new Vector3(x, 0, vertical)
                : transform.right * x + Vector3.up * vertical + transform.forward * depth;
            transform.position += Vector3.ClampMagnitude(direction, 1) * (movementSpeed * Time.unscaledDeltaTime);
        }

        public void ToggleView()
        {
            ReleaseCursor();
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
