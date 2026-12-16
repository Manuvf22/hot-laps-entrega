using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    /// <summary>
    /// Los tests usan siempre el MX-5: sin esto tomaban el auto guardado en PlayerPrefs (el último elegido en el menú).
    /// </summary>
    [SetUpFixture]
    public class TestDataFixture
    {
        private CarData previous;

        [OneTimeSetUp]
        public void UseMx5()
        {
            previous = CarSpecs.Current;
            // Datos del jugador en una carpeta temporal: los tests no ven ni tocan lo que guardó Manu
            HotLaps.Vehicle.UserData.Isolate(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "HotLapsTests", "edit"));
            CarSpecs.Current = CarData.Mx5;
        }

        [OneTimeTearDown]
        public void Restore()
        {
            CarSpecs.Current = previous;
            HotLaps.Vehicle.UserData.Restore();
        }
    }
}
