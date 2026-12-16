using System;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class CameraTests
    {
        [Test]
        public void TheCameraKeyVisitsEveryCameraOnce()
        {
            var mode = CameraRig.Mode.Chase;
            var seen = new System.Collections.Generic.HashSet<CameraRig.Mode>();
            for (int i = 0; i < CameraRig.Order.Length; i++) { mode = CameraRig.Next(mode); seen.Add(mode); }
            Assert.AreEqual(Enum.GetValues(typeof(CameraRig.Mode)).Length, seen.Count);
            Assert.AreEqual(CameraRig.Mode.Chase, mode);
        }

        [Test]
        public void LongerFocalLengthSeesLess()
        {
            Assert.AreEqual(26.99f, HotLaps.UI.PhotoMode.VerticalFov(50f), 0.01f);   // 50 mm en cuadro de 35 mm
            Assert.Greater(HotLaps.UI.PhotoMode.VerticalFov(24f), HotLaps.UI.PhotoMode.VerticalFov(85f));
        }

        [Test]
        public void ArmIkKeepsBoneLengthsAndReachesTheTarget()
        {
            Vector3 shoulder = new Vector3(0f, 1f, 0f), wrist = new Vector3(0.1f, 0.8f, 0.4f), goal = wrist;
            Vector3 elbow = DriverBody.SolveJoint(shoulder, ref wrist, 0.31f, 0.28f, Vector3.down);
            Assert.AreEqual(0.31f, Vector3.Distance(shoulder, elbow), 0.001f);
            Assert.AreEqual(0.28f, Vector3.Distance(elbow, wrist), 0.001f);
            Assert.Less(Vector3.Distance(goal, wrist), 0.001f);
            Assert.Less(elbow.y, (shoulder.y + wrist.y) / 2f);   // el codo va hacia el polo

            Vector3 far = new Vector3(0f, 1f, 2f);   // fuera de alcance: el brazo queda estirado hacia allá
            DriverBody.SolveJoint(shoulder, ref far, 0.31f, 0.28f, Vector3.down);
            Assert.AreEqual(0.589f, Vector3.Distance(shoulder, far), 0.001f);
        }

        [Test]
        public void HeadGoesAgainstTheAcceleration()
        {
            var (offset, pitch, roll) = DriverHead.Sway(new Vector3(9.81f, 0f, -9.81f));   // curva a la derecha frenando
            Assert.Less(offset.x, 0f);   // hacia afuera
            Assert.Greater(offset.z, 0f);   // hacia adelante
            Assert.Greater(pitch, 0f);   // mira un poco abajo
            Assert.Greater(roll, 0f);
        }

        [Test]
        public void GearLeverGoesToADifferentPlaceInEveryGear()
        {
            foreach (bool dogleg in new[] { false, true })
            {
                var places = new System.Collections.Generic.HashSet<Vector2>();
                for (int gear = -1; gear <= 5; gear++) places.Add(CarInterior.LeverPosition(gear, dogleg));
                Assert.AreEqual(7, places.Count);
            }
            Assert.AreEqual(new Vector2(-1f, 1f), CarInterior.LeverPosition(1, false));
            Assert.AreEqual(new Vector2(-1f, -1f), CarInterior.LeverPosition(1, true));   // dogleg
        }
    }
}
