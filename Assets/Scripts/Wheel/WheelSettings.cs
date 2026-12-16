using System;
using System.IO;
using UnityEngine;

namespace HotLaps.Wheel
{
    [Serializable]
    public sealed class AxisSettings
    {
        public string control = "";
        public bool inverted;
        public float min = -1f;
        public float max = 1f;
    }

    /// <summary>Configuración del volante (R9.1), guardada en JSON.</summary>
    [Serializable]
    public sealed class WheelSettings
    {
        public const string FileName = "wheel_settings.json";

        public AxisSettings steering = new AxisSettings { control = "stick/x" };
        public AxisSettings throttle = new AxisSettings { control = "z", min = 1f, max = -1f };
        public AxisSettings brake = new AxisSettings { control = "rz", min = 1f, max = -1f };
        public AxisSettings clutch = new AxisSettings { control = "slider", min = 1f, max = -1f };
        public float deadZone = 0.02f;
        public float totalDegrees = 540f;
        public float force = 0.30f;
        public bool invertForce;

        public static string FilePath => Path.Combine(Vehicle.UserData.Root, FileName);

        public static WheelSettings Load()
        {
            try
            {
                if (File.Exists(FilePath)) return JsonUtility.FromJson<WheelSettings>(File.ReadAllText(FilePath)) ?? new WheelSettings();
            }
            catch (Exception e)
            {
                Debug.LogWarning($"No se pudo leer {FilePath}: {e.Message}");
            }
            return new WheelSettings();
        }

        public void Save() => File.WriteAllText(FilePath, JsonUtility.ToJson(this, true));
    }
}
