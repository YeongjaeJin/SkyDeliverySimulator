using System;
using NUnit.Framework;
using OurCity.Editor;
using OurCity.Environment;
using OurCity.Flight;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace OurCity.Tests
{
    public sealed class FlightAcceptanceTests
    {
        [TestCase(1f / 30)]
        [TestCase(1f / 144)]
        [TestCase(0.7f)]
        public void UnequalPadHeightsRespectAllLegsAndStayLanded(float step)
        {
            var a = new Vector3(-15, 0.2f, -2);
            var b = new Vector3(15, 2.2f, 3);
            var plan = new FlightPlan(a, b, 8, 4, 2, 1.5f);
            Assert.AreEqual(FlightPhase.GroundedAtA, plan.Phase);
            Assert.AreEqual(a, plan.Position);
            Assert.That(plan.CruiseAltitude, Is.EqualTo(10.2f).Within(0.0001f));
            var seen = new System.Collections.Generic.HashSet<FlightPhase> { plan.Phase };
            for (float time = 0; time < 25; time += step)
            {
                plan.Tick(step);
                seen.Add(plan.Phase);
                Vector3 p = plan.Position;
                if (plan.Phase == FlightPhase.GroundedAtA || plan.Phase == FlightPhase.TakingOff)
                {
                    Assert.That(p.x, Is.EqualTo(a.x));
                    Assert.That(p.z, Is.EqualTo(a.z));
                }
                if (plan.Phase == FlightPhase.Cruising)
                    Assert.That(p.y, Is.EqualTo(10.2f).Within(0.0001f));
                if (plan.Phase == FlightPhase.Landing || plan.Phase == FlightPhase.LandedAtB)
                {
                    Assert.That(p.x, Is.EqualTo(b.x));
                    Assert.That(p.z, Is.EqualTo(b.z));
                }
            }
            Assert.That(seen.Count, Is.EqualTo(5));
            Assert.AreEqual(FlightPhase.LandedAtB, plan.Phase);
            Assert.That(Vector3.Distance(b, plan.Position), Is.LessThan(0.05f));
            plan.Tick(3);
            Assert.AreEqual(b, plan.Position);
        }

        [Test]
        public void LongFrameConsumesWholeRouteWithoutOvershoot()
        {
            var target = new Vector3(30, 0, 0);
            var plan = new FlightPlan(Vector3.zero, target, 8, 4, 2, 1.5f);
            plan.Tick(100);
            Assert.AreEqual(FlightPhase.LandedAtB, plan.Phase);
            Assert.AreEqual(target, plan.Position);
        }

        [Test]
        public void InvalidSpeedIsRejected()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new FlightPlan(Vector3.zero, Vector3.one, 8, 0, 2, 1));
        }

        [Test]
        public void SavedSceneHasReferencesMaterialsPrefabsAndClearRoute()
        {
            EditorSceneManager.OpenScene(DemoBuilder.ScenePath);
            var missions = UnityEngine.Object.FindObjectsByType<DroneMission>(FindObjectsSortMode.None);
            Assert.That(missions.Length, Is.EqualTo(1));
            var mission = missions[0];
            Assert.NotNull(mission.Drone);
            Assert.NotNull(mission.PadA);
            Assert.NotNull(mission.PadB);
            Assert.That(Vector3.Distance(mission.PadA.position, mission.PadB.position), Is.EqualTo(30).Within(0.001f));
            Assert.AreEqual(mission.PadA.position, mission.Drone.position);
            Assert.IsTrue(PrefabUtility.IsPartOfPrefabInstance(mission.Drone));
            Assert.NotNull(UnityEngine.Object.FindAnyObjectByType<BuildingDimensions>());
            foreach (var go in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                Assert.That(GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject), Is.Zero, go.name);
            foreach (var renderer in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
            {
                Assert.NotNull(renderer.sharedMaterial, renderer.name);
                Assert.That(renderer.sharedMaterial.shader.name, Is.EqualTo("Universal Render Pipeline/Lit"));
            }
            // Sweep a conservative 3m-wide envelope through all three flight legs.
            Physics.SyncTransforms();
            var a = mission.PadA.position;
            var b = mission.PadB.position;
            var aboveA = new Vector3(a.x, 8.2f, a.z);
            var aboveB = new Vector3(b.x, 8.2f, b.z);
            foreach (var pair in new[] { (a, aboveA), (aboveA, aboveB), (aboveB, b) })
                for (int i = 0; i <= 30; i++)
                {
                    var contact = Vector3.Lerp(pair.Item1, pair.Item2, i / 30f);
                    Assert.IsFalse(Physics.CheckBox(contact + Vector3.up * 0.6f, new Vector3(1.5f, 0.5f, 1.2f)), $"Obstacle at {contact}");
                }
        }
    }
}
