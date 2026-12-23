using Hanabi.Unity;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Add this to an empty object in a new 2D scene, and press Play. The player follows the mouse. Click for the next pattern.
public sealed class HanabiDemo : MonoBehaviour
{
    [SerializeField] private HanabiScript[] scripts;
    [SerializeField, Range(0, 3)] private float difficulty = 1;

    private Camera view;
    private HanabiField field;
    private HanabiEmitter boss;
    private Transform player;
    private int current;
    private int hits;

    private void Start()
    {
        view = Camera.main;
        if (view == null || scripts == null || scripts.Length == 0)
        {
            Debug.LogError("The demo needs a main camera, and at least one Hanabi script in its list.", this);
            enabled = false;
            return;
        }
        view.orthographic = true;
        view.orthographicSize = 5;
        view.transform.position = new Vector3(0, 0, -10);
        view.backgroundColor = new Color(0.05f, 0.05f, 0.12f);
        view.clearFlags = CameraClearFlags.SolidColor;

        player = CreateDot("Player", new Vector3(0, -3), 0.12f, Color.white);
        field = new GameObject("Bullet Field").AddComponent<HanabiField>();
        field.Player = player;
        field.Difficulty = difficulty;
        field.PlayerHit.AddListener(_ => hits++);

        boss = CreateDot("Boss", new Vector3(0, 2.5f), 0.4f, new Color(1, 0.6f, 0.2f)).gameObject.AddComponent<HanabiEmitter>();
        boss.Play(scripts[0]);
    }

    private void Update()
    {
        ReadPointer(out var position, out var clicked);
        var target = view.ScreenToWorldPoint(position);
        target.z = 0;
        player.position = target;
        field.Difficulty = difficulty;
        if (!clicked) return;
        current = (current + 1) % scripts.Length;
        field.ClearBullets();
        boss.transform.position = new Vector3(0, 2.5f);
        boss.Play(scripts[current]);
    }

    private void OnGUI()
    {
        if (field != null) GUILayout.Label($"{scripts[current].name}\n{field.World.Bullets.Count} bullets, hit {hits} times\nClick for the next pattern");
    }

    private static void ReadPointer(out Vector3 position, out bool clicked)
    {
#if ENABLE_INPUT_SYSTEM
        var mouse = Mouse.current;
        position = mouse != null ? (Vector3)mouse.position.ReadValue() : Vector3.zero;
        clicked = mouse != null && mouse.leftButton.wasPressedThisFrame;
#else
        position = Input.mousePosition;
        clicked = Input.GetMouseButtonDown(0);
#endif
    }

    private static Transform CreateDot(string name, Vector3 position, float size, Color color)
    {
        var dot = new GameObject(name).AddComponent<SpriteRenderer>();
        dot.sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
        dot.color = color;
        dot.sortingOrder = 1;
        dot.transform.position = position;
        dot.transform.localScale = new Vector3(size, size, 1);
        dot.transform.rotation = Quaternion.Euler(0, 0, 45);
        return dot.transform;
    }

#if UNITY_EDITOR
    // Fills in the list when the component is added.
    private void Reset()
    {
        var found = UnityEditor.AssetDatabase.FindAssets("t:HanabiScript");
        var paths = System.Array.ConvertAll(found, UnityEditor.AssetDatabase.GUIDToAssetPath);
        System.Array.Sort(paths, string.CompareOrdinal);
        scripts = System.Array.ConvertAll(paths, UnityEditor.AssetDatabase.LoadAssetAtPath<HanabiScript>);
    }
#endif
}
