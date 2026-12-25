using NUnit.Framework;

namespace BaroForceTouch.Tests
{
    public class PressureProcessorTests
    {
        static readonly float[] Levels = PressureProcessor.DefaultLevelsHpa;
        const float Tolerance = 1e-3f;

        static PressureProcessor Pressed(bool holdPeak = false)
        {
            var p = new PressureProcessor();
            p.OnSample(1013f, 0);
            p.StartPress(0.01, holdPeak, Levels);
            return p;
        }

        [TestCase(0f, 0)]
        [TestCase(0.09f, 0)]
        [TestCase(0.10f, 1)]
        [TestCase(0.30f, 2)]
        [TestCase(0.45f, 3)]
        [TestCase(5f, 4)]
        public void LevelIsTheNumberOfCutOffsReached(float hpa, int level) =>
            Assert.AreEqual(level, PressureProcessor.LevelOf(hpa, Levels));

        [Test]
        public void BaselineStartsAtTheFirstSampleAndFollowsSlowly()
        {
            var p = new PressureProcessor();
            p.OnSample(1013f, 0);
            Assert.AreEqual(1013f, p.BaselineHpa, Tolerance);
            p.OnSample(1014f, 0.02);
            Assert.AreEqual(1013.1f, p.BaselineHpa, Tolerance);
        }

        [Test]
        public void SampleFromBeforeThePressIsIgnored() => Assert.IsNull(Pressed().OnSample(1013.5f, 0.005));

        [Test]
        public void InvalidSamplesAreIgnored()
        {
            Assert.IsNull(Pressed().OnSample(float.NaN, 0.02));
            Assert.IsNull(Pressed().OnSample(float.PositiveInfinity, 0.02));
        }

        [Test]
        public void ChangesBelowTheNoiseFloorReadAsZero() =>
            Assert.AreEqual(0f, Pressed().OnSample(1013.04f, 0.02).Value.PressureHpa, Tolerance);

        [Test]
        public void NoiseFloorCanBeLoweredForPhonesThatRespondWeakly()
        {
            var p = new PressureProcessor(new ForceTouchConfig { NoiseFloorHpa = 0.01f });
            p.OnSample(1013f, 0);
            p.StartPress(0.01, false, new[] { 0.02f, 0.03f, 0.04f, 0.06f });
            var reading = p.OnSample(1013.045f, 0.02).Value;
            Assert.AreEqual(0.045f, reading.PressureHpa, Tolerance);
            Assert.AreEqual(3, reading.Level);
        }

        [Test]
        public void EachLevelIsReportedOncePerPress()
        {
            var p = Pressed();
            var first = p.OnSample(1013.3f, 0.04).Value;
            Assert.AreEqual(0.3f, first.PressureHpa, Tolerance);
            Assert.AreEqual(2, first.Level);
            Assert.IsTrue(first.ReachedNewLevel);
            Assert.IsFalse(p.OnSample(1013.3f, 0.06).Value.ReachedNewLevel);
        }

        [Test]
        public void ResultHoldsThePeakOfThePress()
        {
            var p = Pressed();
            p.OnSample(1013.3f, 0.04);
            p.OnSample(1013.1f, 0.06);
            var result = p.EndPress(0.11);
            Assert.AreEqual(0.3f, result.PeakHpa, Tolerance);
            Assert.AreEqual(2, result.PeakLevel);
            Assert.AreEqual(0.1, result.DurationSeconds, 1e-6);
        }

        [Test]
        public void BaselineIsFrozenWhilePressedAndJustAfter()
        {
            var p = Pressed();
            p.OnSample(1013.6f, 0.05);
            p.EndPress(0.11);
            p.OnSample(1012.7f, 0.2);
            Assert.AreEqual(1013f, p.BaselineHpa, Tolerance);
            p.OnSample(1012.7f, 0.3);
            Assert.Less(p.BaselineHpa, 1013f);
        }

        [Test]
        public void HoldPeakKeepsTheHighestValue()
        {
            var p = Pressed(holdPeak: true);
            p.OnSample(1013.6f, 0.02);
            Assert.AreEqual(0.6f, p.OnSample(1013.3f, 0.04).Value.PressureHpa, Tolerance);
        }
    }

    public class FirmPressCalibrationTests
    {
        [Test]
        public void LevelsAreFractionsOfTheFirmPress()
        {
            var levels = PressureProcessor.CalibratedLevels(1f);
            Assert.AreEqual(new[] { 0.09f, 0.18f, 0.37f, 0.74f }, levels);
        }

        [Test]
        public void OnePressIsEnoughWhenAskedFor()
        {
            var c = new FirmPressCalibration(1);
            Assert.IsTrue(c.Add(0.5f));
            Assert.AreEqual(0.045f, c.Levels()[0], 1e-4f);
        }

        [Test]
        public void ThreePressesAreAveragedAndLightOnesAreNotCounted()
        {
            var c = new FirmPressCalibration();
            Assert.IsFalse(c.Add(0.05f));
            c.Add(0.9f);
            c.Add(1.0f);
            Assert.IsNull(c.Levels());
            c.Add(1.1f);
            Assert.AreEqual(1f, c.MeanPeakHpa, 1e-4f);
            Assert.AreEqual(0.74f, c.Levels()[3], 1e-4f);
            Assert.IsFalse(c.Add(2f));
        }

        [Test]
        public void SmallestCountedPressCanBeLowered()
        {
            var c = new FirmPressCalibration(1, minPeakHpa: 0.02f);
            Assert.IsTrue(c.Add(0.05f));
            Assert.AreEqual(0.037f, c.Levels()[3], 1e-4f);
        }
    }
}
