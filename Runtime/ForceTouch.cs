using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace BaroForceTouch
{
    /// <summary>
    /// Barometric force touch for Unity: reads the phone's barometer (Input System PressureSensor) and every
    /// finger on the screen, and exposes the current reading plus two events. One per scene is enough; a
    /// <see cref="ForceTouchTarget"/> creates it automatically if the scene has none.
    /// A press lasts from the first finger down to the last finger up. The phone has one barometer, so all
    /// fingers share one pressure reading; each <see cref="ForceTouchTarget"/> under a finger receives it.
    /// Without a barometer (e.g. in the Editor) it simulates pressure from how long you hold.
    /// </summary>
    [AddComponentMenu("Force Touch/Force Touch")]
    public class ForceTouch : MonoBehaviour
    {
        const string CalibrationKey = "BaroForceTouch.levelsHpa";

        [Tooltip("Report the hardest moment of the press so far instead of the current pressure.")]
        public bool holdPeak;
        [Tooltip("Pressure (hPa) at which levels 1-4 start. Calibration replaces these.")]
        public float[] levelsHpa = (float[])PressureProcessor.DefaultLevelsHpa.Clone();
        [Tooltip("Changes smaller than this (hPa) read as zero. Lower it for phones that respond weakly.")]
        public float noiseFloorHpa = 0.05f;
        [Tooltip("Calibration ignores presses weaker than this (hPa). Lower it for phones that respond weakly.")]
        public float minCalibrationPressHpa = FirmPressCalibration.DefaultMinPeakHpa;
        [Tooltip("Without a barometer, pressure grows with the time you hold.")]
        public bool simulateWithoutBarometer = true;
        [Tooltip("Vibrate once for every new force level of a press.")]
        public bool hapticOnLevels = true;

        public event Action<int> LevelReached;       // fired once per level per press
        public event Action<PressResult> Released;   // fired when the last finger lifts

        /// <summary>The ForceTouch of the current scene (the first one enabled).</summary>
        public static ForceTouch Instance { get; private set; }

        public ForceReading Current { get; private set; } = ForceReading.Zero;
        public bool HasBarometer => PressureSensor.current != null;
        public float SampleRateHz { get; private set; }
        public bool IsCalibrating => calibration != null;
        /// <summary>Firm presses counted so far and needed in the running calibration (0 when idle).</summary>
        public int CalibrationDone => calibration?.Done ?? 0;
        public int CalibrationPresses => calibration?.Needed ?? 0;
        /// <summary>Screen position where the current (or last) press started (its first finger).</summary>
        public Vector2 PressPosition { get; private set; }
        /// <summary>Screen position of the first finger this frame (follows it while it moves).</summary>
        public Vector2 PointerPosition { get; private set; }
        /// <summary>Screen positions of every finger on the screen this frame (empty when none).</summary>
        public IReadOnlyList<Vector2> Fingers => fingerPositions;
        /// <summary>The targets being pressed now (one or more fingers on each).</summary>
        public IReadOnlyList<ForceTouchTarget> PressedTargets => pressed;

        readonly ForceTouchConfig config = new ForceTouchConfig();
        PressureProcessor processor;
        readonly List<int> fingerIds = new List<int>();
        readonly List<Vector2> fingerPositions = new List<Vector2>();
        readonly Dictionary<int, ForceTouchTarget> fingerTargets = new Dictionary<int, ForceTouchTarget>();
        readonly List<ForceTouchTarget> pressed = new List<ForceTouchTarget>();
        readonly List<int> lifted = new List<int>();
        readonly List<Vector3> points = new List<Vector3>();
        bool fingersFromTouchscreen;
        double lastSampleTime = -1, rateWindowStart, pressStartForSim;
        int rateSamples;
        FirmPressCalibration calibration;
        bool pressCountsForCalibration; // false for the tap that started calibration

        /// <summary>Returns the scene's ForceTouch, creating one if there is none.</summary>
        public static ForceTouch EnsureInstance() =>
            Instance != null ? Instance : new GameObject("Force Touch").AddComponent<ForceTouch>();

        void Awake()
        {
            processor = new PressureProcessor(config);
            // A calibration belongs to the phone, so it is kept across scenes and app restarts.
            var saved = PlayerPrefs.GetString(CalibrationKey, "").Split(';');
            if (saved.Length == levelsHpa.Length)
                levelsHpa = Array.ConvertAll(saved, s => float.Parse(s, CultureInfo.InvariantCulture));
        }

        void OnEnable()
        {
            if (Instance == null) Instance = this;
            if (HasBarometer) InputSystem.EnableDevice(PressureSensor.current);
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            if (HasBarometer) InputSystem.DisableDevice(PressureSensor.current);
            foreach (var target in pressed) target.EndPress();
            pressed.Clear();
            fingerTargets.Clear();
            Current = ForceReading.Zero;
            processor.Reset();
        }

        /// <summary>
        /// Simple calibration: the next <paramref name="presses"/> firm presses (1 or 3, each above
        /// <see cref="minCalibrationPressHpa"/>) are averaged and the levels are rescaled to this phone and saved.
        /// </summary>
        public void CalibrateWithNextPresses(int presses = 3) =>
            calibration = new FirmPressCalibration(presses, minCalibrationPressHpa);

        /// <summary>One-press calibration; same as <c>CalibrateWithNextPresses(1)</c>.</summary>
        public void CalibrateWithNextPress() => CalibrateWithNextPresses(1);

        void Update()
        {
            bool wasDown = fingerTargets.Count > 0;
            double time = ReadFingers();
            bool isDown = fingerIds.Count > 0;
            if (isDown) PointerPosition = fingerPositions[0];
            if (isDown && !wasDown)
            {
                pressStartForSim = time;
                config.NoiseFloorHpa = noiseFloorHpa;
                processor.StartPress(time, holdPeak, levelsHpa);
                pressCountsForCalibration = IsCalibrating;
                PressPosition = fingerPositions[0];
            }
            TrackTargets();
            ReadBarometer();
            if (wasDown && !isDown && processor.IsPressed) Release(time);
        }

        // New fingers find the target they landed on; a target is released when its last finger lifts;
        // pressed points follow the fingers.
        void TrackTargets()
        {
            // Objects that were destroyed or disabled while pressed have already ended their press.
            pressed.RemoveAll(t => t == null || !t.IsPressed);

            for (int f = 0; f < fingerIds.Count; f++)
            {
                if (fingerTargets.ContainsKey(fingerIds[f])) continue;
                var point = Vector3.zero;
                var target = OverUi(fingerIds[f]) ? null : ForceTouchTarget.At(fingerPositions[f], out point);
                fingerTargets[fingerIds[f]] = target;
                if (target == null || pressed.Contains(target)) continue;
                pressed.Add(target);
                target.BeginPress(point);
            }

            lifted.Clear();
            foreach (var id in fingerTargets.Keys) if (!fingerIds.Contains(id)) lifted.Add(id);
            foreach (var id in lifted)
            {
                var target = fingerTargets[id];
                fingerTargets.Remove(id);
                if (target == null || fingerTargets.ContainsValue(target)) continue;
                if (pressed.Remove(target)) target.EndPress();
            }

            foreach (var target in pressed)
            {
                points.Clear();
                for (int f = 0; f < fingerIds.Count; f++)
                    if (fingerTargets[fingerIds[f]] == target && target.Raycast(fingerPositions[f], out var p))
                        points.Add(p);
                target.SetPoints(points);
            }
        }

        void ReadBarometer()
        {
            float hpa;
            double time;
            if (HasBarometer)
            {
                var sensor = PressureSensor.current;
                if (sensor.lastUpdateTime <= lastSampleTime) return; // no new sample this frame
                hpa = sensor.atmosphericPressure.ReadValue();
                time = sensor.lastUpdateTime;
            }
            else if (simulateWithoutBarometer)
            {
                time = Time.realtimeSinceStartupAsDouble;
                hpa = 1013f + (processor.IsPressed ? Mathf.Min(0.9f, 0.6f * (float)(time - pressStartForSim)) : 0f);
            }
            else return;

            CountRate(time);
            lastSampleTime = time;
            var reading = processor.OnSample(hpa, time);
            if (reading == null) return;
            Current = reading.Value;
            for (int i = 0; i < pressed.Count; i++) pressed[i].UpdatePress(Current);
            if (!Current.ReachedNewLevel) return;
            if (hapticOnLevels) Haptics.Level(Current.Level);
            LevelReached?.Invoke(Current.Level);
        }

        // Fills fingerIds/fingerPositions with every finger down now (the mouse counts as one finger)
        // and returns the input time, in the same clock as the barometer's samples.
        double ReadFingers()
        {
            fingerIds.Clear();
            fingerPositions.Clear();
            double time = Time.realtimeSinceStartupAsDouble;
            fingersFromTouchscreen = Touchscreen.current != null;
            if (fingersFromTouchscreen)
            {
                foreach (var touch in Touchscreen.current.touches)
                {
                    if (!touch.press.isPressed) continue;
                    fingerIds.Add(touch.touchId.ReadValue());
                    fingerPositions.Add(touch.position.ReadValue());
                }
                time = Touchscreen.current.lastUpdateTime;
            }
            else if (Mouse.current != null)
            {
                if (Mouse.current.leftButton.isPressed)
                {
                    fingerIds.Add(0);
                    fingerPositions.Add(Mouse.current.position.ReadValue());
                }
                time = Mouse.current.lastUpdateTime;
            }
            return HasBarometer ? time : Time.realtimeSinceStartupAsDouble; // simulation uses frame time
        }

        void Release(double time)
        {
            var result = processor.EndPress(time);
            Current = ForceReading.Zero;
            if (calibration != null && pressCountsForCalibration && calibration.Add(result.PeakHpa) && calibration.IsComplete)
            {
                levelsHpa = calibration.Levels();
                calibration = null;
                SaveLevels();
            }
            foreach (var target in pressed) target.EndPress();
            pressed.Clear();
            fingerTargets.Clear();
            Released?.Invoke(result);
        }

        void SaveLevels()
        {
            PlayerPrefs.SetString(CalibrationKey,
                string.Join(";", Array.ConvertAll(levelsHpa, l => l.ToString(CultureInfo.InvariantCulture))));
            PlayerPrefs.Save();
        }

        bool OverUi(int fingerId)
        {
            var events = EventSystem.current;
            if (events == null) return false;
            return fingersFromTouchscreen ? events.IsPointerOverGameObject(fingerId) : events.IsPointerOverGameObject();
        }

        void CountRate(double time)
        {
            rateSamples++;
            if (time - rateWindowStart < 1.0) return;
            SampleRateHz = (float)(rateSamples / (time - rateWindowStart));
            rateSamples = 0;
            rateWindowStart = time;
        }
    }
}
