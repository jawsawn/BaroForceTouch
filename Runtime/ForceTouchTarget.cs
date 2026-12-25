using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace BaroForceTouch
{
    /// <summary>
    /// Drag-and-drop force touch for one object. Add it to any GameObject with a Collider (3D) or
    /// Collider2D, then wire its events in the Inspector, with no code needed. When fingers land on this
    /// object, the press's barometric pressure is reported to it. Several objects (and several fingers on one
    /// object) can be pressed at once; the phone has one barometer, so they all share the same pressure.
    /// </summary>
    [AddComponentMenu("Force Touch/Force Touch Target")]
    public class ForceTouchTarget : MonoBehaviour
    {
        [Tooltip("The first finger landed on this object.")]
        public UnityEvent onPressStart = new UnityEvent();
        [Tooltip("Pressure above the resting baseline, in hPa, on every new barometer sample while pressed.")]
        public UnityEvent<float> onPressureChanged = new UnityEvent<float>();
        [Tooltip("The press on this object got harder than a new force level (1-4). Fires once per level.")]
        public UnityEvent<int> onLevelReached = new UnityEvent<int>();
        [Tooltip("The last finger on this object lifted. Gives the highest force level it reached (0-4).")]
        public UnityEvent<int> onReleased = new UnityEvent<int>();

        public bool IsPressed { get; private set; }
        /// <summary>World points being pressed on this object, one per finger. With a 3D collider they follow the fingers.</summary>
        public IReadOnlyList<Vector3> PressPoints => points;
        /// <summary>The first pressed point (or the last one, after the press).</summary>
        public Vector3 PressPoint => points.Count > 0 ? points[0] : lastPoint;
        public float PressureHpa { get; private set; }
        public int Level { get; private set; }
        /// <summary>The highest level reached in the current (or last) press on this object.</summary>
        public int PeakLevel { get; private set; }

        readonly List<Vector3> points = new List<Vector3>();
        Vector3 lastPoint;

        void OnEnable() => ForceTouch.EnsureInstance();

        // Also runs when the object is destroyed, so popping an object from its own event is safe.
        void OnDisable() => EndPress();

        /// <summary>The enabled target under a screen position (and the world point hit), or null.</summary>
        public static ForceTouchTarget At(Vector2 screenPosition, out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            if (cam == null) return null;
            if (Physics.Raycast(cam.ScreenPointToRay(screenPosition), out var hit))
            {
                point = hit.point;
                return Enabled(hit.collider.GetComponentInParent<ForceTouchTarget>());
            }
            point = cam.ScreenToWorldPoint(screenPosition);
            var hit2D = Physics2D.OverlapPoint(point);
            return hit2D != null ? Enabled(hit2D.GetComponentInParent<ForceTouchTarget>()) : null;
        }

        static ForceTouchTarget Enabled(ForceTouchTarget target) =>
            target != null && target.isActiveAndEnabled ? target : null;

        /// <summary>Where a screen position lands on this object's own colliders, if it does.</summary>
        internal bool Raycast(Vector2 screenPosition, out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            if (cam == null) return false;
            var ray = cam.ScreenPointToRay(screenPosition);
            foreach (var col in GetComponentsInChildren<Collider>())
                if (col.Raycast(ray, out var hit, 1000f)) { point = hit.point; return true; }
            point = cam.ScreenToWorldPoint(screenPosition);
            foreach (var col in GetComponentsInChildren<Collider2D>())
                if (col.OverlapPoint(point)) return true;
            return false;
        }

        internal void BeginPress(Vector3 point)
        {
            IsPressed = true;
            points.Clear();
            points.Add(point);
            lastPoint = point;
            PressureHpa = 0f;
            Level = PeakLevel = 0;
            onPressStart.Invoke();
        }

        /// <summary>A finger that slides off the object keeps its last point.</summary>
        internal void SetPoints(List<Vector3> current)
        {
            if (current.Count == 0) return;
            points.Clear();
            points.AddRange(current);
            lastPoint = points[0];
        }

        internal void UpdatePress(ForceReading reading)
        {
            if (!IsPressed) return;
            PressureHpa = reading.PressureHpa;
            Level = reading.Level;
            onPressureChanged.Invoke(reading.PressureHpa);
            // Levels are counted per object, so a finger that joins mid-press still steps through them.
            while (PeakLevel < Level) onLevelReached.Invoke(++PeakLevel);
        }

        internal void EndPress()
        {
            if (!IsPressed) return;
            IsPressed = false;
            PressureHpa = 0f;
            Level = 0;
            points.Clear();
            onReleased.Invoke(PeakLevel);
        }
    }
}
