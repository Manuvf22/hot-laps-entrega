using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace HotLaps.EditorTools
{
    /// <summary>
    /// Build de Windows en Build/Hot Laps.exe y de macOS en Builds/Mac/Hot Laps.app, con las escenas de Build Settings.
    /// El de macOS necesita el módulo "Mac Build Support (Mono)".
    /// </summary>
    public static class BuildGame
    {
        [MenuItem("HotLaps/Compilar build de Windows")]
        public static void Build() => Compile(BuildTarget.StandaloneWindows64, "Build/Hot Laps.exe");

        [MenuItem("HotLaps/Compilar build de macOS")]
        public static void BuildMac() => Compile(BuildTarget.StandaloneOSX, "Builds/Mac/Hot Laps.app");

        private static void Compile(BuildTarget target, string path)
        {
            var options = new BuildPlayerOptions
            {
                scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
                locationPathName = path,
                target = target
            };
            PlayerSettings.resizableWindow = true;   // en ventana se puede cambiar el tamaño
            BuildSummary s = BuildPipeline.BuildPlayer(options).summary;
            string text = $"Build {s.result}: {s.totalErrors} errores, {s.totalTime.TotalSeconds:0} s";
            if (s.result == BuildResult.Succeeded) Debug.Log(text);
            else Debug.LogError(text);
        }
    }
}
