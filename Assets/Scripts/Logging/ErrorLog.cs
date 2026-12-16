using System;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace HotLaps.Logging
{
    /// <summary>
    /// Registro de errores para que un amigo lo pueda mandar (punto 22). Las excepciones van a
    /// persistentDataPath/Errores; si el juego no se cerró bien la vez anterior, ahí queda también el registro de Unity.
    /// </summary>
    public static class ErrorLog
    {
        private const int MaxEntries = 200;
        private static readonly object gate = new object();
        private static string folder, file, marker, header;
        private static int entries;

        public static string Folder => folder;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Start()
        {
            if (Application.isEditor) return;
            string root = Application.persistentDataPath;
            marker = Path.Combine(root, "abierto.txt");
            bool crashed = File.Exists(marker);
            Init(Path.Combine(root, "Errores"));
            try
            {
                string previous = Path.Combine(root, "Player-prev.log");
                if (crashed && File.Exists(previous))
                {
                    Directory.CreateDirectory(folder);
                    File.Copy(previous, Path.Combine(folder, "cierre_" + Stamp() + ".log"), true);
                }
                File.WriteAllText(marker, Stamp());
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            Application.quitting += () =>
            {
                try { File.Delete(marker); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            };
            Application.logMessageReceivedThreaded += Write;
        }

        /// <summary>Prepara el archivo de esta sesión; recién se crea con el primer error.</summary>
        public static void Init(string target)
        {
            folder = target;
            file = Path.Combine(folder, "errores_" + Stamp() + ".log");
            header = $"Hot Laps {Application.version} · {SystemInfo.operatingSystem} · {SystemInfo.graphicsDeviceName} · " +
                     $"{SystemInfo.processorType} · {SystemInfo.systemMemorySize} MB";
            entries = 0;
        }

        private static string Stamp() => DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);

        public static void Write(string message, string stack, LogType type)
        {
            if (type != LogType.Exception && type != LogType.Error && type != LogType.Assert) return;
            lock (gate)
            {
                if (file == null || entries >= MaxEntries) return;
                try
                {
                    Directory.CreateDirectory(folder);
                    if (entries == 0) File.AppendAllText(file, header + Environment.NewLine);
                    File.AppendAllText(file, $"{Environment.NewLine}{Stamp()} [{type}] {message}{Environment.NewLine}{stack}");
                    entries++;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
            }
        }
    }
}
