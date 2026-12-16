using System.Collections;
using System.IO;
using HotLaps.Track;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace HotLaps.Tests
{
    /// <summary>Con carga en curva ningún vértice de las ruedas (goma ni llanta) queda debajo del piso.</summary>
    public class WheelGroundPlayModeTests
    {
        [SetUp]
        public void SetUp() => UserData.Isolate(Path.Combine(Application.temporaryCachePath, "wheel-ground"));

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            yield return SceneManager.LoadSceneAsync("Menu");
            GameSettings.CarId = "mx5";
            UserData.Restore();
        }

        [UnityTest]
        public IEnumerator LoadedWheelsStayAboveTheGround([Values("mx5", "e30")] string carId)
        {
            GameSettings.CarId = carId;
            yield return SceneManager.LoadSceneAsync("Circuit");
            yield return null;
            var car = Object.FindFirstObjectByType<CarController>();
            Object.FindFirstObjectByType<Pits>().Exit();
            yield return new WaitForSeconds(0.5f);
            car.UseExternalControls = true;
            car.ExternalControls = new CarControls { Throttle = 0.5f, Steer = 0.25f };
            car.SetInitialSpeed(25f, 3);

            var visual = car.GetComponent<CarVisual>();
            float worst = 0f, loaded = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                yield return new WaitForSeconds(0.025f);
                yield return new WaitForEndOfFrame();
                foreach (WheelData w in car.Wheels) loaded = Mathf.Max(loaded, w.TireDeflection);
                foreach (Transform wheel in new[] { visual.WheelFL, visual.WheelFR, visual.WheelRL, visual.WheelRR })
                {
                    MeshFilter filter = wheel.GetComponentInChildren<MeshFilter>();
                    foreach (Vector3 local in filter.sharedMesh.vertices)
                    {
                        Vector3 p = filter.transform.TransformPoint(local);
                        if (UnityEngine.Physics.Raycast(p + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 0.3f,
                                UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            worst = Mathf.Max(worst, hit.point.y - p.y);
                    }
                }
            }
            Assert.Greater(loaded, 0.012f, "la curva no llegó a cargar las ruedas");
            Assert.Less(worst, 0.003f, $"una rueda se hunde {worst * 1000f:F1} mm");
        }
    }
}
