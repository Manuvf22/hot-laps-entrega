using HotLaps.Logging;
using HotLaps.Vehicle;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class UserDataTests
    {
        [Test]
        public void TestsNeverUseThePlayerFolder()
        {
            Assert.IsTrue(UserData.Isolated);
            StringAssert.StartsWith(System.IO.Path.GetTempPath(), UserData.Root);
            StringAssert.StartsWith(UserData.Root, LapHistory.DefaultPath);
        }
    }
}
