using System;
using HotLaps.Track;
using HotLaps.Vehicle;
using UnityEngine;

namespace HotLaps.Logging
{
    /// <summary>Guarda cada vuelta válida del circuito en el historial.</summary>
    public sealed class LapHistoryRecorder : MonoBehaviour
    {
        public CarController Car;
        public TrackSession Session;

        private bool subscribed;

        private void Start()
        {
            if (Car == null) Car = FindFirstObjectByType<CarController>();
            if (Session == null) Session = FindFirstObjectByType<TrackSession>();
            if (Car == null || Session == null || Session.Timer == null) { enabled = false; return; }
            Session.Timer.LapCompleted += OnLap;
            subscribed = true;
        }

        private void OnDestroy()
        {
            if (subscribed && Session != null && Session.Timer != null) Session.Timer.LapCompleted -= OnLap;
        }

        private void OnLap(LapResult lap)
        {
            if (!lap.Valid) return;
            try
            {
                string path = LapHistory.PathFor(Session.TrackId);
                LapHistory history = LapHistory.Load(path);
                history.Add(LapHistory.FromLap(lap, Car.Setup, DateTime.Now));
                history.Save(path);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"No se pudo guardar el historial de vueltas: {e.Message}");
            }
        }
    }
}
