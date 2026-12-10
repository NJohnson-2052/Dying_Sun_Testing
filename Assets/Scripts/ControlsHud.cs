using UnityEngine;

// A small on-screen panel on the right side that lists the controls and has a button to swap the camera view.
// Click its header (or press H) to fold it away. It creates itself, so there is nothing to set up.
public class ControlsHud : MonoBehaviour
{
    [Tooltip("Press this to fold the controls panel away or open it again.")]
    [SerializeField] private KeyCode toggleKey = KeyCode.H;

    [Tooltip("Start with the controls panel open.")]
    [SerializeField] private bool startOpen = true;

    private const float Width = 230f;
    private const float Top = 290f;
    private const float Margin = 10f;
    private const float HeaderHeight = 24f;
    private const float RowHeight = 20f;

    private static ControlsHud instance;
    private CameraFollow cameraFollow;
    private bool open;
    private Rect lastRect;

    // Lets other scripts (tile placing) ignore clicks that land on this panel.
    public static bool IsMouseOver()
    {
        if (instance == null) return false;
        Vector2 m = Input.mousePosition;
        m.y = Screen.height - m.y;
        return instance.lastRect.Contains(m);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate() { Ensure(); }

    // Makes sure there is one Controls HUD. Safe to call any number of times.
    public static void Ensure()
    {
        if (FindObjectOfType<ControlsHud>() != null) return;
        if (FindObjectOfType<PlayerController>() == null) return;
        new GameObject("Controls HUD").AddComponent<ControlsHud>();
    }

    void Awake()
    {
        instance = this;
        open = startOpen;
    }

    void Update()
    {
        if (Input.GetKeyDown(toggleKey)) open = !open;
    }

    static void Fill(Rect rect, Color color)
    {
        Color old = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = old;
    }

    void OnGUI()
    {
        if (cameraFollow == null && Camera.main != null) cameraFollow = Camera.main.GetComponent<CameraFollow>();

        string[,] rows =
        {
            { "Pan camera", "WASD / screen edge" },
            { "Zoom", "Scroll wheel" },
            { "Centre on player", "Hold Space" },
            { "Lock camera", "Y" },
            { "Rotate tile", "R / right-click" },
            { "Place tile", "Left-click" },
            { "Crafting panel", "C" },
            { "Music on/off", "M" },
            { "Hide this panel", toggleKey.ToString() },
        };

        int rowCount = rows.GetLength(0);
        float buttonRow = cameraFollow != null ? 30f : 0f;
        float height = HeaderHeight + (open ? buttonRow + rowCount * RowHeight + 8f : 0f);
        float top = Mathf.Max(Top, GameHud.RightBottom + 12f); // sit under the goal card, whatever size it is
        Rect panel = new Rect(Screen.width - Width - Margin, top, Width, height);
        lastRect = panel;

        // Header: click it to fold the panel.
        Fill(new Rect(panel.x, panel.y, panel.width, HeaderHeight - 2f), new Color(0.1f, 0.1f, 0.14f, 0.92f));
        var header = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        header.normal.textColor = Color.white;
        GUI.Label(new Rect(panel.x + 8f, panel.y, panel.width - 16f, HeaderHeight - 2f),
                  (open ? "v " : "> ") + "Controls  [" + toggleKey + "]", header);
        if (GUI.Button(new Rect(panel.x, panel.y, panel.width, HeaderHeight - 2f), GUIContent.none, GUIStyle.none))
            open = !open;

        if (!open) return;

        Fill(new Rect(panel.x, panel.y + HeaderHeight, panel.width, height - HeaderHeight), new Color(0.12f, 0.12f, 0.16f, 0.85f));

        float y = panel.y + HeaderHeight + 4f;

        // The camera view button.
        if (cameraFollow != null)
        {
            string label = "View: " + (cameraFollow.IsTopDown ? "Top-down" : "Angled") + "   [V]";
            if (GUI.Button(new Rect(panel.x + 8f, y, panel.width - 16f, 24f), label)) cameraFollow.ToggleView();
            y += buttonRow;
        }

        var key = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
        key.normal.textColor = new Color(0.8f, 0.82f, 0.9f);
        var value = new GUIStyle(key) { alignment = TextAnchor.MiddleRight, fontStyle = FontStyle.Bold };
        value.normal.textColor = new Color(1f, 0.9f, 0.45f);

        for (int i = 0; i < rowCount; i++)
        {
            GUI.Label(new Rect(panel.x + 8f, y, 110f, RowHeight), rows[i, 0], key);
            GUI.Label(new Rect(panel.x + 100f, y, panel.width - 108f, RowHeight), rows[i, 1], value);
            y += RowHeight;
        }
    }
}