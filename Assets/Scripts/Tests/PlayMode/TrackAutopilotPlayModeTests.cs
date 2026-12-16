using System.Collections.Generic;
using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Vehicle;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    /// <summary>
    /// Prueba sin piloto en cada circuito: el piloto automático de depuración (F9) da dos vueltas seguidas a 60 km/h.
    /// Physics.Simulate(0,005) a mano, como CircuitPlayModeTests.
    /// </summary>
    public class TrackAutopilotPlayModeTests
    {
        private const float Dt = 0.005f;
        private const float MaxSpeed = 60f / 3.6f;   // m/s
        private GameObject trackRoot, sessionGo;
        private CarController car;
        private TrackSession session;
        private TrackDefinition def;
        private TrackPath path;
        private float time;

        private void Build(string id, float metersBeforeFinish = 30f, float lateral = 0f)
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            def = TrackCatalog.Get(id);
            path = def.Path;
            trackRoot = new GameObject("Track");
            TrackBuilder.Build(trackRoot.transform, def, path, default);
            (Vector3 p, Quaternion r) = TrackSession.StartPose(path, def.FinishDistance, metersBeforeFinish);
            if (lateral != 0f)
            {
                // Desplazado desde el vamos (mover el auto ya creado lo dispara al aire): misma altura sobre el piso.
                UnityEngine.Physics.SyncTransforms();
                float s = path.WrapDistance(def.FinishDistance - metersBeforeFinish);
                Vector3 centre = path.PositionAt(s);
                Vector3 side = centre + Vector3.Cross(Vector3.up, path.ForwardAt(s)).normalized * lateral;
                Assert.IsTrue(UnityEngine.Physics.Raycast(side + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 60f), "sin piso en la largada");
                p = hit.point + (p - centre);
            }
            Spawn(p, r);
        }

        private void Spawn(Vector3 p, Quaternion r)
        {
            car = CarController.CreatePrimitiveCar(p, r);
            car.UseExternalControls = true;
            car.DrawGizmos = false;
            car.Setup.Set(ParamId.Abs, 1f);
            car.Setup.Set(ParamId.TractionControl, 1f);
            sessionGo = new GameObject("TrackSession");
            sessionGo.SetActive(false);
            session = sessionGo.AddComponent<TrackSession>();
            session.TrackId = def.Id;
            session.Car = car;
            sessionGo.SetActive(true);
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

        private void Step(float lateralTarget = 0f, float maxSpeed = MaxSpeed)
        {
            car.ExternalControls = Autopilot.Drive(path, session.Distance, car.transform, car.Speed, maxSpeed, lateralTarget);
            // Casi parado y con el volante a fondo, el piloto da 15 % de acelerador y el auto no arranca.
            if (car.Speed < 3f && car.ExternalControls.Brake < 0.05f)
            {
                CarControls c = car.ExternalControls;
                c.Throttle = 1f;
                car.ExternalControls = c;
            }
            car.Step(Dt);
            UnityEngine.Physics.Simulate(Dt);
            time += Dt;
            session.Step(time);
        }

        [TestCase(TrackCatalog.OwnId)]
        [TestCase(TrackCatalog.LagunaSecaId)]
        public void AutopilotRidesTheKerbsWithoutJumping(string id)
        {
            Build(id);
            float half = def.Width * 0.5f;
            var laps = new List<LapResult>();
            session.Timer.LapCompleted += laps.Add;

            int airborne = 0, worstAirborne = 0, onKerb = 0;
            float maxRise = 0f, fastestOnKerb = 0f, travelled = 0f, lastS = session.Distance, shake = 0f;
            while (travelled < path.Length && time < 250f)
            {
                // En las curvas, medio auto arriba del piano de adentro
                float k = path.Curvature(Mathf.RoundToInt(session.Distance / path.Step) % path.Count);
                float target = Mathf.Abs(k) > TrackBuilder.CurbMinCurvature ? Mathf.Sign(k) * (half - 0.1f) : 0f;
                Step(target);        // a la velocidad que el piloto sostiene en todo el circuito (60 km/h)
                travelled += Mathf.Max(0f, path.DeltaDistance(lastS, session.Distance));
                lastS = session.Distance;
                bool any = false, kerb = false;
                foreach (WheelData w in car.Wheels)
                {
                    any |= w.Grounded;
                    if (!w.Grounded || w.Surface != SurfaceType.Curb) continue;
                    kerb = true;
                    shake = Mathf.Max(shake, Mathf.Abs(w.CompressionSpeed));
                }
                airborne = any ? 0 : airborne + 1;
                worstAirborne = Mathf.Max(worstAirborne, airborne);
                maxRise = Mathf.Max(maxRise, Vector3.Dot(car.Body.linearVelocity, car.transform.up));
                if (!kerb) continue;
                onKerb++;
                fastestOnKerb = Mathf.Max(fastestOnKerb, car.Speed);
            }

            Debug.Log($"piano {id}: {onKerb * Dt:F1} s arriba, máx {fastestOnKerb * 3.6f:F0} km/h, sacudida {shake:F2} m/s, " +
                      $"subida {maxRise:F2} m/s, sin ruedas {worstAirborne * Dt * 1000f:F0} ms, recorrió {travelled:F0} m");
            Assert.GreaterOrEqual(travelled, path.Length, "no completó la vuelta");
            Assert.Greater(onKerb * Dt, 2f, "casi no pisó pianos");
            Assert.Greater(shake, 0.1f, "el relieve no llega a la suspensión");
            Assert.Less(worstAirborne * Dt, 0.1f, "el auto saltó");
            Assert.Less(maxRise, 0.8f, "el piano lo tira hacia arriba");
        }

        /// <summary>Recta de 300 m con piano bajo las ruedas derechas, a 162 km/h, sosteniendo la línea como un piloto.</summary>
        [TestCase(Kerb.Rounded)]
        [TestCase(Kerb.Teeth)]
        public void StraightKerbAtRacingSpeedShakesWithoutLaunching(Kerb kerb)
        {
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            trackRoot = new GameObject("Kerb");
            var ground = GameObject.CreatePrimitive(PrimitiveType.Cube);
            ground.transform.SetParent(trackRoot.transform);
            ground.transform.position = new Vector3(0f, -0.5f, 150f);
            ground.transform.localScale = new Vector3(30f, 1f, 420f);

            const int columns = 7;
            const float step = 0.06f, inner = 0.15f;   // m: el borde del piano queda entre las ruedas
            int rows = Mathf.CeilToInt(300f / step);
            var v = new Vector3[(rows + 1) * columns];
            var t = new int[rows * (columns - 1) * 6];
            for (int r = 0, n = 0; r <= rows; r++)
            {
                float s = r * step, end = Mathf.Min(s, 300f - s);
                for (int c = 0; c < columns; c++)
                {
                    float a = KerbProfile.Width * c / (columns - 1);
                    v[r * columns + c] = new Vector3(inner + a, 0.001f + KerbProfile.Height(kerb, s, a, end), s);
                    if (r == rows || c == columns - 1) continue;
                    int near = r * columns + c, next = near + columns;
                    t[n++] = near; t[n++] = next; t[n++] = next + 1;
                    t[n++] = near; t[n++] = next + 1; t[n++] = near + 1;
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32, vertices = v, triangles = t };
            var go = new GameObject("Relief");
            go.transform.SetParent(trackRoot.transform);
            go.AddComponent<MeshCollider>().sharedMesh = mesh;

            car = CarController.CreatePrimitiveCar(new Vector3(0f, 0.6f, -20f), Quaternion.identity);
            car.UseExternalControls = true;
            car.DrawGizmos = false;
            UnityEngine.Physics.SyncTransforms();
            void Run(float seconds)
            {
                for (int i = 0; i < seconds / Dt; i++)
                {
                    car.Step(Dt);
                    UnityEngine.Physics.Simulate(Dt);
                }
            }
            Run(1.5f);
            car.Body.linearVelocity = Vector3.forward * 45f;

            float shake = 0f, rise = 0f, worstAir = 0f, air = 0f;
            int onRelief = 0;
            while (car.transform.position.z < 290f && onRelief < 4000)
            {
                // Con dos ruedas arriba el auto queda inclinado y deriva: se corrige con el volante según posición y rumbo
                float steer = -0.01f * car.transform.position.x - 0.5f * car.transform.forward.x;
                car.ExternalControls = new CarControls { Throttle = 0.4f, Steer = Mathf.Clamp(steer, -0.2f, 0.2f) };
                car.Step(Dt);
                UnityEngine.Physics.Simulate(Dt);
                if (car.transform.position.z < 5f) continue;
                onRelief++;
                bool any = false;
                foreach (WheelData w in car.Wheels)
                {
                    any |= w.Grounded;
                    if (!w.Left && w.Grounded) shake = Mathf.Max(shake, Mathf.Abs(w.CompressionSpeed));
                }
                air = any ? 0f : air + Dt;
                worstAir = Mathf.Max(worstAir, air);
                rise = Mathf.Max(rise, car.Body.linearVelocity.y);
            }
            Object.DestroyImmediate(mesh);

            Debug.Log($"recta {kerb}: sacudida {shake:F2} m/s, subida {rise:F2} m/s, sin ruedas {worstAir * 1000f:F0} ms, " +
                      $"desvío {car.transform.position.x:F2} m");
            Assert.Greater(car.transform.position.z, 250f, "no recorrió el piano");
            Assert.Greater(shake, 0.1f, "el relieve no llega a la suspensión");
            Assert.Less(worstAir, 0.05f, "el auto saltó");
            Assert.Less(rise, 0.8f, "el piano lo tira hacia arriba");
            Assert.Less(Mathf.Abs(car.transform.position.x), 3f, "el piano lo saca de la recta");
        }

        /// <summary>Altura del auto y de la línea central en el tramo [s0, s1] de una vuelta.</summary>
        private struct Climb
        {
            public float CarStart, CarEnd, PathStart, PathEnd, MaxGap;
            public bool Seen;
        }

        [TestCase(TrackCatalog.OwnId)]
        [TestCase(TrackCatalog.LagunaSecaId)]
        public void AutopilotDrivesTwoValidLapsAt60(string id)
        {
            Build(id);
            float half = def.Width * 0.5f + TrackBuilder.CurbWidth;
            var laps = new List<LapResult>();
            session.Timer.LapCompleted += laps.Add;

            float maxLateral = 0f, maxGap = 0f, maxSpeed = 0f;
            float checkTime = 10f, checkDistance = 0f, travelled = 0f, lastS = session.Distance;
            bool laguna = id == TrackCatalog.LagunaSecaId;
            // Corkscrew: 140 m desde la entrada del T8; subida al T6: 300 m antes de su salida (ver validacion.txt).
            float corkS = laguna ? def.Landmarks["corkscrew"] : 0f;
            float t6S = laguna ? def.Landmarks["t6Exit"] : 0f;
            var cork = new Climb();
            var t6 = new Climb();

            while (laps.Count < 2)
            {
                Assert.Less(time, 900f, $"no terminó 2 vueltas (s = {session.Distance:F0} m, vueltas {laps.Count})");
                Step();
                Vector3 pos = car.transform.position;
                Assert.IsFalse(float.IsNaN(pos.x + pos.y + pos.z + car.Speed), $"NaN en t = {time:F2} s");

                float ds = path.DeltaDistance(lastS, session.Distance);
                lastS = session.Distance;
                travelled += ds;
                if (!session.Timer.Running) continue;

                maxLateral = Mathf.Max(maxLateral, Mathf.Abs(session.Lateral));
                maxSpeed = Mathf.Max(maxSpeed, car.Speed);
                float gap = pos.y - path.HeightAt(session.Distance);
                maxGap = Mathf.Max(maxGap, Mathf.Abs(gap));
                if (laguna)
                {
                    Follow(ref cork, corkS, corkS + 140f, pos.y);
                    Follow(ref t6, t6S - 300f, t6S, pos.y);
                }
                // Trabado: en cada ventana de 10 s tiene que avanzar al menos 50 m.
                if (time >= checkTime)
                {
                    Assert.Greater(travelled - checkDistance, 50f, $"quedó trabado cerca de s = {session.Distance:F0} m");
                    checkDistance = travelled;
                    checkTime += 10f;
                }
            }

            string summary = "";
            foreach (LapResult lap in laps)
            {
                float sum = lap.Sectors[0] + lap.Sectors[1] + lap.Sectors[2];
                summary += $"V{lap.Number} {lap.Time:F2} s ({lap.Sectors[0]:F2} + {lap.Sectors[1]:F2} + {lap.Sectors[2]:F2}) {lap.InvalidReason}; ";
                Assert.IsTrue(lap.Valid, $"vuelta {lap.Number} inválida: {lap.InvalidReason}");
                Assert.AreEqual(lap.Time, sum, 1e-3f, "los sectores no suman el total");
            }
            Debug.Log($"[Piloto {id}] {summary}desvío lateral máx {maxLateral:F1} m, altura auto−pista máx {maxGap:F2} m, " +
                      $"vel. máx {maxSpeed * 3.6f:F0} km/h");
            Assert.AreEqual(2, laps[1].Number - laps[0].Number + 1, "las vueltas no son seguidas");
            Assert.Less(maxLateral, half, "se fue de la pista");
            Assert.Less(maxGap, 1.0f, "el auto se separó de la altura de la pista (cayó o voló)");
            Assert.Less(maxSpeed, MaxSpeed + 1f, "pasó el límite de 60 km/h");

            if (laguna)
            {
                Debug.Log($"[Laguna] Corkscrew: auto {cork.CarStart:F1} → {cork.CarEnd:F1} m, pista {cork.PathStart:F1} → {cork.PathEnd:F1} m; " +
                          $"T6: auto {t6.CarStart:F1} → {t6.CarEnd:F1} m, pista {t6.PathStart:F1} → {t6.PathEnd:F1} m");
                Assert.IsTrue(cork.Seen && t6.Seen, "no pasó por el Corkscrew o el T6");
                Assert.Greater(cork.CarStart - cork.CarEnd, 12f, "no bajó el Corkscrew");
                Assert.AreEqual(cork.PathStart - cork.PathEnd, cork.CarStart - cork.CarEnd, 1.0f, "la bajada del auto no sigue a la pista");
                Assert.Greater(t6.CarEnd - t6.CarStart, 5f, "no subió al T6");
                Assert.AreEqual(t6.PathEnd - t6.PathStart, t6.CarEnd - t6.CarStart, 1.0f, "la subida del auto no sigue a la pista");
            }
        }

        private void Follow(ref Climb c, float s0, float s1, float carY)
        {
            float s = path.WrapDistance(session.Distance);
            float a = path.WrapDistance(s0), b = path.WrapDistance(s1);
            bool inside = a < b ? s >= a && s <= b : s >= a || s <= b;
            if (!inside) return;
            if (!c.Seen)
            {
                c.Seen = true;
                c.CarStart = carY;
                c.PathStart = path.HeightAt(s);
            }
            c.CarEnd = carY;
            c.PathEnd = path.HeightAt(s);
        }

        [TestCase(TrackCatalog.OwnId)]
        [TestCase(TrackCatalog.LagunaSecaId)]
        public void FourWheelsOffInvalidatesTheLap(string id)
        {
            Build(id);
            while (!session.Timer.Running && time < 30f) Step();
            Assert.IsTrue(session.Timer.Running, "no arrancó el crono");
            Assert.IsFalse(session.Timer.CurrentInvalid);

            // Al pasto, del lado que tenga más lugar al salir de la meta.
            int i = Mathf.RoundToInt(session.Distance / path.Step);
            float side = TrackBuilder.FreeWidth(path, -1f)[i] >= TrackBuilder.FreeWidth(path, 1f)[i] ? -1f : 1f;
            float target = side * (def.Width * 0.5f + TrackBuilder.CurbWidth + 4f);
            bool wasOff = false;
            for (float t = 0f; t < 6f; t += Dt)
            {
                // El pasto agarra 0,55 g: se dobla a lo sumo a 0,35 g. La paralela tiene otro radio (por dentro R − o); para cada
                // punto de los próximos 100 m, v = √(0,35·g·R + 2·a·d) frenando a a = 2 m/s². En las rectas, 60 km/h.
                float speed = MaxSpeed;
                for (float d = 0f; d <= 100f; d += 2f)
                {
                    float c = path.Curvature(Mathf.RoundToInt(path.WrapDistance(session.Distance + d) / path.Step));
                    if (Mathf.Abs(c) < 1e-3f) continue;
                    float radius = Mathf.Max(4f, 1f / Mathf.Abs(c) - target * Mathf.Sign(c));
                    speed = Mathf.Min(speed, Mathf.Sqrt(0.35f * CarSpecs.Gravity * radius + 2f * 2f * d));
                }
                Step(target, speed);
                wasOff |= session.OffTrack;
            }
            Debug.Log($"[Límites {id}] lateral {session.Lateral:F1} m, afuera {wasOff}, inválida {session.Timer.CurrentInvalid} ({session.Timer.InvalidReason})");
            Assert.IsTrue(wasOff, "nunca quedaron las 4 ruedas afuera");
            Assert.IsTrue(session.Timer.CurrentInvalid);
            Assert.AreEqual("4 ruedas afuera", session.Timer.InvalidReason);
        }

        /// <summary>
        /// Fuera de la pista: una vuelta a 60 km/h desplazado 4, 8 y 15 m del borde del asfalto, a cada lado. El piso no puede
        /// tener escalones: ninguna rueda supera 3 veces su carga estática y el auto no queda más de 0,3 s en el aire.
        /// </summary>
        [Test]
        public void OffTrackLapHasNoSteps(
            [Values(TrackCatalog.OwnId, TrackCatalog.LagunaSecaId)] string id,
            [Values(-15f, -8f, -4f, 0f, 4f, 8f, 15f)] float offset)
        {
            float lateral = offset == 0f ? 0f : Mathf.Sign(offset) * (TrackCatalog.Get(id).Width * 0.5f + Mathf.Abs(offset));
            Build(id, lateral: lateral);
            // Se mide el piso: sin barreras, para que un derrape del piloto automático en el pasto no termine contra ellas.
            foreach (Transform child in trackRoot.transform)
                if (child.name.StartsWith("Barrier")) child.gameObject.SetActive(false);
            float travelled = 0f, lastS = session.Distance, air = 0f, maxAir = 0f, maxLoad = 0f, loadS = 0f, airS = 0f;
            float checkTime = 60f, checkDistance = 0f;
            while (travelled < path.Length)
            {
                Assert.Less(time, 800f, $"no completó la vuelta (s = {session.Distance:F0} m)");
                // Del lado de adentro de una curva cerrada la paralela se pliega: se limita a 1 − o·κ ≥ 0,3.
                float ahead = session.Distance + 6f + 0.45f * car.Speed;
                float k = path.Curvature(Mathf.RoundToInt(path.WrapDistance(ahead) / path.Step));
                float target = lateral * k > 0.7f ? 0.7f / k : lateral;
                Step(target);

                travelled += path.DeltaDistance(lastS, session.Distance);
                lastS = session.Distance;
                if (time >= checkTime)
                {
                    Assert.Greater(travelled - checkDistance, 30f, $"quedó trabado cerca de s = {session.Distance:F0} m (lateral {session.Lateral:F1} m, {car.Speed * 3.6f:F0} km/h, " +
                        $"altura sobre la pista {car.transform.position.y - path.HeightAt(session.Distance):F2} m, piso {car.Wheels[0].Surface}{car.Wheels[0].Grounded} g {car.GearLabel} th {car.ExternalControls.Throttle:F2} br {car.ExternalControls.Brake:F2} st {car.ExternalControls.Steer:F2} up {car.transform.up.y:F2} w {car.Wheels[2].Tire.AngularVelocity:F1} rpm {car.Powertrain.EngineRpm:F0})");
                    checkDistance = travelled;
                    checkTime += 60f;
                }
                if (time < 1f) continue;   // se está apoyando

                bool grounded = false;
                for (int i = 0; i < 4; i++)
                {
                    WheelData w = car.Wheels[i];
                    grounded |= w.Grounded;
                    float ratio = w.Fz / car.Setup.StaticWheelLoad(i < 2);
                    if (ratio > maxLoad) { maxLoad = ratio; loadS = session.Distance; }
                }
                air = grounded ? 0f : air + Dt;
                if (air > maxAir) { maxAir = air; airS = session.Distance; }
            }
            Debug.Log($"[Pasto {id} {offset:+0;-0} m] carga máx {maxLoad:F2}× (s = {loadS:F0}), en el aire máx {maxAir:F2} s (s = {airS:F0})");
            Assert.LessOrEqual(maxLoad, 3f, $"golpe cerca de s = {loadS:F0} m");
            Assert.LessOrEqual(maxAir, 0.3f, $"voló cerca de s = {airS:F0} m");
        }

        /// <summary>Frenado (caja manual, freno a fondo) en la pendiente más empinada de Laguna Seca: deriva &lt; 5 cm en 5 s.</summary>
        [Test]
        public void BrakedOnSteepestLagunaSlopeHolds()
        {
            def = TrackCatalog.Get(TrackCatalog.LagunaSecaId);
            path = def.Path;
            UnityEngine.Physics.simulationMode = SimulationMode.Script;
            trackRoot = new GameObject("Track");
            TrackBuilder.Build(trackRoot.transform, def, path, default);

            // Pendiente con base de 10 m: (y(s+10) − y(s)) / 10.
            float steepS = 0f, steep = 0f;
            for (float s = 0f; s < path.Length; s += 1f)
            {
                float g = (path.HeightAt(s + 10f) - path.HeightAt(s)) / 10f;
                if (Mathf.Abs(g) > Mathf.Abs(steep)) { steep = g; steepS = s + 5f; }
            }
            Vector3 p = path.PositionAt(steepS);
            Spawn(p + Vector3.up * 0.05f, Quaternion.LookRotation(path.ForwardAt(steepS), Vector3.up));
            car.Powertrain.Automatic = false;   // con la automática, freno pisado y detenido pone reversa (R4)
            car.ExternalControls = new CarControls { Brake = 1f };
            for (float t = 0f; t < 1f; t += Dt) { car.Step(Dt); UnityEngine.Physics.Simulate(Dt); }   // se apoya

            Vector3 start = car.transform.position;
            for (float t = 0f; t < 5f; t += Dt) { car.Step(Dt); UnityEngine.Physics.Simulate(Dt); }
            float drift = (car.transform.position - start).magnitude;
            Debug.Log($"[Laguna pendiente] {steep * 100f:F1} % en s = {steepS:F0} m, deriva {drift * 100f:F2} cm");
            Assert.Less(drift, 0.05f);
        }
    }
}
