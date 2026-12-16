using System.Globalization;
using System.Threading;
using HotLaps.Physics;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class CarSetupTests
    {
        [Test]
        public void AllR2ParametersAreDefinedOnce()
        {
            Assert.AreEqual(System.Enum.GetValues(typeof(ParamId)).Length, CarSetup.Definitions.Length);
            for (int i = 0; i < CarSetup.Definitions.Length; i++)
            {
                ParamDef d = CarSetup.Definitions[i];
                Assert.AreEqual(i, (int)d.Id, d.Key);
                Assert.That(d.Factory, Is.InRange(d.Min, d.Max), d.Key);
                Assert.IsNotEmpty(d.Impact, d.Key);
            }
        }

        [Test]
        public void JsonRoundTripUsesDotDecimalInSpanishCulture()
        {
            CultureInfo previous = Thread.CurrentThread.CurrentCulture;
            Thread.CurrentThread.CurrentCulture = new CultureInfo("es-AR");
            try
            {
                var setup = new CarSetup();
                foreach (ParamDef d in CarSetup.Definitions)
                    setup.Set(d.Id, d.Min + 0.37f * (d.Max - d.Min));
                string json = setup.ToJson();
                StringAssert.Contains("\"cgHeight\": 0.4", json);
                CarSetup back = CarSetup.FromJson(json);
                foreach (ParamDef d in CarSetup.Definitions)
                    Assert.AreEqual(setup.Get(d.Id), back.Get(d.Id), 1e-6f, d.Key);
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = previous;
            }
        }

        [Test]
        public void TrackPresetIsStiffWithLimitedSlipAt40()
        {
            var setup = new CarSetup();
            setup.ApplyPreset(SetupPreset.Track);
            Assert.AreEqual(1f, setup.Get(ParamId.DifferentialType));
            Assert.AreEqual(0.40f, setup.DifferentialLock, 1e-6f);
            Assert.Greater(setup.Get(ParamId.SpringFront), CarSetup.Def(ParamId.SpringFront).Factory);
            Assert.Greater(setup.Get(ParamId.SpringRear), CarSetup.Def(ParamId.SpringRear).Factory);
            setup.ApplyPreset(SetupPreset.Factory);
            foreach (ParamDef d in CarSetup.Definitions) Assert.AreEqual(d.Factory, setup.Get(d.Id), d.Key);
        }

        [Test]
        public void CopyFromKeepsTheSameInstance()
        {
            var live = new CarSetup();
            var other = new CarSetup();
            other.Set(ParamId.Mass, 1200f);
            live.CopyFrom(other);
            Assert.AreEqual(1200f, live.Mass);
            other.Set(ParamId.Mass, 900f);
            Assert.AreEqual(1200f, live.Mass, "CopyFrom no debe compartir el arreglo");
        }
    }
}
