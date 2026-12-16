using System.Collections;
using System.IO;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HotLaps.Tests
{
    /// <summary>Un solo espejo en cada lugar: los vidrios salen de la malla del modelo cuando el modelo los trae.</summary>
    public class MirrorPlayModeTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "mirrors"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            GameSettings.CarId = "mx5";   // el auto elegido es estático: no dejarlo cambiado para los tests que siguen
            UserData.Restore();
        }

        [UnityTest]
        public IEnumerator GlassesComeFromTheModel([Values("mx5", "e30")] string id)
        {
            GameSettings.CarId = id;
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return null;
            yield return null;
            var mirrors = Object.FindFirstObjectByType<CarMirrors>();
            Assert.IsNotNull(mirrors);
            Assert.AreEqual(3, mirrors.Glasses.Count);
            // El MX-5 no trae el espejo interior: ese es el único dibujado
            int drawn = id == "mx5" ? 1 : 0, found = 0;
            foreach (Renderer glass in mirrors.Glasses)
                if (glass.GetComponent<MeshFilter>().sharedMesh.name == "Mirror") found++;
            Assert.AreEqual(drawn, found, "espejos dibujados encima del modelo");
        }
    }
}
