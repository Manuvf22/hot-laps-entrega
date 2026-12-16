using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Splines;

namespace HotLaps.Track
{
    /// <summary>Tramo de la vuelta entre Start y End (m desde el inicio de la línea central), de un lado o de los dos.</summary>
    [Serializable]
    public struct TrackZone
    {
        public float Start, End;
        public bool Left, Right;

        public TrackZone(float start, float end, bool left, bool right)
        {
            Start = start; End = end; Left = left; Right = right;
        }

        public bool Contains(float s) => s >= Start && s < End;
    }

    /// <summary>
    /// Datos de un circuito, separados del código que lo arma: línea central con altura, ancho,
    /// meta, intermedios, trampas de tierra y barreras. Lo leen TrackBuilder, TrackSession y los tests.
    /// </summary>
    public sealed class TrackDefinition
    {
        public string Id;
        public string Name;
        public float Width;                 // m
        public float FinishDistance;        // m desde el primer punto de la línea central
        public float Split1Distance, Split2Distance;
        public List<TrackZone> DirtZones = new List<TrackZone>();
        public bool BarrierLeft = true, BarrierRight;
        /// <summary>false: pasto plano en y = 0 (circuito propio). true: el pasto sigue la altura de la pista y hay terreno base.</summary>
        public bool FollowsTerrain;
        /// <summary>Solo para el circuito propio: el spline exacto de rectas y arcos.</summary>
        public Spline Spline;
        /// <summary>Para circuitos medidos: polilínea cerrada con altura (m).</summary>
        public Vector3[] Centerline;
        /// <summary>Peralte de cada punto de la línea central (pendiente lateral), o null si la pista es plana.</summary>
        public float[] Bank;
        /// <summary>Puntos con nombre (m de s), por ejemplo "corkscrew" o "t6Exit" en Laguna Seca.</summary>
        public Dictionary<string, float> Landmarks = new Dictionary<string, float>();

        private TrackPath path;

        /// <summary>Línea central muestreada cada ~1 m. Se arma una sola vez por definición.</summary>
        public TrackPath Path => path ??= BuildPath();

        private TrackPath BuildPath()
        {
            TrackPath result = Spline != null ? new TrackPath(Spline) : new TrackPath(Centerline);
            if (Bank != null && Bank.Length > 0) result.SetBank(Bank, Width * 0.5f + TrackBuilder.CurbWidth);
            return result;
        }

        public bool IsDirt(float s, bool left)
        {
            foreach (TrackZone z in DirtZones)
                if (z.Contains(s) && (left ? z.Left : z.Right)) return true;
            return false;
        }
    }
}
