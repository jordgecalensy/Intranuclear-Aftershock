using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Failsafe.Enemies.Tests
{
    [TestFixture]
    public sealed class LaserBeamRuntimeTests
    {
        private readonly List<UnityEngine.Object> _created = new();

        [TearDown]
        public void TearDown()
        {
            for (int i = _created.Count - 1; i >= 0; i--)
            {
                if (_created[i] != null)
                    UnityEngine.Object.DestroyImmediate(_created[i]);
            }

            _created.Clear();
        }

        [Test]
        public void SmoothAimPoint_LagsBehindMovingTargetAndConverges()
        {
            Vector3 current = Vector3.zero;
            Vector3 target = Vector3.right * 10f;
            Vector3 velocity = Vector3.zero;

            current = LaserBeamController.SmoothAimPoint(
                current,
                target,
                ref velocity,
                smoothTime: 0.3f,
                maximumSpeed: 20f,
                deltaTime: 0.02f);

            Assert.That(current.x, Is.GreaterThan(0f));
            Assert.That(current.x, Is.LessThan(target.x));

            for (int index = 0; index < 200; index++)
            {
                current = LaserBeamController.SmoothAimPoint(
                    current,
                    target,
                    ref velocity,
                    smoothTime: 0.3f,
                    maximumSpeed: 20f,
                    deltaTime: 0.02f);
            }

            Assert.That(Vector3.Distance(current, target), Is.LessThan(0.01f));
        }

        [Test]
        public void BuildEffectiveRaycastMask_AddsPhysicalAndDestructibleLayers()
        {
            int mask = LaserBeamController.BuildEffectiveRaycastMask(
                baseMask: 1 << 6,
                carryObjectsLayer: 18,
                destructibleLayer: 19);

            Assert.That(mask & (1 << 6), Is.Not.Zero);
            Assert.That(mask & (1 << 18), Is.Not.Zero);
            Assert.That(mask & (1 << 19), Is.Not.Zero);
        }

        [Test]
        public void CalculateTickPower_ConvertsRatesToPerTickValues()
        {
            Assert.That(
                Projectiles.LaserBeamStrategy.CalculateTickPower(10f, 0.1f),
                Is.EqualTo(1f).Within(0.0001f));
            Assert.That(
                Projectiles.LaserBeamStrategy.CalculateTickPower(5f, 0.1f),
                Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(
                Projectiles.LaserBeamStrategy.CalculateTickPower(-5f, 0.1f),
                Is.Zero);
        }

        [Test]
        public void CalculateBeamFieldImpulse_UsesBeamDirectionAndTickForce()
        {
            Assert.That(
                Projectiles.LaserBeamStrategy.CalculateBeamFieldImpulse(
                    Vector3.forward * 2f,
                    forcePerSecond: 5f,
                    tickInterval: 0.1f),
                Is.EqualTo(Vector3.forward * 0.5f));

            Assert.That(
                Projectiles.LaserBeamStrategy.CalculateBeamFieldImpulse(
                    Vector3.zero,
                    forcePerSecond: 5f,
                    tickInterval: 0.1f),
                Is.EqualTo(Vector3.zero));
        }

        [Test]
        public void Initialize_UnderRotatedScaledRigOrigin_PreservesWorldScaleAndInitialAimDirection()
        {
            // Mirrors Walker's Patrol_Bot_1_Rig (scale 100, rot -90 X) rotated 90 deg around Y in world.
            GameObject root = Track(new GameObject("WalkerMockRoot"));
            root.transform.position = new Vector3(4f, 0f, -2f);
            root.transform.rotation = Quaternion.Euler(0f, 90f, 0f);

            GameObject rig = Track(new GameObject("Patrol_Bot_1_Rig"));
            rig.transform.SetParent(root.transform, false);
            rig.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
            rig.transform.localScale = Vector3.one * 100f;

            GameObject origin = Track(new GameObject("Laser_Origin"));
            origin.transform.SetParent(rig.transform, false);
            origin.transform.localPosition = new Vector3(0f, -0.0044f, 0.0201f);
            origin.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            GameObject target = Track(new GameObject("Target"));
            target.transform.position = origin.transform.position + new Vector3(8f, -1.5f, 2f);

            GameObject beamObj = Track(new GameObject("LaserBeamTest"));
            beamObj.transform.position = origin.transform.position;
            beamObj.transform.rotation = Quaternion.identity;
            beamObj.transform.localScale = new Vector3(1f, 0.1f, 0.1f);
            LaserBeamController controller = beamObj.AddComponent<LaserBeamController>();

            controller.Initialize(origin.transform, target.transform);

            Vector3 expectedDir = (target.transform.position - origin.transform.position).normalized;
            Assert.That(beamObj.transform.parent, Is.SameAs(origin.transform));
            Assert.That(Vector3.Distance(beamObj.transform.position, origin.transform.position), Is.LessThan(0.001f));
            Assert.That(Vector3.Dot(beamObj.transform.forward, expectedDir), Is.GreaterThan(0.999f));

            // Critical: localScale must stay (0.01, 0.001, 0.001) so world lossyScale is (1, 0.1, 0.1), NOT axis-swapped!
            Assert.That(beamObj.transform.lossyScale.x, Is.EqualTo(1f).Within(0.001f));
            Assert.That(beamObj.transform.lossyScale.y, Is.EqualTo(0.1f).Within(0.001f));
            Assert.That(beamObj.transform.lossyScale.z, Is.EqualTo(0.1f).Within(0.001f));
        }

        private T Track<T>(T obj) where T : UnityEngine.Object
        {
            _created.Add(obj);
            return obj;
        }
    }
}
