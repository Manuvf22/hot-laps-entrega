using System.IO;
using HotLaps.Logging;
using HotLaps.Physics;
using HotLaps.UI;
using HotLaps.Track;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;

namespace HotLaps.Tests
{
    /// <summary>El auto real en el circuito real, con Physics.Simulate(0,005) a mano.</summary>
    public class CircuitPlayModeTests
    {
        private const float Dt = 0.005f;
        private GameObject trackRoot, sessionGo;
        private CarController car;
        private TrackSession session;
        private TrackPath path;
        private float time;

        [SetUp]
        public void SetUp()
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            path = TrackPath.FromLayout(TrackLayout.Default);
            trackRoot = new GameObject("Track");
            TrackBuilder.Build(trackRoot.transform, TrackLayout.Default, path, default);
            (Vector3 p, Quaternion r) = TrackSession.StartPose(path, 30f);
            car = CarController.CreatePrimitiveCar(p, r);
            car.UseExternalControls = true;
            car.DrawGizmos = false;
            // El piloto automático es un robot de prueba simple: con ABS y TC no necesita dosificar como una persona.
            car.Setup.Set(ParamId.Abs, 1f);
            car.Setup.Set(ParamId.TractionControl, 1f);
            sessionGo = new GameObject("TrackSession");
            session = sessionGo.AddComponent<TrackSession>();
            session.Car = car;
            UnityEngine.Physics.SyncTransforms();
            time = 0f;
        }

        [TearDown]
        public void TearDown()
        {
            if (sessionGo != null) Object.DestroyImmediate(sessionGo);
            if (car != null) Object.DestroyImmediate(car.gameObject);
            if (trackRoot != null) Object.DestroyImmediate(trackRoot);
            UnityEngine.Physics.simulationMode = SimulationMode.FixedUpdate;
        }

        private void Step()
        {
            car.Step(Dt);
            UnityEngine.Physics.Simulate(Dt);
            time += Dt;
            session.Step(time);
        }

        /// <summary>
        /// Piloto automático simple para el test: persecución pura sobre la línea central
        /// (δ = atan(2·L·sen α / ld)) y velocidad objetivo que respeta la curva y la frenada que viene:
        /// v = min sobre los próximos 150 m de √(v_curva² + 2·a·d), con v_curva = √(μ·g·R).
        /// </summary>
        private CarControls Autopilot(float lateralTarget = 0f)
        {
            float s = session.Distance;
            float v = car.Speed;
            float lookahead = 6f + 0.45f * v;
            Vector3 target = path.PositionAt(s + lookahead) + Vector3.Cross(Vector3.up, path.ForwardAt(s + lookahead)) * lateralTarget;
            Vector3 local = car.transform.InverseTransformPoint(target);
            float alpha = Mathf.Atan2(local.x, local.z);
            float delta = Mathf.Atan(2f * CarSpecs.Wheelbase * Mathf.Sin(alpha) / lookahead);
            float steer = Mathf.Clamp(delta / CarSpecs.MaxSteerAngle, -1f, 1f);

            const float mu = 0.65f, brakeDecel = 4f;
            float vTarget = 55f;
            for (float d = 0f; d <= 150f; d += 2f)
            {
                float k = Mathf.Abs(path.Curvature(Mathf.RoundToInt((s + d) / path.Step)));
                if (k < 1e-4f) continue;
                float vCurve = Mathf.Sqrt(mu * CarSpecs.Gravity / k);
                vTarget = Mathf.Min(vTarget, Mathf.Sqrt(vCurve * vCurve + 2f * brakeDecel * d));
            }
            // Círculo de adherencia a ojo: con mucha dirección, poco acelerador y poco freno.
            float grip = Mathf.Clamp01(1.2f - 2f * Mathf.Abs(steer));
            return new CarControls
            {
                Steer = steer,
                Throttle = Mathf.Min(Mathf.Clamp01((vTarget - v) * 0.3f), Mathf.Max(grip, 0.15f)),
                Brake = Mathf.Min(Mathf.Clamp01((v - vTarget) * 0.3f), Mathf.Max(grip, 0.1f))
            };
        }

        [Test]
        public void AutopilotCompletesAValidLap()
        {
            float maxLateral = 0f, nextTrace = 0f;
            var trace = new System.Text.StringBuilder("[Traza piloto] t s lateral v dir | ");
            while (!session.Timer.LastLap.HasValue && time < 300f)
            {
                car.ExternalControls = Autopilot();
                Step();
                if (session.Timer.Running) maxLateral = Mathf.Max(maxLateral, Mathf.Abs(session.Lateral));
                if (time >= nextTrace)
                {
                    nextTrace += 1f;
                    trace.Append($"{time:F0} {session.Distance:F0} {session.Lateral:F1} {car.Speed * 3.6f:F0} {car.ExternalControls.Steer:F2} | ");
                }
            }
            Debug.Log(trace.ToString());

            Assert.IsTrue(session.Timer.LastLap.HasValue, $"no terminó la vuelta (s = {session.Distance:F0} m, t = {time:F0} s)");
            LapResult lap = session.Timer.LastLap.Value;
            float sum = lap.Sectors[0] + lap.Sectors[1] + lap.Sectors[2];
            Debug.Log($"[Vuelta piloto] {lap.Time:F3} s = {lap.Sectors[0]:F3} + {lap.Sectors[1]:F3} + {lap.Sectors[2]:F3}, " +
                      $"válida {lap.Valid} {lap.InvalidReason}, máx. desvío lateral {maxLateral:F1} m");
            Assert.IsTrue(lap.Valid, lap.InvalidReason);
            Assert.AreEqual(lap.Time, sum, 1e-3f, "los sectores no suman el total");
            Assert.That(lap.Time, Is.InRange(60f, 180f));
        }

        [Test]
        public void FourWheelsOffInvalidatesTheLap()
        {
            // Pasa la meta por el centro y después se va al pasto de la izquierda (adentro de la recta no hay barrera cerca).
            while (!session.Timer.Running && time < 30f)
            {
                car.ExternalControls = Autopilot();
                Step();
            }
            Assert.IsTrue(session.Timer.Running, "no arrancó el crono");
            Assert.IsFalse(session.Timer.CurrentInvalid);

            bool wasOff = false;
            for (float t = 0f; t < 6f; t += Dt)
            {
                car.ExternalControls = Autopilot(-14f);   // 14 m a la izquierda del centro: pasto
                Step();
                wasOff |= session.OffTrack;
            }
            Debug.Log($"[Límites] lateral {session.Lateral:F1} m, afuera {wasOff}, inválida {session.Timer.CurrentInvalid} ({session.Timer.InvalidReason})");
            Assert.IsTrue(wasOff, "nunca quedaron las 4 ruedas afuera");
            Assert.IsTrue(session.Timer.CurrentInvalid);
            Assert.AreEqual("4 ruedas afuera", session.Timer.InvalidReason);
        }

        [Test]
        public void SetupChangeAppliesWithoutRestartingTheLap()
        {
            while ((!session.Timer.Running || session.Timer.CurrentLapTime(time) < 3f) && time < 40f)
            {
                car.ExternalControls = Autopilot();
                Step();
            }
            Assert.IsTrue(session.Timer.Running, "no arrancó el crono");
            int lap = session.Timer.LapNumber;
            float lapTime = session.Timer.CurrentLapTime(time);
            CarSetup live = car.Setup;

            // Lo mismo que hace el panel: escribir sobre la instancia que lee el auto.
            var loaded = new CarSetup();
            loaded.ApplyPreset(SetupPreset.Track);
            loaded.Set(ParamId.Mass, 1100f);
            live.CopyFrom(loaded);
            car.ExternalControls = Autopilot();
            Step();

            Assert.AreSame(live, car.Setup);
            Assert.AreEqual(1100f, car.Body.mass, 1e-3f, "el auto no tomó la masa nueva en el paso siguiente");
            Assert.AreEqual(lap, session.Timer.LapNumber, "cambió la vuelta");
            Assert.Greater(session.Timer.CurrentLapTime(time), lapTime, "el tiempo de vuelta se reinició");
            Assert.IsFalse(session.Timer.CurrentInvalid, session.Timer.InvalidReason);
        }

        [Test]
        public void PitsHoldTheCarAndDiscardTheLap()
        {
            var pitsGo = new GameObject("Pits");
            Pits pits = pitsGo.AddComponent<Pits>();
            pits.StartInPits = false;
            pits.Car = car;
            Vector3 spawn = car.transform.position;
            try
            {
                while ((!session.Timer.Running || session.Timer.CurrentLapTime(time) < 3f) && time < 40f)
                {
                    car.ExternalControls = Autopilot();
                    Step();
                }
                Assert.IsTrue(session.Timer.Running, "no arrancó el crono");

                pits.Enter();
                Assert.IsTrue(pits.InPits);
                Assert.IsFalse(session.Timer.Running, "la vuelta en curso no se descartó");
                Assert.Less(Vector3.Distance(car.transform.position, spawn), 0.01f, "no volvió a boxes");
                for (float t = 0f; t < 3f; t += Dt) Step();   // sin tocar ExternalControls: los pone Pits
                Assert.Less(car.Speed, 0.05f, "en boxes el auto se mueve");
                Assert.Less(Vector3.Distance(car.transform.position, spawn), 0.1f, "en boxes el auto se desplazó");
                Assert.IsFalse(session.Timer.Running);

                pits.Exit();
                Assert.IsFalse(pits.InPits);
                Assert.IsFalse(car.UseExternalControls, "al salir el auto tiene que volver al jugador");

                car.UseExternalControls = true;   // el test sigue con el piloto automático
                while (!session.Timer.Running && time < 80f)
                {
                    car.ExternalControls = Autopilot();
                    Step();
                }
                Assert.IsTrue(session.Timer.Running, "al pasar por meta no arrancó una vuelta nueva");
                Assert.IsFalse(session.Timer.CurrentInvalid, session.Timer.InvalidReason);
            }
            finally
            {
                Object.DestroyImmediate(pitsGo);
            }
        }

        [Test]
        public void RestartLapPutsTheCarBeforeTheLineAtFlyingSpeed()
        {
            car.TireTemperature = true;
            session.RestartFlyingLap();
            Assert.AreEqual(TireCompound.OptimalFor(car.Setup.Compound), car.Wheels[0].Temperature, 0.01f, "gomas sin calentar");
            Assert.Greater(car.Wheels[0].BrakeTemperature, BrakeThermal.ColdBelow, "frenos fríos");
            Assert.IsFalse(session.Timer.Running);
            Step();
            float before = session.Path.WrapDistance(session.Definition.FinishDistance - session.Distance);
            Assert.AreEqual(session.RestartBeforeFinish, before, 3f);
            Assert.Greater(car.ForwardSpeed, 25f, "no salió lanzado");
            float start = time;
            while (!session.Timer.Running && time < start + 10f)
            {
                car.ExternalControls = Autopilot();
                Step();
            }
            Assert.IsTrue(session.Timer.Running, "al pasar por meta no arrancó la vuelta");
            Assert.IsFalse(session.Timer.CurrentInvalid, session.Timer.InvalidReason);
        }

        [Test]
        public void TwoWheelsOffDoesNotInvalidate()
        {
            while (!session.Timer.Running && time < 30f)
            {
                car.ExternalControls = Autopilot();
                Step();
            }
            // Ruedas izquierdas en el pasto, derechas en el asfalto: el centro del auto se lleva de a poco al borde.
            bool twoOff = false;
            for (float t = 0f; t < 8f; t += Dt)
            {
                float target = -4.9f * Mathf.Clamp01(t / 4f);
                car.ExternalControls = Autopilot(target);
                Step();
                WheelData[] w = car.Wheels;
                twoOff |= !Surface.IsTrack(w[0].Surface) && !Surface.IsTrack(w[2].Surface)
                          && Surface.IsTrack(w[1].Surface) && Surface.IsTrack(w[3].Surface);
            }
            Debug.Log($"[Límites 2 ruedas] lateral {session.Lateral:F1} m, 2 afuera {twoOff}, inválida {session.Timer.CurrentInvalid}");
            Assert.IsTrue(twoOff, "nunca quedaron justo 2 ruedas afuera");
            Assert.IsFalse(session.Timer.CurrentInvalid, session.Timer.InvalidReason);
        }

        [Test]
        public void TwoLapsWithAChangeWriteAllFilesAndShowResults()
        {
            string root = Path.Combine(Path.GetTempPath(), "HotLapsTest_" + System.Guid.NewGuid().ToString("N"));
            SessionLogger logger = sessionGo.AddComponent<SessionLogger>();
            logger.RootFolder = root;

            var uiGo = new GameObject("Results");
            uiGo.SetActive(false);
            var panelSettings = ScriptableObject.CreateInstance<PanelSettings>();
            uiGo.AddComponent<UIDocument>().panelSettings = panelSettings;
            ResultsScreen results = uiGo.AddComponent<ResultsScreen>();
            results.Logger = logger;
            uiGo.SetActive(true);
            try
            {
                // Vuelta 1 con el setup inicial.
                while (logger.Current == null || logger.Current.Laps.Count < 1)
                {
                    Assert.Less(time, 300f, "no terminó la vuelta 1");
                    car.ExternalControls = Autopilot();
                    Step();
                }
                // Cambio al empezar la vuelta 2: preset Pista (lo que haría el panel) y se confirma.
                var changed = new CarSetup();
                changed.ApplyPreset(SetupPreset.Track);
                changed.Set(ParamId.Abs, 1f);
                changed.Set(ParamId.TractionControl, 1f);
                car.Setup.CopyFrom(changed);
                logger.CommitSetupChanges();
                while (logger.Current.Laps.Count < 2)
                {
                    Assert.Less(time, 600f, "no terminó la vuelta 2");
                    car.ExternalControls = Autopilot();
                    Step();
                }

                SessionLog log = logger.Current;
                Debug.Log($"[Registro] {log.Folder}");

                // cambios.csv: una línea por parámetro que cambió (8 del preset Pista), vuelta 2.
                string[] changes = File.ReadAllLines(log.ChangesFile);
                Assert.AreEqual(SessionLog.ChangesHeader, changes[0]);
                Assert.AreEqual(1 + 8, changes.Length, string.Join("\n", changes));
                for (int i = 1; i < changes.Length; i++)
                {
                    string[] f = changes[i].Split(',');
                    Assert.AreEqual(5, f.Length, changes[i]);
                    Assert.AreEqual("2", f[1]);
                    Assert.IsTrue(float.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _));
                    Assert.IsTrue(float.TryParse(f[4], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _));
                }

                // vueltas.csv: dos vueltas con setups distintos.
                string[] laps = File.ReadAllLines(log.LapsFile);
                Assert.AreEqual(SessionLog.LapsHeader, laps[0]);
                Assert.AreEqual(3, laps.Length, string.Join("\n", laps));
                string[] l1 = laps[1].Split(','), l2 = laps[2].Split(',');
                Assert.AreEqual(8, l1.Length);
                Assert.AreEqual(8, l2.Length);
                Assert.AreEqual("1", l1[0]);
                Assert.AreEqual("2", l2[0]);
                StringAssert.IsMatch(@"^\d\d:\d\d\.\d{3}$", l1[1]);
                Assert.AreNotEqual(l1[7], l2[7], "el cambio no generó un setup nuevo");

                // setups/<id>.json de cada setup usado.
                foreach (string[] l in new[] { l1, l2 })
                    Assert.IsTrue(File.Exists(Path.Combine(log.SetupsFolder, l[7] + ".json")), l[7]);
                CarSetup fromJson = CarSetup.FromJson(File.ReadAllText(Path.Combine(log.SetupsFolder, l2[7] + ".json")));
                Assert.IsTrue(SessionLog.SameValues(changed, fromJson));

                // telemetria_vuelta_N.csv: 10 columnas, 20 Hz, tiempo creciente.
                for (int n = 1; n <= 2; n++)
                {
                    string[] tel = File.ReadAllLines(log.TelemetryFile(n));
                    Assert.AreEqual(TelemetryRecorder.Header, tel[0]);
                    float lapTime = log.Laps[n - 1].Time;
                    Assert.AreEqual(lapTime * TelemetryRecorder.SampleRate, tel.Length - 1, 2f, $"vuelta {n}: no son 20 Hz");
                    float previous = -1f;
                    for (int i = 1; i < tel.Length; i++)
                    {
                        string[] f = tel[i].Split(',');
                        Assert.AreEqual(10, f.Length, tel[i]);
                        float t = float.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture);
                        Assert.Greater(t, previous);
                        previous = t;
                    }
                }

                // Pantalla: abierta, con la diferencia total y por sector y los cambios.
                Assert.IsTrue(results.IsOpen, "no se abrió al terminar la vuelta");
                VisualElement ui = uiGo.GetComponent<UIDocument>().rootVisualElement;
                Assert.IsNotNull(ui.Q("diff-total"), "no muestra la diferencia total");
                for (int i = 1; i <= 3; i++) Assert.IsNotNull(ui.Q($"diff-s{i}"), $"no muestra la diferencia de S{i}");
                string expectedDelta = ResultsScreen.FormatDelta(log.Laps[1].Time - log.Laps[0].Time);
                Assert.AreEqual(expectedDelta, ((Label)ui.Q("diff-total").ElementAt(1)).text);
                Label spring = ui.Q<Label>("change-springFront");
                Assert.IsNotNull(spring, "no muestra el cambio del resorte");
                StringAssert.Contains("28 N/mm → 45 N/mm", spring.text);
                Debug.Log($"[Resultados] {ui.Q<Label>("results-title").text} {expectedDelta}, {spring.text}");

                // Finalizar sesión: las dos vueltas, los 8 cambios y el comparador cada 100 m hasta la meta.
                results.OpenSession();
                Assert.IsTrue(results.IsSessionOpen);
                Assert.IsFalse(results.IsOpen, "el aviso de vuelta tiene que cerrarse");
                Assert.IsNotNull(ui.Q("session-lap-1"), "falta la vuelta 1");
                Assert.IsNotNull(ui.Q("session-lap-2"), "falta la vuelta 2");
                Assert.IsNotNull(ui.Q("session-change-7"), "faltan cambios");
                Assert.IsNull(ui.Q("session-change-8"), "hay cambios de más");
                int points = log.Laps[0].Checkpoints.Length;
                Assert.IsNotNull(ui.Q($"compare-{points - 1}"), "el comparador no llega a la meta");
                results.CloseSession();
                Assert.IsFalse(results.IsSessionOpen);
            }
            finally
            {
                Object.DestroyImmediate(uiGo);
                Object.DestroyImmediate(panelSettings);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }
    }
}
