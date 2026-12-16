using System.IO;
using HotLaps.Logging;
using NUnit.Framework;
using UnityEngine;

namespace HotLaps.Tests
{
    public class ErrorLogTests
    {
        [Test]
        public void ExceptionsGoToAFileThatCanBeSent()
        {
            string folder = Path.Combine(Application.temporaryCachePath, "errorlog-test");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            ErrorLog.Init(folder);

            ErrorLog.Write("solo un aviso", "", LogType.Warning);
            Assert.IsFalse(Directory.Exists(folder), "un aviso no crea el archivo");
            ErrorLog.Write("se rompió algo", "en Tal.cs:3", LogType.Exception);

            string[] files = Directory.GetFiles(folder, "errores_*.log");
            Assert.AreEqual(1, files.Length);
            string text = File.ReadAllText(files[0]);
            StringAssert.Contains("se rompió algo", text);
            StringAssert.Contains("Hot Laps " + Application.version, text);
            Directory.Delete(folder, true);
        }
    }
}
