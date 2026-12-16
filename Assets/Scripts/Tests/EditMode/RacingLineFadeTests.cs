using HotLaps.Track;
using NUnit.Framework;

namespace HotLaps.Tests
{
    public class RacingLineFadeTests
    {
        [TestCase(-4f, 0f)]
        [TestCase(-1.5f, 0.5f)]
        [TestCase(0f, 1f)]
        [TestCase(200f, 1f)]
        [TestCase(370f, 0.5f)]
        [TestCase(401f, 0f)]
        public void RibbonFadesBehindAndAtTheEnd(float ahead, float alpha)
        {
            Assert.AreEqual(alpha, RacingLineView.FadeAlpha(ahead, 3f, 400f, 60f), 1e-5f);
        }
    }
}
