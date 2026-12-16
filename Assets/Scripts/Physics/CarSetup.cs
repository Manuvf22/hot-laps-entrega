using System;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HotLaps.Physics
{
    public enum SetupPreset { Factory, Track }

    public enum ParamId
    {
        Mass,
        CgHeight,
        FrontWeight,
        DragScale,
        PowerPercent,
        FinalDrive,
        DifferentialType,
        DifferentialLock,
        SpringFront,
        SpringRear,
        DamperFront,
        DamperRear,
        AntiRollFront,
        AntiRollRear,
        Compound,
        BrakeForce,
        BrakeBias,
        Abs,
        TractionControl,
        TrackCondition,
        Weather
    }

    public enum ParamKind { Number, Toggle, Choice }

    public enum TrackCondition { Dry, Wet, Dirt }

    public enum Weather { Sunny, Cloudy, Rain, HeavyRain }

    /// <summary>Definición única de un parámetro: el panel, los JSON y el log salen de acá.</summary>
    public sealed class ParamDef
    {
        public ParamId Id;
        public string Key;
        public string Name;
        public string Unit;
        public string Tab;
        public float Min;
        public float Max;
        public float Factory;
        public ParamKind Kind;
        public string[] Options;
        public string Impact;
    }

    /// <summary>Lo que el jugador modifica (R2). Valores en las unidades de la tabla; las propiedades devuelven SI.</summary>
    public sealed class CarSetup
    {
        public static readonly ParamDef[] Definitions =
        {
            Num(ParamId.Mass, "mass", "Masa total", "kg", "Chasis", 800f, 1300f, 955f,
                "Más masa: acelera, frena y dobla peor; la inercia crece con la masa."),
            Num(ParamId.CgHeight, "cgHeight", "Altura del centro de masa", "m", "Chasis", 0.30f, 0.70f, 0.46f,
                "Más alto: más transferencia de carga y más rolido."),
            Num(ParamId.FrontWeight, "frontWeight", "Peso delantero", "%", "Chasis", 40f, 60f, 50f,
                "Más adelante: tiende a subvirar; más atrás: tiende a sobrevirar."),
            Num(ParamId.DragScale, "dragScale", "Arrastre Cd·A", "× base", "Chasis", 0.5f, 1.5f, 1.0f,
                "Más arrastre: menos velocidad máxima."),
            Num(ParamId.PowerPercent, "power", "Potencia", "%", "Motor", 50f, 200f, 100f,
                "Escala el torque del motor en todo el rango."),
            Num(ParamId.FinalDrive, "finalDrive", "Relación final", "", "Transmisión", 3.0f, 5.0f, 4.30f,
                "Más alta: acelera más, menos velocidad máxima."),
            Choice(ParamId.DifferentialType, "diffType", "Diferencial", "Transmisión",
                new[] { "Abierto", "Autoblocante" }, 0f,
                "Autoblocante: reparte torque a la rueda con más agarre."),
            Num(ParamId.DifferentialLock, "diffLock", "Bloqueo del diferencial", "%", "Transmisión", 0f, 100f, 0f,
                "Más bloqueo: mejor tracción, más tendencia a seguir derecho."),
            Num(ParamId.SpringFront, "springFront", "Resorte delantero", "N/mm", "Suspensión", 10f, 80f, 28f,
                "Más duro adelante: menos rolido, más subviraje."),
            Num(ParamId.SpringRear, "springRear", "Resorte trasero", "N/mm", "Suspensión", 10f, 80f, 22f,
                "Más duro atrás: menos rolido, más sobreviraje."),
            Num(ParamId.DamperFront, "damperFront", "Amortiguación delantera", "× base", "Suspensión", 0.5f, 2.0f, 1.0f,
                "Más amortiguación: responde más rápido, copia peor el piso."),
            Num(ParamId.DamperRear, "damperRear", "Amortiguación trasera", "× base", "Suspensión", 0.5f, 2.0f, 1.0f,
                "Más amortiguación: responde más rápido, copia peor el piso."),
            Num(ParamId.AntiRollFront, "arbFront", "Barra delantera", "× base", "Suspensión", 0f, 2.0f, 1.0f,
                "Más barra adelante: menos rolido, más subviraje."),
            Num(ParamId.AntiRollRear, "arbRear", "Barra trasera", "× base", "Suspensión", 0f, 2.0f, 1.0f,
                "Más barra atrás: menos rolido, más sobreviraje."),
            Choice(ParamId.Compound, "compound", "Compuesto", "Neumáticos", TireCompound.Names, 0f,
                "Slick: máximo agarre en seco, muy malo con agua. Intermedia: con poca agua. Lluvia: con mucha agua; en seco se recalienta y se gasta."),
            Num(ParamId.BrakeForce, "brakeForce", "Fuerza de freno", "%", "Frenos", 50f, 150f, 100f,
                "Escala el torque de freno total."),
            Num(ParamId.BrakeBias, "brakeBias", "Reparto delantero", "%", "Frenos", 50f, 80f, 65f,
                "Más adelante: estable pero bloquea adelante; menos: puede trompear."),
            Toggle(ParamId.Abs, "abs", "ABS", "Frenos", 0f,
                "Evita que las ruedas se bloqueen al frenar."),
            Toggle(ParamId.TractionControl, "tc", "Control de tracción", "Frenos", 0f,
                "Corta acelerador si las traseras patinan."),
            Choice(ParamId.TrackCondition, "condition", "Condición de pista", "Pista",
                new[] { "Seco", "Húmedo", "Tierra" }, 0f,
                "Húmedo arranca con agua en la pista (30 %); tierra resta 40 % del agarre."),
            Choice(ParamId.Weather, "weather", "Clima", "Pista",
                new[] { "Soleado", "Nublado", "Lluvia", "Lluvia fuerte" }, 0f,
                "Con lluvia la pista se va mojando (hasta 30 %, fuerte hasta 70 %) y sin ella se seca. Cambia la temperatura ambiente."),
        };

        private readonly float[] values = new float[Definitions.Length];

        public CarSetup() => ResetToFactory();

        public static ParamDef Def(ParamId id) => Definitions[(int)id];

        public float Get(ParamId id) => values[(int)id];

        public void Set(ParamId id, float value)
        {
            ParamDef d = Def(id);
            float v = Math.Clamp(value, d.Min, d.Max);
            if (d.Kind != ParamKind.Number) v = MathF.Round(v);
            values[(int)id] = v;
        }

        public void ResetToFactory()
        {
            foreach (ParamDef d in Definitions) values[(int)d.Id] = FactoryValue(d);
        }

        /// <summary>Valor de fábrica para el auto elegido: el de R2, salvo que el auto tenga uno propio (Fase 9i).</summary>
        public static float FactoryValue(ParamDef d) =>
            CarSpecs.Current.SetupFactory.TryGetValue(d.Id, out float v) ? v : d.Factory;

        public CarSetup Clone()
        {
            var c = new CarSetup();
            c.CopyFrom(this);
            return c;
        }

        /// <summary>Copia los valores sobre esta misma instancia: el auto la sigue leyendo sin reiniciar nada.</summary>
        public void CopyFrom(CarSetup other) => Array.Copy(other.values, values, values.Length);

        /// <summary>Fábrica, o Pista: suspensión rígida y autoblocante al 40 %; el resto de fábrica.</summary>
        public void ApplyPreset(SetupPreset preset)
        {
            ResetToFactory();
            if (preset != SetupPreset.Track) return;
            Set(ParamId.SpringFront, 45f);
            Set(ParamId.SpringRear, 38f);
            Set(ParamId.DamperFront, 1.4f);
            Set(ParamId.DamperRear, 1.4f);
            Set(ParamId.AntiRollFront, 1.5f);
            Set(ParamId.AntiRollRear, 1.5f);
            Set(ParamId.DifferentialType, 1f);
            Set(ParamId.DifferentialLock, 40f);
        }

        /// <summary>JSON plano { "clave": valor } con las claves de Definitions y punto decimal siempre.</summary>
        public string ToJson()
        {
            var sb = new StringBuilder("{\n");
            for (int i = 0; i < Definitions.Length; i++)
            {
                ParamDef d = Definitions[i];
                sb.Append("  \"").Append(d.Key).Append("\": ")
                  .Append(values[(int)d.Id].ToString("R", CultureInfo.InvariantCulture))
                  .Append(i < Definitions.Length - 1 ? ",\n" : "\n");
            }
            return sb.Append("}\n").ToString();
        }

        /// <summary>Lee un JSON de ToJson. Las claves que faltan quedan de fábrica; las desconocidas se ignoran.</summary>
        public static CarSetup FromJson(string json)
        {
            var setup = new CarSetup();
            foreach (Match m in Regex.Matches(json, "\"(\\w+)\"\\s*:\\s*(-?[0-9.eE+\\-]+)"))
            {
                ParamDef d = Array.Find(Definitions, x => x.Key == m.Groups[1].Value);
                if (d != null && float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                    setup.Set(d.Id, v);
            }
            return setup;
        }

        // --- Accesos en SI ---
        public float Mass => Get(ParamId.Mass);
        public float CgHeight => Get(ParamId.CgHeight);
        public float FrontWeightFraction => Get(ParamId.FrontWeight) / 100f;
        public float DragArea => CarSpecs.DragArea * Get(ParamId.DragScale);
        public float PowerScale => Get(ParamId.PowerPercent) / 100f;
        public float FinalDrive => Get(ParamId.FinalDrive);

        /// <summary>Bloqueo 0..1; con diferencial abierto vale 0.</summary>
        public float DifferentialLock => Get(ParamId.DifferentialType) > 0.5f ? Get(ParamId.DifferentialLock) / 100f : 0f;

        // Rigidez en rueda: k_rueda = k_resorte · MR², con k_resorte en N/m (N/mm · 1000)
        public float WheelRateFront => Get(ParamId.SpringFront) * 1000f * CarSpecs.MotionRatio * CarSpecs.MotionRatio;
        public float WheelRateRear => Get(ParamId.SpringRear) * 1000f * CarSpecs.MotionRatio * CarSpecs.MotionRatio;
        public float DamperRateFront => CarSpecs.DamperFront * Get(ParamId.DamperFront);
        public float DamperRateRear => CarSpecs.DamperRear * Get(ParamId.DamperRear);
        public float AntiRollRateFront => CarSpecs.AntiRollFront * Get(ParamId.AntiRollFront);
        public float AntiRollRateRear => CarSpecs.AntiRollRear * Get(ParamId.AntiRollRear);

        public Compound Compound => (Compound)(int)Get(ParamId.Compound);
        /// <summary>Agarre en seco del compuesto puesto (slick = 1).</summary>
        public float TireGrip => TireCompound.Dry(Compound);
        public float BrakeTorqueTotal => CarSpecs.BrakeTorqueTotal * Get(ParamId.BrakeForce) / 100f;
        public float BrakeBiasFront => Get(ParamId.BrakeBias) / 100f;
        public bool Abs => Get(ParamId.Abs) > 0.5f;
        public bool TractionControl => Get(ParamId.TractionControl) > 0.5f;
        public TrackCondition Condition => (TrackCondition)(int)Get(ParamId.TrackCondition);

        public Weather Weather => (Weather)(int)Get(ParamId.Weather);

        public const float DampWater = TireCompound.DampWater;   // agua de "Húmedo" y de la lluvia
        public const float HeavyRainWater = 0.7f;

        public bool Raining => Weather >= Weather.Rain;

        /// <summary>Agua que tiende a tener la pista (0 a 1) con este clima y condición.</summary>
        public float Water
        {
            get
            {
                if (Condition == TrackCondition.Dirt) return 0f;
                float rain = Weather == Weather.HeavyRain ? HeavyRainWater : Weather == Weather.Rain ? DampWater : 0f;
                return Condition == TrackCondition.Wet ? Math.Max(rain, DampWater) : rain;
            }
        }

        /// <summary>Pista mojada: condición "Húmedo" o clima con lluvia.</summary>
        public bool WetTrack => Water > 0f;

        /// <summary>Cuánto del agarre en seco queda con esa condición (tierra 0,6; con agua, según el compuesto).</summary>
        public float ConditionFactor => Condition == TrackCondition.Dirt
            ? 0.6f : TireCompound.GripAt(Compound, Water) / TireCompound.Dry(Compound);

        /// <summary>Temperatura ambiente según el clima (°C).</summary>
        public float AmbientTemperature => Weather switch
        {
            Weather.Cloudy => 20f,
            Weather.Rain => 14f,
            Weather.HeavyRain => 13f,
            _ => 28f
        };

        /// <summary>La inercia escala con la masa: I = I_base · m / m_base (kg·m²). x = cabeceo, y = guiñada, z = rolido.</summary>
        public (float pitch, float yaw, float roll) Inertia
        {
            get
            {
                float s = Mass / CarSpecs.Mass;
                return (CarSpecs.PitchInertia * s, CarSpecs.YawInertia * s, CarSpecs.RollInertia * s);
            }
        }

        /// <summary>Carga estática de una rueda (N): m·g·reparto del eje / 2.</summary>
        public float StaticWheelLoad(bool front)
        {
            float axle = front ? FrontWeightFraction : 1f - FrontWeightFraction;
            return Mass * CarSpecs.Gravity * axle * 0.5f;
        }

        private static ParamDef Num(ParamId id, string key, string name, string unit, string tab,
            float min, float max, float factory, string impact) => new ParamDef
        {
            Id = id, Key = key, Name = name, Unit = unit, Tab = tab, Min = min, Max = max,
            Factory = factory, Kind = ParamKind.Number, Impact = impact
        };

        private static ParamDef Toggle(ParamId id, string key, string name, string tab, float factory, string impact) =>
            new ParamDef
            {
                Id = id, Key = key, Name = name, Unit = "", Tab = tab, Min = 0f, Max = 1f,
                Factory = factory, Kind = ParamKind.Toggle, Options = new[] { "No", "Sí" }, Impact = impact
            };

        private static ParamDef Choice(ParamId id, string key, string name, string tab, string[] options,
            float factory, string impact) => new ParamDef
        {
            Id = id, Key = key, Name = name, Unit = "", Tab = tab, Min = 0f, Max = options.Length - 1,
            Factory = factory, Kind = ParamKind.Choice, Options = options, Impact = impact
        };
    }
}
