using System.Collections.Generic;
using System.Linq;

namespace BaroForceTouch
{
    /// <summary>Tunable constants. Pressures are in hPa, times in seconds.</summary>
    public class ForceTouchConfig
    {
        public float BaselineAlpha = 0.10f;
        public float NoiseFloorHpa = 0.05f;
        public double ReleaseBlankingSeconds = 0.150;
    }

    /// <summary>One processed reading of the current press.</summary>
    public readonly struct ForceReading
    {
        public static readonly ForceReading Zero = new ForceReading(0f, 0, false);
        public readonly float PressureHpa;
        public readonly int Level;
        public readonly bool ReachedNewLevel; // true once per level per press

        public ForceReading(float pressureHpa, int level, bool reachedNewLevel)
        {
            PressureHpa = pressureHpa;
            Level = level;
            ReachedNewLevel = reachedNewLevel;
        }
    }

    /// <summary>Summary of a finished press.</summary>
    public readonly struct PressResult
    {
        public readonly float PeakHpa;
        public readonly int PeakLevel;
        public readonly double DurationSeconds;

        public PressResult(float peakHpa, int peakLevel, double durationSeconds)
        {
            PeakHpa = peakHpa;
            PeakLevel = peakLevel;
            DurationSeconds = durationSeconds;
        }
    }

    /// <summary>
    /// Turns raw barometer samples into force readings. Pure C#, no Unity types, so it can be tested anywhere.
    /// Idle: the baseline follows the air pressure slowly. Pressed: the baseline is frozen and the pressure
    /// above it is reported. Released: samples are skipped for a moment while the air inside settles.
    /// </summary>
    public class PressureProcessor
    {
        public static readonly float[] DefaultLevelsHpa = { 0.10f, 0.25f, 0.45f, 0.70f };
        /// <summary>
        /// Where levels 1-4 start, as fractions of the user's firm press. Level 1 lies above most light taps
        /// and level 4 leaves room for a firm press that comes out a little weaker than usual.
        /// </summary>
        public static readonly float[] CalibrationFractions = { 0.09f, 0.18f, 0.37f, 0.74f };

        readonly ForceTouchConfig config;
        bool pressed, holdPeak;
        double pressStart, blankUntil = double.NegativeInfinity;
        float peakHpa;
        int peakLevel;
        float[] levels = DefaultLevelsHpa;

        public PressureProcessor(ForceTouchConfig config = null) => this.config = config ?? new ForceTouchConfig();

        public float BaselineHpa { get; private set; } = float.NaN;
        public bool IsPressed => pressed;

        /// <summary>Number of cut-offs the pressure reaches (0 = none).</summary>
        public static int LevelOf(float pressureHpa, float[] levelsHpa) => levelsHpa.Count(l => pressureHpa >= l);

        /// <summary>Scales the level cut-offs to a firm press (or the mean of a few) on this device.</summary>
        public static float[] CalibratedLevels(float firmPressHpa) =>
            CalibrationFractions.Select(f => f * firmPressHpa).ToArray();

        public void StartPress(double time, bool holdPeak, float[] levelsHpa)
        {
            pressed = true;
            this.holdPeak = holdPeak;
            levels = levelsHpa;
            pressStart = time;
            peakHpa = 0f;
            peakLevel = 0;
        }

        public PressResult EndPress(double time)
        {
            pressed = false;
            blankUntil = time + config.ReleaseBlankingSeconds;
            return new PressResult(peakHpa, peakLevel, time - pressStart);
        }

        public void Reset()
        {
            pressed = false;
            BaselineHpa = float.NaN;
            blankUntil = double.NegativeInfinity;
        }

        /// <summary>Feeds one sample; returns a reading while pressed, otherwise null.</summary>
        public ForceReading? OnSample(float hpa, double time)
        {
            if (float.IsNaN(hpa) || float.IsInfinity(hpa)) return null;
            if (!pressed)
            {
                if (time >= blankUntil)
                    BaselineHpa = float.IsNaN(BaselineHpa) ? hpa : BaselineHpa + config.BaselineAlpha * (hpa - BaselineHpa);
                return null;
            }
            if (time <= pressStart) return null; // measured before the finger landed: stale
            if (float.IsNaN(BaselineHpa)) BaselineHpa = hpa;

            float delta = hpa - BaselineHpa;
            float live = delta >= config.NoiseFloorHpa ? delta : 0f;
            if (live > peakHpa) peakHpa = live;

            float pressure = holdPeak ? peakHpa : live;
            int level = LevelOf(pressure, levels);
            bool reachedNewLevel = level > peakLevel;
            if (reachedNewLevel) peakLevel = level;
            return new ForceReading(pressure, level, reachedNewLevel);
        }
    }

    /// <summary>
    /// Simple calibration: the user makes <see cref="Needed"/> firm presses (1 or 3); their mean peak
    /// scales <see cref="PressureProcessor.CalibrationFractions"/>. Presses below
    /// <see cref="MinPeakHpa"/> are taken as accidental taps and not counted.
    /// </summary>
    public class FirmPressCalibration
    {
        public const float DefaultMinPeakHpa = 0.1f;
        readonly List<float> peaks = new List<float>();

        public FirmPressCalibration(int presses = 3, float minPeakHpa = DefaultMinPeakHpa)
        {
            Needed = presses < 1 ? 1 : presses;
            MinPeakHpa = minPeakHpa;
        }

        public int Needed { get; }
        public float MinPeakHpa { get; }
        public int Done => peaks.Count;
        public bool IsComplete => peaks.Count >= Needed;
        public float MeanPeakHpa => peaks.Count == 0 ? 0f : peaks.Average();

        /// <summary>Adds one press; returns false (not counted) if it is too light or calibration is complete.</summary>
        public bool Add(float peakHpa)
        {
            if (IsComplete || peakHpa < MinPeakHpa) return false;
            peaks.Add(peakHpa);
            return true;
        }

        /// <summary>The new cut-offs, or null until all presses are in.</summary>
        public float[] Levels() => IsComplete ? PressureProcessor.CalibratedLevels(MeanPeakHpa) : null;
    }
}
