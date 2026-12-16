using System.Collections.Generic;
using UnityEngine;

namespace HotLaps.Vehicle
{
    /// <summary>
    /// Dónde se guardan las cosas del jugador: la carpeta de datos y las preferencias. Los tests y la prueba del build
    /// (-smoketest) lo aíslan para no leer ni pisar el auto, los setups, los tiempos o las opciones de Manu.
    /// </summary>
    public static class UserData
    {
        private static string folder;
        private static Dictionary<string, object> memory;   // null = PlayerPrefs de verdad

        public static bool Isolated => memory != null;
        public static string Root => folder ?? Application.persistentDataPath;

        public static void Isolate(string temporaryFolder)
        {
            System.IO.Directory.CreateDirectory(temporaryFolder);
            folder = temporaryFolder;
            memory = new Dictionary<string, object>();
        }

        public static void Restore()
        {
            folder = null;
            memory = null;
        }

        public static float GetFloat(string key, float fallback)
            => memory == null ? PlayerPrefs.GetFloat(key, fallback) : memory.TryGetValue(key, out object v) ? (float)v : fallback;

        public static int GetInt(string key, int fallback)
            => memory == null ? PlayerPrefs.GetInt(key, fallback) : memory.TryGetValue(key, out object v) ? (int)v : fallback;

        public static string GetString(string key, string fallback)
            => memory == null ? PlayerPrefs.GetString(key, fallback) : memory.TryGetValue(key, out object v) ? (string)v : fallback;

        public static void SetFloat(string key, float value)
        {
            if (memory != null) { memory[key] = value; return; }
            PlayerPrefs.SetFloat(key, value);
            PlayerPrefs.Save();
        }

        public static void SetInt(string key, int value)
        {
            if (memory != null) { memory[key] = value; return; }
            PlayerPrefs.SetInt(key, value);
            PlayerPrefs.Save();
        }

        public static void SetString(string key, string value)
        {
            if (memory != null) { memory[key] = value; return; }
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.Save();
        }
    }
}
