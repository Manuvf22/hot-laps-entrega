using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    /// <summary>Cubierta en serie con la suspensión: las dos llevan la misma fuerza.</summary>
    public class TireSpringTests
    {
        private const float Preload = 2340f, TireRate = 200000f, WheelRate = 14500f, Damper = 1500f;

        [Test]
        public void SpringAndTireCarryTheSameForce([Values(-0.03f, 0f, 0.04f, 0.1f)] float total)
        {
            // Quieta (x_ant = x): el amortiguador no empuja, resorte + tope = cubierta
            float x = total * 0.9f;
            for (int i = 0; i < 400; i++)
                x = SuspensionModel.SeriesCompression(total, x, 0.005f, Preload, TireRate, WheelRate, Damper, 0f);
            float spring = SuspensionModel.WheelLoad(Preload, WheelRate, Damper, x, 0f, 0f);
            float tire = Preload + TireRate * (total - x);
            Assert.AreEqual(tire, spring, 5f);
        }

        [Test]
        public void TireDoesNotPullTheGround()
        {
            float x = SuspensionModel.SeriesCompression(-0.09f, 0f, 0.005f, Preload, TireRate, WheelRate, Damper, 0f);
            Assert.AreEqual(-0.09f + Preload / TireRate, x, 1e-5f, "en el aire la goma se descarga");
        }
    }
}
