using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using HotLaps.Physics;
using HotLaps.Track;

namespace HotLaps.Logging
{
    public sealed class SetupChange
    {
        public DateTime Time;
        public int Lap;           // vuelta a la que afecta el cambio
        public ParamId Param;
        public float OldValue, NewValue;
    }

    public sealed class LapRecord
    {
        public int Number;
        public float Time;              // s
        public float[] Sectors;         // s
        public float MaxSpeed;          // m/s
        public bool Valid;
        public string InvalidReason;
        public string SetupId;
        public CarSetup Setup;          // copia del setup vigente al cruzar meta
        public float[] Checkpoints;     // tiempo de vuelta cada CheckpointStep m (el último es la meta)
        public float LapLength;         // m
        public TelemetrySample[] Telemetry;   // muestras de 20 Hz de la vuelta, para los gráficos
    }

    /// <summary>
    /// Archivos de una sesión (R7): cambios.csv, vueltas.csv, setups/&lt;id&gt;.json y telemetria_vuelta_N.csv.
    /// C# puro: no sabe de escenas, el SessionLogger le pasa los datos.
    /// </summary>
    public sealed class SessionLog
    {
        public const float CheckpointStep = 100f;   // m
        public const string ChangesHeader = "hora,vuelta,parametro,valor_anterior,valor_nuevo";
        public const string LapsHeader = "vuelta,tiempo,s1,s2,s3,vel_max_kmh,valida,setup_id";
        public const string FactoryId = "fabrica";

        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public readonly string Folder;
        public string ChangesFile => Path.Combine(Folder, "cambios.csv");
        public string LapsFile => Path.Combine(Folder, "vueltas.csv");
        public string SetupsFolder => Path.Combine(Folder, "setups");
        public string TelemetryFile(int lap) => Path.Combine(Folder, $"telemetria_vuelta_{lap}.csv");

        public IReadOnlyList<LapRecord> Laps => laps;
        public IReadOnlyList<SetupChange> Changes => changes;

        private readonly List<LapRecord> laps = new List<LapRecord>();
        private readonly List<SetupChange> changes = new List<SetupChange>();
        private readonly List<(string id, CarSetup setup)> setups = new List<(string, CarSetup)>();
        private int nextSetupNumber = 2;

        /// <summary>
        /// Crea sesion_AAAA-MM-DD_HH-mm-ss[_circuito] dentro de root, con los encabezados de los dos CSV.
        /// El circuito va al final para que las carpetas sigan ordenadas por fecha.
        /// </summary>
        public SessionLog(string root, DateTime start, string trackId = null)
        {
            string name = "sesion_" + start.ToString("yyyy-MM-dd_HH-mm-ss", Inv);
            if (!string.IsNullOrEmpty(trackId)) name += "_" + trackId;
            Folder = Path.Combine(root, name);
            Directory.CreateDirectory(SetupsFolder);
            File.WriteAllText(ChangesFile, ChangesHeader + "\n");
            File.WriteAllText(LapsFile, LapsHeader + "\n");
        }

        /// <summary>Una línea en cambios.csv por cada parámetro que difiere entre before y after.</summary>
        public List<SetupChange> LogChanges(CarSetup before, CarSetup after, int lap, DateTime time)
        {
            var added = new List<SetupChange>();
            foreach (ParamDef d in CarSetup.Definitions)
            {
                float a = before.Get(d.Id), b = after.Get(d.Id);
                if (a == b) continue;
                var change = new SetupChange { Time = time, Lap = lap, Param = d.Id, OldValue = a, NewValue = b };
                added.Add(change);
                File.AppendAllText(ChangesFile,
                    $"{time.ToString("HH:mm:ss", Inv)},{lap.ToString(Inv)},{d.Key},{Number(a)},{Number(b)}\n");
            }
            changes.AddRange(added);
            return added;
        }

        /// <summary>
        /// Id del setup: los mismos valores dan el mismo id; el de fábrica es "fabrica" y los demás setup_02, setup_03…
        /// La primera vez que aparece se guarda setups/&lt;id&gt;.json.
        /// </summary>
        public string SetupIdFor(CarSetup setup)
        {
            foreach ((string id, CarSetup known) in setups)
                if (SameValues(known, setup)) return id;

            string newId = SameValues(setup, new CarSetup()) ? FactoryId : $"setup_{nextSetupNumber++:00}";
            setups.Add((newId, setup.Clone()));
            File.WriteAllText(Path.Combine(SetupsFolder, newId + ".json"), setup.ToJson());
            return newId;
        }

        /// <summary>Cierra una vuelta: línea en vueltas.csv, JSON del setup si es nuevo y telemetria_vuelta_N.csv.</summary>
        public LapRecord AddLap(LapResult lap, float maxSpeed, CarSetup setup, TelemetryRecorder telemetry, float lapLength)
        {
            var record = new LapRecord
            {
                Number = lap.Number,
                Time = lap.Time,
                Sectors = (float[])lap.Sectors.Clone(),
                MaxSpeed = maxSpeed,
                Valid = lap.Valid,
                InvalidReason = lap.InvalidReason,
                SetupId = SetupIdFor(setup),
                Setup = setup.Clone(),
                Checkpoints = telemetry.Checkpoints(lapLength, lap.Time, CheckpointStep),
                LapLength = lapLength,
                Telemetry = new List<TelemetrySample>(telemetry.Samples).ToArray()
            };
            laps.Add(record);
            File.AppendAllText(LapsFile, LapLine(record) + "\n");
            File.WriteAllText(TelemetryFile(lap.Number), telemetry.ToCsv());
            return record;
        }

        public static string LapLine(LapRecord r) =>
            $"{r.Number.ToString(Inv)},{FormatTime(r.Time)},{FormatTime(r.Sectors[0])},{FormatTime(r.Sectors[1])}," +
            $"{FormatTime(r.Sectors[2])},{(r.MaxSpeed * 3.6f).ToString("0.0", Inv)},{(r.Valid ? "si" : "no")},{r.SetupId}";

        /// <summary>mm:ss.fff (los milisegundos se redondean, no se truncan).</summary>
        public static string FormatTime(float seconds)
        {
            if (float.IsNaN(seconds)) return "";
            long ms = (long)Math.Round(seconds * 1000.0);
            return $"{ms / 60000:00}:{ms / 1000 % 60:00}.{ms % 1000:000}";
        }

        /// <summary>Parámetros que difieren entre dos setups, en el orden de la tabla R2.</summary>
        public static List<(ParamDef def, float oldValue, float newValue)> Diff(CarSetup before, CarSetup after)
        {
            var list = new List<(ParamDef, float, float)>();
            foreach (ParamDef d in CarSetup.Definitions)
                if (before.Get(d.Id) != after.Get(d.Id)) list.Add((d, before.Get(d.Id), after.Get(d.Id)));
            return list;
        }

        public static bool SameValues(CarSetup a, CarSetup b) => Diff(a, b).Count == 0;

        private static string Number(float v) => v.ToString("0.####", Inv);
    }
}
