using UnityEngine;
using UnityEngine.InputSystem;

namespace OurCity.CameraControl
{
    public sealed class FreeCamera : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] float movementSpeed = 12;
        [SerializeField, Min(0.01f)] float lookSensitivity = 0.12f;
        [SerializeField, Range(1, 89)] float pitchLimit = 85;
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
            var mouse = Mouse.current;
            bool wantsLook = mouse != null && mouse.rightButton.isPressed;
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

            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            float x = (keyboard.dKey.isPressed ? 1 : 0) - (keyboard.aKey.isPressed ? 1 : 0);
            float z = (keyboard.wKey.isPressed ? 1 : 0) - (keyboard.sKey.isPressed ? 1 : 0);
            float y = (keyboard.eKey.isPressed ? 1 : 0) - (keyboard.qKey.isPressed ? 1 : 0);
            Vector3 direction = Quaternion.Euler(0, yaw, 0) * new Vector3(x, 0, z) + Vector3.up * y;
            transform.position += Vector3.ClampMagnitude(direction, 1) * (movementSpeed * Time.unscaledDeltaTime);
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
