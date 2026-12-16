using System;
using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Track
{
    /// <summary>Circuito medido guardado en Resources/Tracks/&lt;id&gt;.json (lo genera TrackData/&lt;Circuito&gt;/procesar.py).</summary>
    [Serializable]
    public sealed class MeasuredTrackFile
    {
        public string id;
        public string name;
        public float width;            // m
        public float finish, split1, split2;   // m desde el primer punto
        public float[] x, y, z;        // línea central cerrada, m (y = altura)
        public float[] bank;           // peralte de cada punto (pendiente lateral)
        public TrackZone[] dirt;
        public bool barrierLeft, barrierRight;
        public string[] landmarkNames;
        public float[] landmarkDistances;   // m de s, en el mismo orden
    }

    /// <summary>Circuitos disponibles. El propio es el principal; los demás son extras.</summary>
    public static class TrackCatalog
    {
        public const string OwnId = "propio";
        public const string LagunaSecaId = "laguna_seca";

        private static readonly Dictionary<string, TrackDefinition> cache = new Dictionary<string, TrackDefinition>();

        public static IReadOnlyList<string> Ids { get; } = new[] { OwnId, LagunaSecaId };

        public static TrackDefinition Own => Get(OwnId);

        /// <summary>Nombre de la escena que arma el menú HotLaps para cada circuito.</summary>
        public static string SceneName(string id) => id == LagunaSecaId ? "LagunaSeca" : "Circuit";

        public static string IdForScene(string scene) => scene == "LagunaSeca" ? LagunaSecaId : OwnId;

        public static TrackDefinition Get(string id)
        {
            if (string.IsNullOrEmpty(id)) id = OwnId;
            if (cache.TryGetValue(id, out TrackDefinition def)) return def;
            def = id == OwnId ? FromLayout(TrackLayout.Default) : LoadMeasured(id);
            cache[id] = def;
            return def;
        }

        public static bool Exists(string id) => id == OwnId || Resources.Load<TextAsset>("Tracks/" + id) != null;

        /// <summary>
        /// El circuito de R5 tal como estaba: spline de rectas y arcos, 10 m de ancho, tierra afuera de la
        /// horquilla (izquierda) y a los dos lados de la chicana, barrera solo del lado exterior (izquierda).
        /// </summary>
        public static TrackDefinition FromLayout(TrackLayout layout)
        {
            var def = new TrackDefinition
            {
                Id = OwnId,
                Name = "Circuito propio",
                Width = TrackLayout.Width,
                FinishDistance = TrackLayout.FinishDistance,
                Split1Distance = TrackLayout.Split1Distance,
                Split2Distance = TrackLayout.Split2Distance,
                BarrierLeft = true,
                BarrierRight = false,
                FollowsTerrain = false,
                Spline = layout.BuildSpline(),
            };
            float acc = 0f;
            foreach (TrackSegment seg in layout.Segments)
            {
                float end = acc + seg.ArcLength;
                if (seg.Name == "Horquilla") def.DirtZones.Add(new TrackZone(acc, end, true, false));
                else if (seg.Name.StartsWith("Chicana")) def.DirtZones.Add(new TrackZone(acc, end, true, true));
                acc = end;
            }
            return def;
        }

        private static TrackDefinition LoadMeasured(string id)
        {
            var asset = Resources.Load<TextAsset>("Tracks/" + id);
            if (asset == null) throw new InvalidOperationException($"No está el circuito {id} (Resources/Tracks/{id}.json).");
            return FromFile(JsonUtility.FromJson<MeasuredTrackFile>(asset.text));
        }

        public static TrackDefinition FromFile(MeasuredTrackFile f)
        {
            var points = new Vector3[f.x.Length];
            for (int i = 0; i < points.Length; i++) points[i] = new Vector3(f.x[i], f.y[i], f.z[i]);
            var def = new TrackDefinition
            {
                Id = f.id,
                Name = f.name,
                Width = f.width,
                FinishDistance = f.finish,
                Split1Distance = f.split1,
                Split2Distance = f.split2,
                BarrierLeft = f.barrierLeft,
                BarrierRight = f.barrierRight,
                FollowsTerrain = true,
                Bank = f.bank,
                Centerline = points,
            };
            if (f.dirt != null) def.DirtZones.AddRange(f.dirt);
            if (f.landmarkNames != null)
                for (int i = 0; i < f.landmarkNames.Length; i++) def.Landmarks[f.landmarkNames[i]] = f.landmarkDistances[i];
            return def;
        }
    }
}
