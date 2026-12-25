using UnityEngine;

namespace BaroForceTouch.Samples
{
    /// <summary>
    /// A sheet of bubbles. Each one has its own Force Touch Target and pops when the press reaches its
    /// level: blue is light, green medium, yellow firm, red hard. When all are gone, a new sheet appears.
    /// Add this to an empty GameObject in an empty scene and press Play.
    /// </summary>
    public class BubbleWrap : MonoBehaviour
    {
        public int columns = 4, rows = 6;

        static readonly Color[] LevelColors =
        {
            new Color(0.35f, 0.7f, 1f), new Color(0.45f, 0.85f, 0.5f),
            new Color(1f, 0.8f, 0.3f), new Color(1f, 0.45f, 0.35f)
        };
        static readonly Color Popped = new Color(0.16f, 0.19f, 0.3f);

        // Android builds leave out parts of Unity that no script mentions, and CreatePrimitive needs these.
        MeshFilter KeepMesh { get; }
        MeshRenderer KeepRenderer { get; }
        SphereCollider KeepSphere { get; }

        Camera cam;
        int left;

        void Start()
        {
            cam = Camera.main != null ? Camera.main : new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            cam.orthographic = true;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.12f, 0.2f);
            NewSheet();
        }

        // Keeps the whole sheet visible, also when the screen turns.
        void Update() => cam.orthographicSize = Mathf.Max(rows, columns / cam.aspect) / 2f + 0.5f;

        void NewSheet()
        {
            foreach (Transform old in transform) Destroy(old.gameObject);
            left = columns * rows;
            for (int i = 0; i < columns * rows; i++)
                Bubble(new Vector3(i % columns - (columns - 1) / 2f, i / columns - (rows - 1) / 2f, 0f), Random.Range(1, 5));
        }

        void Bubble(Vector3 position, int level)
        {
            var bubble = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            bubble.transform.SetParent(transform);
            bubble.transform.position = position;
            bubble.transform.localScale = Vector3.one * 0.85f;
            // Sprites/Default is in every build and works in every render pipeline.
            var material = new Material(Shader.Find("Sprites/Default")) { color = LevelColors[level - 1] };
            bubble.GetComponent<Renderer>().material = material;

            bool popped = false;
            // The same events can be connected in the Inspector instead.
            var target = bubble.AddComponent<ForceTouchTarget>();
            target.onLevelReached.AddListener(reached =>
            {
                if (popped || reached != level) return;
                popped = true;
                bubble.transform.localScale = Vector3.one * 0.6f;
                bubble.GetComponent<Renderer>().material.color = Popped;
                if (--left == 0) Invoke(nameof(NewSheet), 1f);
            });
        }
    }
}
