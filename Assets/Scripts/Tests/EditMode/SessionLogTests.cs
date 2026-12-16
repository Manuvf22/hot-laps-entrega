using System;
using System.Globalization;
using System.IO;
using System.Threading;
using HotLaps.Logging;
using HotLaps.Physics;
using HotLaps.Track;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class SessionLogTests
    {
        private string root;
        private CultureInfo previousCulture;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "HotLapsTest_" + Guid.NewGuid().ToString("N"));
            // Windows en español: coma decimal. Los archivos tienen que salir igual.
            previousCulture = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("es-AR");
        }

        [TearDown]
        public void TearDown()
        {
            Thread.CurrentThread.CurrentCulture = previousCulture;
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }

        [Test]
        public void FolderNameAndHeaders()
        {
            var log = new SessionLog(root, new DateTime(2026, 12, 8, 9, 5, 7));
            Assert.AreEqual("sesion_2026-12-08_09-05-07", Path.GetFileName(log.Folder));
            Assert.AreEqual(SessionLog.ChangesHeader, File.ReadAllLines(log.ChangesFile)[0]);
            Assert.AreEqual(SessionLog.LapsHeader, File.ReadAllLines(log.LapsFile)[0]);
            Assert.IsTrue(Directory.Exists(log.SetupsFolder));
        }

        [Test]
        public void LapLineMatchesTheExample()
        {
            var r = new LapRecord
            {
                Number = 3, Time = 84.512f, Sectors = new[] { 28.104f, 31.870f, 24.538f },
                MaxSpeed = 162.4f / 3.6f, Valid = true, SetupId = "fabrica"
            };
            Assert.AreEqual("3,01:24.512,00:28.104,00:31.870,00:24.538,162.4,si,fabrica", SessionLog.LapLine(r));
        }

        [Test]
        public void SetupIdsAreStableAndNumbered()
        {
            var log = new SessionLog(root, DateTime.Now);
            var factory = new CarSetup();
            var a = new CarSetup();
            a.Set(ParamId.Mass, 1000f);
            var b = new CarSetup();
            b.ApplyPreset(SetupPreset.Track);

            Assert.AreEqual("fabrica", log.SetupIdFor(factory));
            Assert.AreEqual("setup_02", log.SetupIdFor(a));
            Assert.AreEqual("setup_03", log.SetupIdFor(b));
            Assert.AreEqual("setup_02", log.SetupIdFor(a.Clone()), "mismos valores, mismo id");
            Assert.AreEqual("fabrica", log.SetupIdFor(new CarSetup()));

            string json = File.ReadAllText(Path.Combine(log.SetupsFolder, "setup_02.json"));
            Assert.IsTrue(SessionLog.SameValues(a, CarSetup.FromJson(json)));
            Assert.AreEqual(3, Directory.GetFiles(log.SetupsFolder, "*.json").Length);
        }

        [Test]
        public void PresetLogsOneLinePerChangedParameter()
        {
            var log = new SessionLog(root, DateTime.Now);
            var before = new CarSetup();
            var after = new CarSetup();
            after.ApplyPreset(SetupPreset.Track);
            after.Set(ParamId.DamperFront, 1.25f);

            int expected = SessionLog.Diff(before, after).Count;
            Assert.AreEqual(8, expected);
            log.LogChanges(before, after, 2, new DateTime(2026, 12, 8, 10, 0, 0));

            string[] lines = File.ReadAllLines(log.ChangesFile);
            Assert.AreEqual(1 + expected, lines.Length);
            foreach (string line in lines) Assert.AreEqual(5, line.Split(',').Length, line);
            StringAssert.Contains("10:00:00,2,damperFront,1,1.25", string.Join("\n", lines));
        }

        [Test]
        public void TelemetryCheckpointsInterpolate()
        {
            // Velocidad constante de 20 m/s: el tiempo en cada punto es d/20.
            var t = new TelemetryRecorder();
            t.Begin();
            for (int i = 0; i < 4980; i++)   // pasos de 5 ms hasta 24,9 s
            {
                float time = i * 0.005f;
                if (t.Due(time)) t.Add(new TelemetrySample { Time = time, Distance = 20f * time, Speed = 20f });
            }
            float[] c = t.Checkpoints(510f, 25.5f, SessionLog.CheckpointStep);
            Assert.AreEqual(6, c.Length);
            for (int i = 0; i < 5; i++) Assert.AreEqual((i + 1) * 100f / 20f, c[i], 1e-3f);
            Assert.AreEqual(25.5f, c[5], 1e-6f);
            Assert.AreEqual(498, t.Samples.Count, 1, "20 Hz");
        }

        [Test]
        public void AddLapWritesLapLineAndTelemetry()
        {
            var log = new SessionLog(root, DateTime.Now);
            var t = new TelemetryRecorder();
            t.Begin();
            t.Add(new TelemetrySample { Time = 0.05f, Distance = 1.5f, Speed = 30f, Rpm = 5000f, Gear = 3, Throttle = 0.5f, GLat = -0.25f });
            var lap = new LapResult { Number = 1, Time = 90.1234f, Sectors = new[] { 30f, 30f, 30.1234f }, Valid = false, InvalidReason = "x" };
            log.AddLap(lap, 40f, new CarSetup(), t, 1000f);

            string[] laps = File.ReadAllLines(log.LapsFile);
            Assert.AreEqual("1,01:30.123,00:30.000,00:30.000,00:30.123,144.0,no,fabrica", laps[1]);
            string[] tel = File.ReadAllLines(log.TelemetryFile(1));
            Assert.AreEqual(TelemetryRecorder.Header, tel[0]);
            Assert.AreEqual("0.050,1.5,108.0,5000,3,0.500,0.000,0.000,-0.250,0.000", tel[1]);
        }
    }
}
