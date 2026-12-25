using UnityEngine;

namespace BaroForceTouch.Samples
{
    /// <summary>
    /// Press anywhere to squash the ball, let go to jump. The harder the press, the higher the jump.
    /// Touch the blue bar at the bottom to calibrate for your phone (three firm presses).
    /// Add this to an empty GameObject in an empty scene and press Play.
    /// </summary>
    public class PressToJump : MonoBehaviour
    {
        public float jumpHeightPerLevel = 1.4f;

        static readonly Color[] LevelColors =
        {
            Color.white, new Color(0.35f, 0.7f, 1f), new Color(0.45f, 0.85f, 0.5f),
            new Color(1f, 0.8f, 0.3f), new Color(1f, 0.45f, 0.35f)
        };

        // Android builds leave out parts of Unity that no script mentions, and CreatePrimitive needs these.
        MeshFilter KeepMesh { get; }
        MeshRenderer KeepRenderer { get; }
        SphereCollider KeepSphere { get; }
        BoxCollider KeepBox { get; }

        ForceTouch force;
        Transform ball;
        Material ballColor;
        float speed;
        bool jumping;
        int lastLevel;

        void Start()
        {
            force = ForceTouch.EnsureInstance();
            force.Released += Jump;

            var cam = Camera.main != null ? Camera.main : new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.12f, 0.2f);

            Shape(PrimitiveType.Cube, new Vector3(0f, -2.75f, 0f), new Vector3(20f, 0.5f, 1f), new Color(0.2f, 0.24f, 0.38f));
            var ballObject = Shape(PrimitiveType.Sphere, Vector3.down * 2f, Vector3.one, Color.white);
            ball = ballObject.transform;
            ballColor = ballObject.GetComponent<Renderer>().material;

            // The calibration bar is a normal object with a Force Touch Target on it.
            var bar = Shape(PrimitiveType.Cube, new Vector3(0f, -4.2f, 0f), new Vector3(3.6f, 0.8f, 1f), new Color(0.2f, 0.45f, 0.8f));
            bar.AddComponent<ForceTouchTarget>().onPressStart.AddListener(() => force.CalibrateWithNextPresses(3));
        }

        void OnDestroy()
        {
            if (force != null) force.Released -= Jump;
        }

        void Update()
        {
            float hardest = force.levelsHpa[force.levelsHpa.Length - 1];
            float squash = 0.35f * Mathf.Clamp01(force.Current.PressureHpa / hardest);
            ball.localScale = new Vector3(1f + squash, 1f - squash, 1f);
            ballColor.color = LevelColors[Mathf.Clamp(force.Current.Level, 0, LevelColors.Length - 1)];

            float ground = -2.5f + ball.localScale.y / 2f;
            float y = ground;
            if (jumping)
            {
                speed -= 20f * Time.deltaTime;
                y = Mathf.Max(ground, ball.position.y + speed * Time.deltaTime);
                jumping = y > ground;
            }
            ball.position = new Vector3(0f, y, 0f);
        }

        void Jump(PressResult press)
        {
            if (force.IsCalibrating || press.PeakLevel == 0 || jumping) return;
            lastLevel = press.PeakLevel;
            jumping = true;
            ball.position = Vector3.down * 2f; // stand up first, or the floor would stop the jump
            speed = Mathf.Sqrt(2f * 20f * jumpHeightPerLevel * press.PeakLevel);
        }

        void OnGUI()
        {
            var style = new GUIStyle(GUI.skin.label) { fontSize = Screen.height / 38, alignment = TextAnchor.MiddleCenter };
            float w = Screen.width, h = Screen.height / 20f;
            string source = force.HasBarometer ? $"barometer, {force.SampleRateHz:0} Hz" : "no barometer: hold to press harder";
            GUI.Label(new Rect(0, h, w, h), $"Level {force.Current.Level} of 4   ·   {force.Current.PressureHpa:0.00} hPa", style);
            GUI.Label(new Rect(0, 2f * h, w, h), $"Last jump: level {lastLevel}", style);
            GUI.Label(new Rect(0, 3f * h, w, h), source, style);
            string calibrate = force.IsCalibrating
                ? $"Press firmly ({force.CalibrationDone + 1} of {force.CalibrationPresses})"
                : "Calibrate";
            GUI.Label(new Rect(0, Screen.height * 0.92f - h / 2f, w, h), calibrate, style);
        }

        // Sprites/Default is in every build and works in every render pipeline.
        static GameObject Shape(PrimitiveType type, Vector3 position, Vector3 scale, Color color)
        {
            var shape = GameObject.CreatePrimitive(type);
            shape.transform.position = position;
            shape.transform.localScale = scale;
            shape.GetComponent<Renderer>().material = new Material(Shader.Find("Sprites/Default")) { color = color };
            return shape;
        }
    }
}
