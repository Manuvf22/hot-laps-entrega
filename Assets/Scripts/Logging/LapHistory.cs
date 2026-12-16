using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using HotLaps.Physics;
using HotLaps.Track;
using UnityEngine;

namespace HotLaps.Logging
{
    [Serializable]
    public sealed class LapHistoryEntry
    {
        public string Date;      // ISO 8601, hora local
        public float Time;       // s
        public float S1, S2, S3; // s
        public string Weather;
        public string Setup;     // parámetros cambiados respecto de fábrica
    }

    /// <summary>
    /// Historial de vueltas válidas entre sesiones (Fase 9e). Se guarda en JSON con JsonUtility,
    /// que escribe los números con punto decimal sin importar el idioma de Windows.
    /// </summary>
    [Serializable]
    public sealed class LapHistory
    {
        public const int MaxEntries = 200;
        public const string FileName = "lap_history.json";

        public List<LapHistoryEntry> Laps = new List<LapHistoryEntry>();
        // Mejor tiempo de cada sector (s), 0 = todavía ninguno. Se guardan aparte porque la vuelta
        // que tiene un mejor sector puede quedar afuera de las 200 más rápidas.
        public float BestS1, BestS2, BestS3;

        public static string DefaultPath => System.IO.Path.Combine(Vehicle.UserData.Root, FileName);

        /// <summary>Un historial por circuito: el propio sigue en lap_history.json; los demás, lap_history_&lt;id&gt;.json.</summary>
        /// Fase 9i: con otro auto que el MX-5 se agrega su id (lap_history_e30.json, lap_history_laguna_seca_e30.json).
        public static string PathFor(string trackId)
        {
            Physics.CarData car = Physics.CarSpecs.Current;
            string suffix = car == Physics.CarData.Mx5 ? "" : "_" + car.Id;
            bool own = string.IsNullOrEmpty(trackId) || trackId == Track.TrackCatalog.OwnId;
            if (own && suffix == "") return DefaultPath;
            string name = own ? $"lap_history{suffix}.json" : $"lap_history_{trackId}{suffix}.json";
            return System.IO.Path.Combine(Vehicle.UserData.Root, name);
        }

        public static LapHistory Load(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    LapHistory h = JsonUtility.FromJson<LapHistory>(File.ReadAllText(path));
                    if (h != null && h.Laps != null) return h;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"No se pudo leer el historial de vueltas: {e.Message}");
            }
            return new LapHistory();
        }

        public void Save(string path)
        {
            File.WriteAllText(path, JsonUtility.ToJson(this, true));
        }

        /// <summary>Agrega la vuelta y deja solo las 200 más rápidas, ordenadas de menor a mayor tiempo.</summary>
        public void Add(LapHistoryEntry entry)
        {
            int i = 0;
            while (i < Laps.Count && Laps[i].Time <= entry.Time) i++;
            Laps.Insert(i, entry);
            BestS1 = MinSector(BestS1, entry.S1);
            BestS2 = MinSector(BestS2, entry.S2);
            BestS3 = MinSector(BestS3, entry.S3);
            if (Laps.Count > MaxEntries) Laps.RemoveRange(MaxEntries, Laps.Count - MaxEntries);
        }

        private static float MinSector(float best, float time) => time > 0f && (best <= 0f || time < best) ? time : best;

        /// <summary>Mejores sectores (s) contando las vueltas guardadas; 0 donde no hay dato.</summary>
        public float[] BestSectorTimes()
        {
            var best = new[] { BestS1, BestS2, BestS3 };
            foreach (LapHistoryEntry e in Laps)
            {
                best[0] = MinSector(best[0], e.S1);
                best[1] = MinSector(best[1], e.S2);
                best[2] = MinSector(best[2], e.S3);
            }
            return best;
        }

        /// <summary>Vuelta ideal: suma de los mejores sectores (s), combinando lo guardado con los de la sesión
        /// (NaN donde no hay). NaN si falta algún sector.</summary>
        public static float IdealLap(float[] stored, float[] session = null)
        {
            float total = 0f;
            for (int i = 0; i < 3; i++)
            {
                float best = stored != null ? stored[i] : 0f;
                if (session != null && !float.IsNaN(session[i])) best = MinSector(best, session[i]);
                if (best <= 0f) return float.NaN;
                total += best;
            }
            return total;
        }

        /// <summary>"Clima Lluvia · ABS SÍ · Agarre pico μ 1.2": solo lo que difiere de fábrica.</summary>
        public static string SetupSummary(CarSetup setup)
        {
            var sb = new StringBuilder();
            foreach (ParamDef d in CarSetup.Definitions)
            {
                float v = setup.Get(d.Id);
                if (Math.Abs(v - CarSetup.FactoryValue(d)) < 1e-4f) continue;
                if (sb.Length > 0) sb.Append(" · ");
                sb.Append(d.Name).Append(' ');
                switch (d.Kind)
                {
                    case ParamKind.Toggle: sb.Append(v > 0.5f ? "SÍ" : "NO"); break;
                    case ParamKind.Choice: sb.Append(d.Options[Math.Clamp((int)Math.Round(v), 0, d.Options.Length - 1)]); break;
                    default:
                        sb.Append(v.ToString("0.##", CultureInfo.InvariantCulture));
                        if (!string.IsNullOrEmpty(d.Unit)) sb.Append(' ').Append(d.Unit);
                        break;
                }
            }
            return sb.Length == 0 ? "Fábrica" : sb.ToString();
        }

        public static LapHistoryEntry FromLap(LapResult lap, CarSetup setup, DateTime when)
        {
            ParamDef weather = CarSetup.Def(ParamId.Weather);
            return new LapHistoryEntry
            {
                Date = when.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                Time = lap.Time,
                S1 = lap.Sectors[0], S2 = lap.Sectors[1], S3 = lap.Sectors[2],
                Weather = weather.Options[(int)setup.Weather],
                Setup = SetupSummary(setup)
            };
        }
    }
}
