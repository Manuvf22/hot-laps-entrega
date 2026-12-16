using System;
using HotLaps.Physics;
using HotLaps.Track;
using HotLaps.Wheel;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>Estado de una rueda en el mundo (lo lee CarVisual y los gizmos).</summary>
    public sealed class WheelData
    {
        public string Name;
        public bool Front;
        public bool Left;
        public Vector3 LocalCenter;          // centro de la rueda a altura estática, en el espacio del auto
        public readonly TireState Tire = new TireState();
        public bool Grounded;
        public float Compression;            // m, positiva al comprimir
        public float CompressionSpeed;       // m/s
        public float TireDeflection;         // m que se aplasta la goma (Fz / rigidez)
        public float Water;                  // agua bajo la rueda, 0 a 1
        public float TreadWear;              // banda gastada, 0 a 1
        public float Fz, Fx, Fy;             // N
        public float Vx, Vy;                 // m/s en el contacto
        public float Grip;                   // μ · superficie · condición · temperatura
        public float Temperature = float.NaN; // °C de la banda de rodadura (Fase 9e), NaN sin modelo térmico
        public float BrakeTemperature = float.NaN;   // °C del disco (Fase 9h), NaN sin modelo térmico
        public float PadLeft = BrakeThermal.PadThickness;   // mm de pastilla
        public float Dirt;                   // tierra en la goma, 0..1 (TireDirt)
        public float BrakeEnergy;            // J disipados en el paso físico en curso
        public SurfaceType Surface;          // superficie bajo la rueda (vale solo si Grounded)
        public float SpinAngle;              // grados, solo para el visual
        public Vector3 ContactPoint, Normal, Forward, Right;
    }

    /// <summary>
    /// Conecta la física con Unity: raycasts, suspensión, tren motriz y neumáticos aplicados con AddForceAtPosition.
    /// Orden (R3): raycasts → suspensión y barras → tren motriz y frenos → neumáticos y giro → fuerzas → aire.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CarController : MonoBehaviour
    {
        public const int SubSteps = 4;
        public const float ReverseSpeedThreshold = 0.5f;   // m/s
        public const float ReverseHoldTime = 0.25f;        // s con el pedal pisado y detenido
        public const int IgnoreRaycastLayer = 2;
        public static readonly string[] WheelNames = { "FL", "FR", "RL", "RR" };

        public CarInput Input;
        public bool UseExternalControls;
        public CarControls ExternalControls;
        public bool ShowDebug;
        public bool TireTemperature;         // Fase 9e: solo el circuito calienta las cubiertas
        public bool DrawGizmos = true;

        public CarSetup Setup { get; set; } = new CarSetup();

        /// <summary>
        /// Agua local en el circuito: (punto de contacto, metros rodados en el paso) → 0 a 1. Sin circuito, el agua
        /// es la del setup, pareja.
        /// </summary>
        public Func<Vector3, float, float> WaterAt;
        private Compound mountedCompound;
        public IForceFeedback ForceFeedback { get; set; } = new NullForceFeedback();
        public WheelSettings WheelSettings { get; set; }
        public Powertrain Powertrain { get; } = new Powertrain();
        public SteeringFeel Feel { get; } = new SteeringFeel();
        public WheelData[] Wheels { get; } = new WheelData[4];
        public float SteerAngle { get; private set; }      // rad, positivo = derecha
        public float FeedbackOutput { get; private set; }  // −1..1
        /// <summary>Controles que recibió el auto en el último paso (ya suavizados), para el HUD.</summary>
        public CarControls LastControls { get; private set; }
        public float ThrottlePedal { get; private set; }   // 0..1, acelerador real (pedales del interior)
        public float BrakePedal { get; private set; }      // 0..1, freno real después de mapear la reversa (luces de freno)
        public Rigidbody Body => rb;
        public float Speed => rb != null ? rb.linearVelocity.magnitude : 0f;
        public float ForwardSpeed => rb != null ? Vector3.Dot(rb.linearVelocity, transform.forward) : 0f;

        private Rigidbody rb;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private float reverseTimer;
        private bool directionChangeArmed;
        private float lastSteer;

        public static Vector3 WheelLocalCenter(int index)
        {
            bool front = index < 2;
            bool left = index % 2 == 0;
            float track = front ? CarSpecs.TrackFront : CarSpecs.TrackRear;
            float x = (left ? -0.5f : 0.5f) * track;
            float z = (front ? 0.5f : -0.5f) * CarSpecs.Wheelbase;
            return new Vector3(x, CarSpecs.WheelRadius, z);
        }

        private void Awake()
        {
            rb = GetComponent<Rigidbody>();
            if (Input == null) Input = GetComponent<CarInput>();
            WheelSettings ??= WheelSettings.Load();
            ForceFeedback.Connect();

            rb.automaticCenterOfMass = false;
            rb.automaticInertiaTensor = false;
            rb.linearDamping = 0f;
            rb.angularDamping = 0f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.sleepThreshold = 0f;
            rb.maxAngularVelocity = 50f;

            for (int i = 0; i < 4; i++)
            {
                Wheels[i] = new WheelData
                {
                    Name = WheelNames[i], Front = i < 2, Left = i % 2 == 0, LocalCenter = WheelLocalCenter(i)
                };
            }

            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            ApplySetupToBody();
        }

        private void OnDisable() => ForceFeedback?.Stop();

        private void FixedUpdate()
        {
            if (UnityEngine.Physics.simulationMode == SimulationMode.FixedUpdate) Step(Time.fixedDeltaTime);
        }

        /// <summary>Un paso de física del auto. Los tests lo llaman a mano antes de Physics.Simulate.</summary>
        public void Step(float dt)
        {
            ApplySetupToBody();

            CarControls c = UseExternalControls ? ExternalControls : (Input != null ? Input.Consume() : default);
            if (Input != null) Input.Speed = Speed;
            LastControls = c;
            HandleButtons(c);

            (float throttle, float brake) = MapPedals(c, dt);
            ThrottlePedal = throttle;
            BrakePedal = brake;
            SteerAngle = Mathf.Clamp(c.Steer, -1f, 1f) * CarSpecs.MaxSteerAngle;

            UpdateSuspension(dt);
            UpdateWheelFrames();
            if (Setup.TractionControl)
                throttle = BrakeModel.TractionControl(throttle, Wheels[2].Tire.SlipRatio, Wheels[3].Tire.SlipRatio);
            SimulateWheels(throttle, brake, c.Handbrake, c.Clutch, dt);
            ApplyWheelForces();
            ApplyDrag();
            UpdateSteeringFeel(c.Steer, dt);
        }

        public void SetSpawn(Vector3 position, Quaternion rotation)
        {
            spawnPosition = position;
            spawnRotation = rotation;
        }

        /// <summary>Si está, R devuelve el auto a esta pose (en el circuito: el punto de la pista más cercano).</summary>
        public Func<(Vector3 position, Quaternion rotation)> ResetPoseProvider;
        /// <summary>Se dispara cuando el jugador vuelve el auto a la pista (invalida la vuelta, R4).</summary>
        public event Action ResetByPlayer;
        /// <summary>El jugador pidió reiniciar la vuelta (Retroceso); la escucha el circuito.</summary>
        public event Action RestartLapRequested;

        public void ResetToSpawn() => ResetTo(spawnPosition, spawnRotation);

        public void ResetTo(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position, rotation);
            rb.position = position;
            rb.rotation = rotation;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            foreach (WheelData w in Wheels)
            {
                w.Tire.Reset();
                w.Compression = w.CompressionSpeed = 0f;
                w.Dirt = 0f;
                w.TreadWear = 0f;   // gomas nuevas
            }
            Powertrain.Reset();
            Feel.Reset();
        }

        /// <summary>Disco a media banda normal (°C): con esto se sale a una vuelta lanzada.</summary>
        private const float WarmBrakeTemperature = 0.5f * (BrakeThermal.ColdBelow + BrakeThermal.HotFrom);

        /// <summary>Gomas a la temperatura óptima del compuesto y discos en temperatura, como tras una vuelta de salida.</summary>
        public void WarmUp()
        {
            if (!TireTemperature) return;
            foreach (WheelData w in Wheels)
            {
                w.Temperature = TireCompound.OptimalFor(Setup.Compound);
                w.BrakeTemperature = WarmBrakeTemperature;
            }
        }

        /// <summary>Pone el auto andando derecho a una velocidad, con las ruedas girando acompañando (para tests).</summary>
        public void SetInitialSpeed(float speed, int gear)
        {
            rb.linearVelocity = transform.forward * speed;
            foreach (WheelData w in Wheels) w.Tire.AngularVelocity = speed / CarSpecs.WheelRadius;
            Powertrain.SetGear(gear);
        }

        /// <summary>La marcha más baja que a esa velocidad (m/s) deja el motor por debajo de 6500 rpm.</summary>
        public int GearForSpeed(float speed)
        {
            for (int g = 1; g < Powertrain.MaxGear; g++)
            {
                // rpm = v/R · relación de caja · relación final · 60/2π
                float rpm = speed / CarSpecs.WheelRadius * Powertrain.GearRatio(g) * Setup.FinalDrive * 60f / (2f * Mathf.PI);
                if (rpm < 6500f) return g;
            }
            return Powertrain.MaxGear;
        }

        private void ApplySetupToBody()
        {
            rb.mass = Setup.Mass;
            // CG: el reparto delantero define la distancia al eje delantero, a = L · (1 − reparto)
            float distanceFromFront = CarSpecs.Wheelbase * (1f - Setup.FrontWeightFraction);
            rb.centerOfMass = new Vector3(0f, Setup.CgHeight, 0.5f * CarSpecs.Wheelbase - distanceFromFront);
            (float pitch, float yaw, float roll) = Setup.Inertia;
            rb.inertiaTensor = new Vector3(pitch, yaw, roll);
            rb.inertiaTensorRotation = Quaternion.identity;
        }

        private void HandleButtons(in CarControls c)
        {
            if (c.ToggleAutomatic) Powertrain.Automatic = !Powertrain.Automatic;
            if (c.ShiftUp) Powertrain.Shift(+1, Setup.FinalDrive);
            if (c.ShiftDown) Powertrain.Shift(-1, Setup.FinalDrive);
            if (c.ToggleDebug) ShowDebug = !ShowDebug;
            if (c.ResetCar)
            {
                if (ResetPoseProvider != null)
                {
                    (Vector3 position, Quaternion rotation) = ResetPoseProvider();
                    ResetTo(position, rotation);
                }
                else ResetToSpawn();
                ResetByPlayer?.Invoke();
            }
            if (c.RestartLap) RestartLapRequested?.Invoke();
        }

        /// <summary>
        /// Caja automática: la marcha atrás entra con el auto detenido si se suelta S y se vuelve a pisar
        /// (mantener S al frenar hasta parar no la mete). En reversa se invierten los pedales, con la misma regla para W.
        /// </summary>
        private (float throttle, float brake) MapPedals(in CarControls c, float dt)
        {
            float throttle = c.Throttle, brake = c.Brake;
            if (!Powertrain.Automatic) return (throttle, brake);

            bool stopped = Mathf.Abs(ForwardSpeed) < ReverseSpeedThreshold;
            // El pedal que hoy frena (S en marcha adelante, W en reversa) tiene que soltarse ya detenido.
            float stopPedal = Powertrain.Gear == -1 ? c.Throttle : c.Brake;
            if (!stopped) directionChangeArmed = false;
            else if (stopPedal < 0.05f) directionChangeArmed = true;

            bool wantsReverse = directionChangeArmed && Powertrain.Gear >= 1 && stopped && c.Brake > 0.5f && c.Throttle < 0.05f;
            bool wantsForward = directionChangeArmed && Powertrain.Gear == -1 && stopped && c.Throttle > 0.5f && c.Brake < 0.05f;
            reverseTimer = (wantsReverse || wantsForward) ? reverseTimer + dt : 0f;
            if (reverseTimer > ReverseHoldTime)
            {
                Powertrain.SetGear(wantsReverse ? -1 : 1);
                reverseTimer = 0f;
                directionChangeArmed = false;
            }

            return Powertrain.Gear == -1 ? (brake, throttle) : (throttle, brake);
        }

        private void UpdateSuspension(float dt)
        {
            float travel = CarSpecs.SuspensionTravel;
            float radius = CarSpecs.WheelRadius;
            float length = 2f * travel + radius;
            Vector3 up = transform.up;
            // La barra entra en la goma en serie con el valor del paso anterior (antes de tocar las compresiones)
            float barFront = SuspensionModel.AntiRollForce(Setup.AntiRollRateFront, Wheels[0].Compression, Wheels[1].Compression);
            float barRear = SuspensionModel.AntiRollForce(Setup.AntiRollRateRear, Wheels[2].Compression, Wheels[3].Compression);

            // Cambiar de compuesto es montar gomas nuevas
            if (Setup.Compound != mountedCompound)
            {
                mountedCompound = Setup.Compound;
                foreach (WheelData w in Wheels) w.TreadWear = 0f;
            }

            foreach (WheelData w in Wheels)
            {
                bool wasGrounded = w.Grounded;
                float previous = w.Compression;
                Vector3 origin = transform.TransformPoint(w.LocalCenter + Vector3.up * travel);

                if (UnityEngine.Physics.Raycast(origin, -up, out RaycastHit hit, length,
                        UnityEngine.Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    w.Grounded = true;
                    // x = recorrido − (distancia − R): 0 a la altura estática, positiva al comprimir
                    float total = travel - (hit.distance - radius);
                    float rate = w.Front ? Setup.WheelRateFront : Setup.WheelRateRear;
                    // Al aterrizar se usa la velocidad real del punto para no generar un pico en el amortiguador.
                    if (!wasGrounded)
                        previous = total * CarSpecs.TireRate / (CarSpecs.TireRate + rate)
                            + Vector3.Dot(rb.GetPointVelocity(hit.point), up) * dt;
                    w.Compression = SuspensionModel.SeriesCompression(total, previous, dt,
                        Setup.StaticWheelLoad(w.Front), CarSpecs.TireRate, rate,
                        w.Front ? Setup.DamperRateFront : Setup.DamperRateRear,
                        (w.Front ? barFront : barRear) * (w.Left ? 1f : -1f));
                    w.ContactPoint = hit.point;
                    w.Normal = hit.normal;
                    w.Surface = Surface.TypeOf(hit.collider);
                    Compound compound = Setup.Compound;
                    w.Water = Setup.Condition == TrackCondition.Dirt ? 0f
                        : WaterAt != null ? WaterAt(hit.point, Mathf.Abs(Speed) * dt) : Setup.Water;
                    // μ = superficie · compuesto según el agua · aquaplaning (· temperatura · desgaste)
                    w.Grip = Surface.GripFactor(w.Surface) * (Setup.Condition == TrackCondition.Dirt ? 0.6f : 1f)
                        * TireCompound.GripAt(compound, w.Water) * TireCompound.Aquaplaning(compound, w.Water, Speed);
                    if (TireTemperature && !float.IsNaN(w.Temperature))
                        w.Grip *= TireCompound.TemperatureFactor(compound, w.Temperature) * TireCompound.WearFactor(w.TreadWear);
                    // La tierra en la goma resta agarre al volver a la pista
                    if (Surface.IsTrack(w.Surface)) w.Grip *= TireDirt.GripFactor(w.Dirt);
                    w.CompressionSpeed = (w.Compression - previous) / dt;
                }
                else
                {
                    w.Grounded = false;
                    w.Compression = -travel;
                    w.CompressionSpeed = 0f;
                    w.ContactPoint = origin - up * length;
                    w.Normal = up;
                }
            }

            SolveAxle(Wheels[0], Wheels[1], Setup.StaticWheelLoad(true), Setup.WheelRateFront,
                Setup.DamperRateFront, Setup.AntiRollRateFront);
            SolveAxle(Wheels[2], Wheels[3], Setup.StaticWheelLoad(false), Setup.WheelRateRear,
                Setup.DamperRateRear, Setup.AntiRollRateRear);
            foreach (WheelData w in Wheels) w.TireDeflection = w.Fz / CarSpecs.TireRate;
        }

        private static void SolveAxle(WheelData left, WheelData right, float preload, float rate, float damper, float antiRoll)
        {
            float bar = SuspensionModel.AntiRollForce(antiRoll, left.Compression, right.Compression);
            left.Fz = left.Grounded
                ? SuspensionModel.WheelLoad(preload, rate, damper, left.Compression, left.CompressionSpeed, bar) : 0f;
            right.Fz = right.Grounded
                ? SuspensionModel.WheelLoad(preload, rate, damper, right.Compression, right.CompressionSpeed, -bar) : 0f;
        }

        private void UpdateWheelFrames()
        {
            Quaternion steer = Quaternion.AngleAxis(SteerAngle * Mathf.Rad2Deg, transform.up);
            foreach (WheelData w in Wheels)
            {
                Vector3 heading = w.Front ? steer * transform.forward : transform.forward;
                w.Forward = Vector3.ProjectOnPlane(heading, w.Normal).normalized;
                w.Right = Vector3.Cross(w.Normal, w.Forward);
                Vector3 v = rb.GetPointVelocity(w.ContactPoint);
                w.Vx = Vector3.Dot(v, w.Forward);
                w.Vy = Vector3.Dot(v, w.Right);
            }
        }

        private void SimulateWheels(float throttle, float brake, float handbrake, float clutch, float dt)
        {
            float sub = dt / SubSteps;
            TireModel tire = TireModel.Default;
            Span<float> fx = stackalloc float[4];
            Span<float> fy = stackalloc float[4];

            for (int s = 0; s < SubSteps; s++)
            {
                PowertrainOutput drive = Powertrain.Step(new PowertrainInput
                {
                    Throttle = throttle,
                    ClutchPedal = clutch,
                    WheelOmegaLeft = Wheels[2].Tire.AngularVelocity,
                    WheelOmegaRight = Wheels[3].Tire.AngularVelocity,
                    PowerScale = Setup.PowerScale,
                    FinalDrive = Setup.FinalDrive,
                    DifferentialLock = Setup.DifferentialLock,
                    VehicleSpeed = ForwardSpeed
                }, sub);

                for (int i = 0; i < 4; i++)
                {
                    WheelData w = Wheels[i];
                    float brakeTorque = BrakeModel.WheelBrakeTorque(Setup.BrakeTorqueTotal, Setup.BrakeBiasFront,
                        w.Front, brake, Setup.Abs,
                        BrakeModel.AbsSlip(w.Fz, w.Tire.SlipRatio, w.Tire.AngularVelocity, CarSpecs.WheelRadius, w.Vx));
                    if (TireTemperature && !float.IsNaN(w.BrakeTemperature))
                        brakeTorque *= BrakeThermal.FadeFactor(w.BrakeTemperature);
                    if (!w.Front) brakeTorque += BrakeModel.HandbrakeTorque(handbrake);
                    // Energía al disco en este subpaso: E = T·|ω|·Δt (J)
                    w.BrakeEnergy += BrakeThermal.Power(brakeTorque, w.Tire.AngularVelocity) * sub;

                    tire.Step(w.Tire, new TireInput
                    {
                        Fz = w.Fz,
                        Vx = w.Vx,
                        Vy = w.Vy,
                        DriveTorque = w.Front ? 0f : (i == 2 ? drive.TorqueLeft : drive.TorqueRight),
                        BrakeTorque = brakeTorque,
                        Inertia = w.Front ? CarSpecs.WheelInertia : drive.WheelInertia,
                        Grip = w.Grip
                    }, sub);

                    fx[i] += w.Tire.Fx / SubSteps;
                    fy[i] += w.Tire.Fy / SubSteps;
                }
            }

            for (int i = 0; i < 4; i++)
            {
                WheelData w = Wheels[i];
                w.Fx = fx[i];
                w.Fy = fy[i];
                w.SpinAngle = Mathf.Repeat(w.SpinAngle + w.Tire.AngularVelocity * dt * Mathf.Rad2Deg, 360f);
                if (TireTemperature)
                {
                    UpdateTireTemperature(w, dt);
                    UpdateBrakeTemperature(w, dt);
                    if (w.Grounded)
                        w.Dirt = TireDirt.Step(w.Dirt, !Surface.IsTrack(w.Surface), Mathf.Sqrt(w.Vx * w.Vx + w.Vy * w.Vy) * dt);
                }
                w.BrakeEnergy = 0f;
            }
        }

        /// <summary>Calor por deslizamiento y rodadura, enfriamiento por aire (TireThermal, Fase 9e).</summary>
        private void UpdateTireTemperature(WheelData w, float dt)
        {
            float ambient = Setup.AmbientTemperature;
            if (float.IsNaN(w.Temperature)) w.Temperature = ambient;
            float slip = 0f, rolling = 0f;
            if (w.Grounded)
            {
                slip = TireThermal.SlipPower(w.Fx, w.Fy, w.Tire.AngularVelocity * CarSpecs.WheelRadius, w.Vx, w.Vy);
                rolling = TireThermal.RollingPower(w.Fz, w.Vx);
            }
            w.Temperature = TireThermal.Step(w.Temperature, ambient, slip, rolling, Speed, w.Water > 0.05f, dt);
            w.TreadWear = Mathf.Min(1f, w.TreadWear
                + TireCompound.Wear(Setup.Compound, (slip + rolling) * dt, w.Temperature, w.Water));
        }

        /// <summary>Disco: calor del freno y enfriamiento por aire; la pastilla se gasta con la energía (BrakeThermal, Fase 9h).</summary>
        private void UpdateBrakeTemperature(WheelData w, float dt)
        {
            float ambient = Setup.AmbientTemperature;
            if (float.IsNaN(w.BrakeTemperature)) w.BrakeTemperature = ambient;
            w.BrakeTemperature = BrakeThermal.Step(w.BrakeTemperature, ambient, w.BrakeEnergy / dt, Speed, w.Front, dt);
            w.PadLeft = Mathf.Max(0f, w.PadLeft - BrakeThermal.Wear(w.BrakeEnergy, w.BrakeTemperature));
        }

        private void ApplyWheelForces()
        {
            foreach (WheelData w in Wheels)
            {
                if (!w.Grounded) continue;
                // El piso solo empuja según su normal (Fz) y en su plano (Fx, Fy). Con transform.up, al cabecear el
                // chasis la fuerza se inclinaba: a fondo, 9370 N · sin(0,55°) ≈ 90 N frenando (Fase 6).
                rb.AddForceAtPosition(w.Normal * w.Fz, w.ContactPoint);
                rb.AddForceAtPosition(w.Forward * w.Fx + w.Right * w.Fy, w.ContactPoint);
            }
        }

        private void ApplyDrag()
        {
            Vector3 v = rb.linearVelocity;
            float speed = v.magnitude;
            if (speed < 0.01f) return;
            // F = ½·ρ·CdA·v², opuesta a la velocidad, en el centro de masa
            rb.AddForce(-v / speed * AeroModel.DragForce(Setup.DragArea, speed));
        }

        private void UpdateSteeringFeel(float steer, float dt)
        {
            float steerRate = (steer - lastSteer) / dt;
            lastSteer = steer;
            TireModel tire = TireModel.Default;
            WheelData fl = Wheels[0], fr = Wheels[1];
            float output = Feel.Update(
                fl.Fy, tire.NormalizedSlipAngle(fl.Tire.TanSlipAngle),
                fr.Fy, tire.NormalizedSlipAngle(fr.Tire.TanSlipAngle),
                WheelSettings.totalDegrees, WheelSettings.force, Speed, steerRate, dt);
            FeedbackOutput = WheelSettings.invertForce ? -output : output;
            ForceFeedback.SetTorque(FeedbackOutput);
        }

        public string GearLabel => Powertrain.Gear switch { -1 => "R", 0 => "N", _ => Powertrain.Gear.ToString() };

        private void OnGUI()
        {
            if (!ShowDebug) return;
            string text =
                $"Volante: {Feel.ColumnTorque:F2} Nm en la columna | salida {FeedbackOutput:+0.00;-0.00}\n" +
                $"{Speed * 3.6f:F0} km/h | marcha {GearLabel} | {Powertrain.EngineRpm:F0} rpm | " +
                $"{(Powertrain.Automatic ? "automática" : "manual")}";
            GUI.Box(new Rect(10, 10, 460, 46), GUIContent.none);
            GUI.Label(new Rect(16, 12, 450, 44), text);
        }

        private void OnDrawGizmos()
        {
            if (!DrawGizmos || Wheels[0] == null) return;
            const float scale = 1f / 4000f;   // m por N
            foreach (WheelData w in Wheels)
            {
                if (!w.Grounded) continue;
                Vector3 p = w.ContactPoint;
                Gizmos.color = Color.green;
                Gizmos.DrawLine(p, p + transform.up * (w.Fz * scale));
                Gizmos.color = Color.blue;
                Gizmos.DrawLine(p, p + w.Forward * (w.Fx * scale));
                Gizmos.color = Color.red;
                Gizmos.DrawLine(p, p + w.Right * (w.Fy * scale));
            }
        }

        /// <summary>Arma un auto con primitivas: Rigidbody, carrocería sin fricción en la capa que los raycasts ignoran.</summary>
        public static CarController CreatePrimitiveCar(Vector3 position, Quaternion rotation,
            Material bodyMaterial = null, Material wheelMaterial = null, PhysicsMaterial bodyPhysics = null)
            => CreateCar(position, rotation, null, bodyPhysics, bodyMaterial, wheelMaterial);

        /// <summary>
        /// Arma el auto con el modelo 3D de R8 (raíz en el piso, entre ejes, frente +Z).
        /// Sin modelo usa las primitivas, así el juego anda igual si falta el FBX.
        /// </summary>
        public static CarController CreateCar(Vector3 position, Quaternion rotation, GameObject model,
            PhysicsMaterial bodyPhysics = null, Material bodyMaterial = null, Material wheelMaterial = null,
            GameObject e30Model = null)
        {
            var root = new GameObject("MX5");
            root.transform.SetPositionAndRotation(position, rotation);
            root.AddComponent<Rigidbody>();
            var collider = root.AddComponent<BoxCollider>();
            collider.center = new Vector3(0f, 0.5f, 0f);
            collider.size = new Vector3(1.65f, 0.7f, 3.95f);
            collider.sharedMaterial = bodyPhysics != null ? bodyPhysics : CreateFrictionlessMaterial();
            root.AddComponent<CarInput>();
            var car = root.AddComponent<CarController>();
            var visual = root.AddComponent<CarVisual>();
            visual.Car = car;
            root.AddComponent<CarLights>().Car = car;
            root.AddComponent<CarGauges>().Car = car;
            root.AddComponent<EngineAudio>().Car = car;
            root.AddComponent<SkidEffects>().Car = car;
            if (model != null)
            {
                GameObject instance = Instantiate(model, root.transform, false);
                instance.name = model.name;
            }
            else
            {
                CarVisual.BuildPrimitiveModel(root.transform, bodyMaterial, wheelMaterial);
            }
            // Fase 9i: con el modelo del E30, cada modelo queda en su "Model_<id>" y CarModelSwitch deja uno al arrancar.
            if (e30Model != null)
            {
                var mx5 = new GameObject("Model_mx5").transform;
                mx5.SetParent(root.transform, false);
                var parts = new System.Collections.Generic.List<Transform>();
                foreach (Transform child in root.transform) if (child != mx5) parts.Add(child);
                foreach (Transform child in parts) child.SetParent(mx5, false);
                GameObject e30 = Instantiate(e30Model, root.transform, false);
                e30.name = "Model_e30";
                e30.SetActive(false);   // inactivo en el editor; CarModelSwitch lo activa si se eligió el E30
                root.AddComponent<CarModelSwitch>();
            }
            visual.AutoAssign();
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = IgnoreRaycastLayer;
            return car;
        }

        public static PhysicsMaterial CreateFrictionlessMaterial() => new PhysicsMaterial("CarBody")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
    }
}
