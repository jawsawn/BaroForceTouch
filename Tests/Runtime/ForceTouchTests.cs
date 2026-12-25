using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace BaroForceTouch.Tests
{
    /// <summary>Feeds a virtual barometer and a virtual touchscreen through the real components.</summary>
    public class ForceTouchTests
    {
        const string SavedLevels = "BaroForceTouch.levelsHpa";

        PressureSensor barometer;
        Touchscreen screen;
        ForceTouch force;
        ForceTouchTarget target;
        Camera cam;
        string savedLevels;
        InputSettings.BackgroundBehavior background;
        InputSettings.EditorInputBehaviorInPlayMode editorInput;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            savedLevels = PlayerPrefs.GetString(SavedLevels, "");
            PlayerPrefs.DeleteKey(SavedLevels);
            background = InputSystem.settings.backgroundBehavior;
            editorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            // The virtual touches must reach the game even when its window has no focus.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            barometer = InputSystem.AddDevice<PressureSensor>();
            screen = InputSystem.AddDevice<Touchscreen>();

            cam = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = true;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            target = GameObject.CreatePrimitive(PrimitiveType.Sphere).AddComponent<ForceTouchTarget>();
            force = ForceTouch.Instance; // created by the target
            force.hapticOnLevels = false;
            yield return Air(1013f, 3);
        }

        [TearDown]
        public void TearDown()
        {
            if (target != null) Object.DestroyImmediate(target.gameObject);
            Object.DestroyImmediate(force.gameObject);
            Object.DestroyImmediate(cam.gameObject);
            InputSystem.RemoveDevice(barometer);
            InputSystem.RemoveDevice(screen);
            InputSystem.settings.backgroundBehavior = background;
            InputSystem.settings.editorInputBehaviorInPlayMode = editorInput;
            if (savedLevels == "") PlayerPrefs.DeleteKey(SavedLevels);
            else PlayerPrefs.SetString(SavedLevels, savedLevels);
        }

        IEnumerator Air(float hpa, int frames = 2)
        {
            for (int i = 0; i < frames; i++)
            {
                InputSystem.QueueDeltaStateEvent(barometer.atmosphericPressure, hpa);
                yield return null;
                yield return null;
            }
        }

        void Finger(int id, UnityEngine.InputSystem.TouchPhase phase, Vector2 position) =>
            InputSystem.QueueStateEvent(screen, new TouchState { touchId = id, phase = phase, position = position });

        IEnumerator Press(float hpa, Vector2 position)
        {
            Finger(1, UnityEngine.InputSystem.TouchPhase.Began, position);
            yield return null;
            yield return Air(1013f + hpa);
            Finger(1, UnityEngine.InputSystem.TouchPhase.Ended, position);
            yield return null;
            yield return null;
            double until = Time.realtimeSinceStartupAsDouble + 0.2; // blanking after a release
            while (Time.realtimeSinceStartupAsDouble < until) yield return null;
            yield return Air(1013f, 2);
        }

        Vector2 Centre => cam.WorldToScreenPoint(Vector3.zero);
        Vector2 Corner => new Vector2(2f, 2f);

        [UnityTest]
        public IEnumerator BarometerPressReachesTheObjectUnderTheFinger()
        {
            var levels = new List<int>();
            int started = 0, releasedLevel = -1;
            PressResult result = default;
            target.onPressStart.AddListener(() => started++);
            target.onLevelReached.AddListener(levels.Add);
            target.onReleased.AddListener(l => releasedLevel = l);
            force.Released += r => result = r;

            Assert.IsTrue(force.HasBarometer);
            yield return Press(0.5f, Centre);

            Assert.AreEqual(1, started);
            Assert.AreEqual(new[] { 1, 2, 3 }, levels);
            Assert.AreEqual(3, releasedLevel);
            Assert.AreEqual(0.5f, result.PeakHpa, 0.02f);
            Assert.AreEqual(0, force.Current.Level);
        }

        [UnityTest]
        public IEnumerator PressBesideTheObjectIsNotReportedToIt()
        {
            int started = 0, peak = -1;
            target.onPressStart.AddListener(() => started++);
            force.Released += r => peak = r.PeakLevel;
            yield return Press(0.5f, Corner);
            Assert.AreEqual(0, started);
            Assert.AreEqual(3, peak);
        }

        [UnityTest]
        public IEnumerator ThreeFirmPressesSetAndSaveTheLevels()
        {
            force.CalibrateWithNextPresses(3);
            yield return Press(0.06f, Centre); // too light: not counted
            Assert.AreEqual(0, force.CalibrationDone);
            for (int i = 0; i < 3; i++) yield return Press(2f, Centre);
            Assert.IsFalse(force.IsCalibrating);
            Assert.AreEqual(1.48f, force.levelsHpa[3], 0.05f);
            StringAssert.Contains(";", PlayerPrefs.GetString(SavedLevels));
        }

        [UnityTest]
        public IEnumerator TouchThatStartsCalibrationIsNotCounted()
        {
            target.onPressStart.AddListener(() => { if (!force.IsCalibrating) force.CalibrateWithNextPresses(1); });
            yield return Press(1f, Centre);
            Assert.IsTrue(force.IsCalibrating);
            Assert.AreEqual(0, force.CalibrationDone);
        }

        [UnityTest]
        public IEnumerator DisablingDuringAPressReleasesTheObject()
        {
            int released = 0;
            target.onReleased.AddListener(_ => released++);
            Finger(1, UnityEngine.InputSystem.TouchPhase.Began, Centre);
            yield return null;
            yield return Air(1013.5f);
            Assert.IsTrue(target.IsPressed);
            force.enabled = false;
            Assert.IsFalse(target.IsPressed);
            Assert.AreEqual(1, released);
        }

        [UnityTest]
        public IEnumerator HidingAPressedObjectReleasesItOnce()
        {
            int released = 0;
            target.onLevelReached.AddListener(_ => target.gameObject.SetActive(false));
            target.onReleased.AddListener(level => { released++; Assert.AreEqual(1, level); });
            yield return Press(0.5f, Centre);
            Assert.AreEqual(1, released);
            Assert.AreEqual(0, force.PressedTargets.Count);
        }

        [UnityTest]
        public IEnumerator ObjectCanBeDestroyedByItsOwnEvent()
        {
            int peak = -1;
            target.onLevelReached.AddListener(_ => Object.Destroy(target.gameObject));
            force.Released += r => peak = r.PeakLevel;
            yield return Press(0.5f, Centre); // an exception in any frame fails the test
            Assert.IsTrue(target == null);
            Assert.AreEqual(3, peak);
        }
    }
}
