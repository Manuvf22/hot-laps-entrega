using System.Collections;
using System.IO;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HotLaps.Tests
{
    /// <summary>La escena de validación entera: correr en la recta de 3 km, pasar, frenar solo y poder cancelar.</summary>
    public class ValidationScenePlayModeTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "validation-scene"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            yield return SceneManager.LoadSceneAsync("Menu");
            GameSettings.CarId = "mx5";   // el auto elegido es estático: no dejarlo cambiado para los tests que siguen
            UserData.Restore();
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator RunOnTheRunwayPassesAndTheCarStops([Values("mx5", "e30")] string id)
        {
            GameSettings.CarId = id;
            yield return SceneManager.LoadSceneAsync("Validation");
            yield return new WaitForSeconds(1.5f);
            var run = Object.FindFirstObjectByType<ValidationRun>();
            var loop = Object.FindFirstObjectByType<RunwayLoop>();

            run.Begin();
            float highest = 0f;
            int loops = 0;
            while (run.State != ValidationRun.Phase.Done)
            {
                yield return null;
                highest = Mathf.Max(highest, run.Car.Body.position.z);
                loops = loop.Loops;
                if (run.Car.Body.position.y < -0.5f) Assert.Fail("el auto se cayó de la pista");
            }
            Assert.Greater(loops, 0, "la recta no se repitió");
            Assert.Less(highest, loop.From + 30f, "el auto pasó de largo el punto de vuelta");
            Assert.IsTrue(run.Passed, $"0-100 {run.ZeroTo100:F2} s, máxima {run.TopSpeedKmh:F1} km/h");

            Time.timeScale = 4f;
            for (float t = 0f; t < 40f && run.Car.UseExternalControls; t += Time.deltaTime) yield return null;
            Time.timeScale = 1f;
            Assert.IsFalse(run.Car.UseExternalControls, "no devolvió los controles");
            Assert.Less(Mathf.Abs(run.Car.ForwardSpeed), 2f, "el auto no frenó solo");

            // Repetir arranca desde la partida y cancelar borra los resultados
            run.Begin();
            Assert.Less(run.Car.Body.position.z, 1f);
            Assert.AreEqual(0, loop.Loops);
            yield return new WaitForSeconds(3f);
            run.Cancel();
            Assert.AreEqual(ValidationRun.Phase.Idle, run.State);
            Assert.IsTrue(float.IsNaN(run.ZeroTo100));
            Assert.AreEqual(1f, Time.timeScale);
        }
    }
}
