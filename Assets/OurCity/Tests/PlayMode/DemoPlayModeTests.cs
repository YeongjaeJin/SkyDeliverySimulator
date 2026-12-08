using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using OurCity.CameraControl;
using OurCity.Flight;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace OurCity.Tests
{
    public sealed class DemoPlayModeTests
    {
        [UnityTest]
        public IEnumerator FreeCameraRespondsToInputAndRestoresCursor()
        {
            yield return SceneManager.LoadSceneAsync("NeighborhoodDemo");
            var camera = Object.FindAnyObjectByType<FreeCamera>();
            var previousBackgroundBehavior = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            bool previousRunInBackground = Application.runInBackground;
            Application.runInBackground = true;
#if UNITY_EDITOR
            var previousEditorInputBehavior = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            // A hidden batch editor has no OS focus. Exercise the same focus callback as the player.
            camera.SendMessage("OnApplicationFocus", true);
            var initialLock = Cursor.lockState;
            bool initialVisible = Cursor.visible;
            try
            {
                Vector3 start = camera.transform.position;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                yield return null;
                yield return null;
                Assert.That(Vector3.Distance(start, camera.transform.position), Is.GreaterThan(0.001f));
                Assert.That(camera.transform.position.y, Is.GreaterThan(start.y));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Assert.That(camera.transform.position.x, Is.EqualTo(start.x).Within(0.001f));
                Assert.That(camera.transform.position.z, Is.EqualTo(start.z).Within(0.001f));
                Quaternion rotation = camera.transform.rotation;
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(120, 35) }.WithButton(MouseButton.Right));
                yield return null;
                yield return null;
                Assert.That(Quaternion.Angle(rotation, camera.transform.rotation), Is.GreaterThan(0.1f));
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;
                yield return null;
                Assert.AreEqual(initialLock, Cursor.lockState);
                Assert.AreEqual(initialVisible, Cursor.visible);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                yield return null;
                yield return null;
                camera.SendMessage("OnApplicationFocus", false);
                Assert.AreEqual(initialLock, Cursor.lockState);
                Assert.AreEqual(initialVisible, Cursor.visible);
                camera.enabled = false;
                Assert.AreEqual(initialLock, Cursor.lockState);
            }
            finally
            {
                camera.enabled = false;
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior = previousBackgroundBehavior;
                Application.runInBackground = previousRunInBackground;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = previousEditorInputBehavior;
#endif
                Cursor.lockState = initialLock;
                Cursor.visible = initialVisible;
            }
        }

        [UnityTest]
        public IEnumerator CityCameraFramesExtentAndRemembersPanAndZoom()
        {
            yield return SceneManager.LoadSceneAsync("NeighborhoodDemo");
            OurCity.Maps.CityWorkspace.Launch();
            yield return null;
            var workspace = Object.FindAnyObjectByType<OurCity.Maps.CityWorkspace>();
            var lens = workspace.GetComponentInChildren<Camera>();
            var camera = lens.GetComponent<FreeCamera>();
            camera.enabled = true;
            camera.FrameCity(500, new Bounds(Vector3.zero, new Vector3(1000, 60, 1000)));
            camera.SendMessage("OnApplicationFocus", true);
            Assert.IsTrue(camera.IsTopDown && lens.orthographic);
            Vector3 east = lens.WorldToViewportPoint(Vector3.right * 500);
            Assert.That(east.x, Is.InRange(0.5f, 1f));
            float size = lens.orthographicSize;
            var start = camera.transform.position;
            var background = InputSystem.settings.backgroundBehavior;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            var editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var mouse = InputSystem.AddDevice<Mouse>();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                camera.OverlayPixels = new Rect();
                InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(Screen.width - 2, 2), scroll = Vector2.up * 120 });
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.Less(lens.orthographicSize, size);
                Assert.Greater(camera.transform.position.x, start.x);
                var overhead = camera.transform.position;
                for (int i = 0; i < 3; i++)
                {
                    camera.ToggleView();
                    Assert.IsFalse(lens.orthographic);
                    Assert.Greater(Quaternion.Angle(camera.transform.rotation, Quaternion.Euler(90, 0, 0)), 1f);
                    camera.ToggleView();
                    Assert.AreEqual(overhead, camera.transform.position);
                    Assert.IsTrue(lens.orthographic);
                }
            }
            finally
            {
                InputSystem.RemoveDevice(keyboard);
                InputSystem.RemoveDevice(mouse);
                InputSystem.settings.backgroundBehavior = background;
#if UNITY_EDITOR
                InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
#endif
                Object.Destroy(workspace.gameObject);
            }
            yield return null;
            Assert.NotNull(Object.FindAnyObjectByType<DroneMission>());
        }

        [UnityTest]
        public IEnumerator PausedFlightAllowsCameraTransitionsAndReset()
        {
            yield return SceneManager.LoadSceneAsync("NeighborhoodDemo");
            var mission = Object.FindAnyObjectByType<DroneMission>();
            var camera = Object.FindAnyObjectByType<FreeCamera>();
            camera.SendMessage("OnApplicationFocus", true);
            yield return null;
            mission.TogglePlayback();
            Assert.IsTrue(mission.IsPaused);
            var start = mission.Drone.position;
            var free = new Pose(camera.transform.position, camera.transform.rotation);
            camera.ToggleView();
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.That(Vector3.Angle(camera.transform.forward, Vector3.down), Is.LessThan(0.1f));
            Assert.AreEqual(start, mission.Drone.position);
            camera.ToggleView();
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.That(Vector3.Distance(camera.transform.position, free.position), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(camera.transform.rotation, free.rotation), Is.LessThan(0.1f));
            mission.ResetToStart();
            Assert.IsTrue(mission.IsPaused);
            Assert.AreEqual(mission.PadA.position, mission.Drone.position);
            mission.TogglePlayback();
            Assert.IsFalse(mission.IsPaused);
        }

        [UnityTearDown]
        public IEnumerator Cleanup()
        {
            Time.timeScale = 1;
            yield return null;
        }

        [UnityTest]
        public IEnumerator SavedSceneFliesOnceAndReloadResetsMission()
        {
            yield return SceneManager.LoadSceneAsync("NeighborhoodDemo");
            var mission = Object.FindAnyObjectByType<DroneMission>();
            Assert.NotNull(mission);
            Assert.That(mission.Phase, Is.EqualTo(FlightPhase.GroundedAtA));
            Assert.That(Vector3.Distance(mission.Drone.position, mission.PadA.position), Is.LessThan(0.001f));
            var camera = Object.FindAnyObjectByType<FreeCamera>();
            Assert.NotNull(camera);
            var phases = new List<FlightPhase> { mission.Phase };
            Time.timeScale = 5;
            float deadline = Time.realtimeSinceStartup + 15;
            bool movedCamera = false;
            while (mission.Phase != FlightPhase.LandedAtB && Time.realtimeSinceStartup < deadline)
            {
                if (phases[phases.Count - 1] != mission.Phase) phases.Add(mission.Phase);
                var p = mission.Drone.position;
                if (mission.Phase == FlightPhase.TakingOff)
                {
                    Assert.That(p.x, Is.EqualTo(mission.PadA.position.x));
                    Assert.That(p.z, Is.EqualTo(mission.PadA.position.z));
                }
                if (mission.Phase == FlightPhase.Cruising)
                {
                    Assert.That(p.y, Is.EqualTo(mission.CruiseAltitude).Within(0.001f));
                    camera.transform.SetPositionAndRotation(new Vector3(0, 30, -30), Quaternion.Euler(40, 0, 0));
                    movedCamera = true;
                }
                if (mission.Phase == FlightPhase.Landing)
                {
                    Assert.That(p.x, Is.EqualTo(mission.PadB.position.x));
                    Assert.That(p.z, Is.EqualTo(mission.PadB.position.z));
                }
                yield return null;
            }
            phases.Add(mission.Phase);
            CollectionAssert.AreEqual(new[] { FlightPhase.GroundedAtA, FlightPhase.TakingOff,
                FlightPhase.Cruising, FlightPhase.Landing, FlightPhase.LandedAtB }, phases);
            Assert.IsTrue(movedCamera);
            Vector3 landed = mission.Drone.position;
            Assert.That(Vector3.Distance(landed, mission.PadB.position), Is.LessThan(0.05f));
            camera.transform.position += Vector3.right * 10;
            yield return new WaitForSeconds(3);
            Assert.AreEqual(landed, mission.Drone.position);
            Time.timeScale = 1;
            yield return SceneManager.LoadSceneAsync("NeighborhoodDemo");
            mission = Object.FindAnyObjectByType<DroneMission>();
            Assert.That(mission.Phase, Is.EqualTo(FlightPhase.GroundedAtA));
            Assert.That(Vector3.Distance(mission.Drone.position, mission.PadA.position), Is.LessThan(0.001f));
            LogAssert.NoUnexpectedReceived();
        }
    }
}
