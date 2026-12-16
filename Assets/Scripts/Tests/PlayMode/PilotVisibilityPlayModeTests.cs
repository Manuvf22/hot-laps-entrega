using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using HotLaps.Track;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HotLaps.Tests
{
    /// <summary>El piloto solo se recorta mirando desde sus ojos; en la repetición y el fantasma está entero.</summary>
    public class PilotVisibilityPlayModeTests
    {
        [UnitySetUp]
        public IEnumerator SetUp()
        {
            UserData.Isolate(Path.Combine(Application.temporaryCachePath, "pilot-visibility"));
            yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            yield return SceneManager.LoadSceneAsync("Menu");
            GameSettings.CarId = "mx5";   // el auto elegido es estático: no dejarlo cambiado para los tests que siguen
            UserData.Restore();
        }

        private static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++) yield return null;
        }

        private static SkinnedMeshRenderer[] Skins(Transform pilot)
            => pilot.GetComponentsInChildren<SkinnedMeshRenderer>().Where(r => r.enabled).ToArray();

        private static int Triangles(Transform pilot) => Skins(pilot).Sum(r => r.sharedMesh.triangles.Length / 3);

        [UnityTest]
        public IEnumerator PilotIsWholeOutsideAndInTheReplay([Values("mx5", "e30")] string id)
        {
            GameSettings.CarId = id;
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return Frames(3);
            var car = Object.FindFirstObjectByType<CarController>();
            var driver = car.GetComponent<DriverBody>();
            var rig = Object.FindFirstObjectByType<CameraRig>();
            var ghost = Object.FindFirstObjectByType<GhostCar>();
            var replay = Object.FindFirstObjectByType<LapReplay>();
            Transform pilot = driver.PilotRoot;

            rig.Current = CameraRig.Mode.Chase;
            yield return Frames(2);
            int whole = Triangles(pilot);
            rig.Current = CameraRig.Mode.Cockpit;
            yield return Frames(2);
            Assert.Less(Triangles(pilot), whole, "en cabina se recortan cabeza y torso");

            // Una vuelta grabada de mentira: 6 s avanzando y doblando desde la posición del auto
            var lap = new GhostLap();
            Vector3 start = car.transform.position;
            Quaternion rotation = car.transform.rotation;
            for (int i = 0; i <= 120; i++)
            {
                float t = i * GhostCar.SampleInterval;
                Quaternion turn = rotation * Quaternion.Euler(0f, 4f * t, 0f);
                lap.Add(t, start + turn * Vector3.forward * (6f * t), turn);
            }
            typeof(GhostCar).GetProperty("Last").SetValue(ghost, lap, BindingFlags.NonPublic | BindingFlags.Instance, null, null, null);
            typeof(GhostCar).GetProperty("Best").SetValue(ghost, lap, BindingFlags.NonPublic | BindingFlags.Instance, null, null, null);
            yield return Frames(3);
            var ghostRoot = GameObject.Find("Ghost");
            Transform ghostCopy = ghostRoot != null ? ghostRoot.transform
                : Resources.FindObjectsOfTypeAll<BakedMeshes>().Select(b => b.transform).First();
            Assert.Greater(ghostCopy.GetComponent<BakedMeshes>().Meshes.Count, 0, "el fantasma no tiene el cuerpo del piloto");

            // El cuerpo horneado queda del tamaño de una persona sentada, no en otra escala
            bool active = ghostCopy.gameObject.activeSelf;
            ghostCopy.gameObject.SetActive(true);
            foreach (MeshFilter filter in ghostCopy.GetComponentsInChildren<MeshFilter>())
                if (ghostCopy.GetComponent<BakedMeshes>().Meshes.Contains(filter.sharedMesh))
                {
                    Bounds b = filter.GetComponent<Renderer>().bounds;
                    Assert.Less(Vector3.Distance(b.center, ghostCopy.position), 1.6f, filter.name + " fuera del auto");
                    Assert.That(Mathf.Max(b.size.x, b.size.y, b.size.z), Is.InRange(0.01f, 2f), filter.name + " mal escalado");
                }
            ghostCopy.gameObject.SetActive(active);

            replay.Play();
            yield return new WaitForSecondsRealtime(1.5f);
            Assert.IsTrue(pilot.IsChildOf(LapReplay.ReplayCar), "el piloto no está en la copia");
            Assert.AreEqual(whole, Triangles(pilot), "en la repetición tiene que estar entero");
            Assert.IsTrue(Skins(pilot).All(r => r.gameObject.activeInHierarchy));
            replay.Stop();
            yield return Frames(2);
            Assert.IsTrue(pilot != null && pilot.parent == car.transform, "el piloto no volvió al auto");
            Assert.Less(Triangles(pilot), whole, "de vuelta en cabina");
        }
    }
}
