using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class WheelHandsTests
    {
        private const float Dt = 1f / 60f;

        [Test]
        public void HandsStartAtNineAndThreeAndFollowSmallTurns()
        {
            var hands = new WheelHands();
            for (int i = 0; i < 60; i++) hands.Update(60f, Dt);
            Assert.AreEqual(-30f, hands.Angle(0), 0.01f);
            Assert.AreEqual(150f, hands.Angle(1), 0.01f);
        }

        [TestCase(120f)]
        [TestCase(300f)]
        public void FullLockAndBackNeverJumpsNeverBothLetGoAndComesHome(float speed)
        {
            var hands = new WheelHands();
            float degrees = 0f, left = hands.Angle(0), right = hands.Angle(1);
            int regrabs = 0;
            bool moving = false;
            float[] path = { 450f, -450f, 0f };
            foreach (float goal in path)
                for (int still = 0; still < 60; still = degrees == goal ? still + 1 : 0)   // 1 s quieto en cada extremo
                {
                    degrees = Mathf.MoveTowards(degrees, goal, speed * Dt);
                    hands.Update(degrees, Dt);
                    Assert.IsFalse(hands.Lift(0) > 0f && hands.Lift(1) > 0f, "las dos manos sueltas");
                    // 270° en 0,2 s con suavizado: como mucho unos 40° por cuadro
                    Assert.Less(Mathf.Abs(hands.Angle(0) - left), 40f, "salto de la izquierda");
                    Assert.Less(Mathf.Abs(hands.Angle(1) - right), 40f, "salto de la derecha");
                    left = hands.Angle(0);
                    right = hands.Angle(1);
                    bool now = hands.Lift(0) > 0f || hands.Lift(1) > 0f;
                    if (now && !moving) regrabs++;
                    moving = now;
                }
            Assert.Greater(regrabs, 4, "con 450° tiene que haber mano sobre mano");
            Assert.AreEqual(-90f, hands.Angle(0), 40f);
            Assert.AreEqual(90f, hands.Angle(1), 40f);
        }
    }
}
