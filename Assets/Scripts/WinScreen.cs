using UnityEngine;

// The victory screen. It appears a moment after you get back to the ship with the Cellar visited.
// It creates itself, so there is nothing to add to the scene. Everything can be tuned in the Inspector
// if you do add it to an object yourself.
public class WinScreen : MonoBehaviour
{
    [Header("Text")]
    public string title = "YOU MADE IT";
    public string subtitle = "You found the Cellar and got back to the ship.";

    [Header("Timing")]
    [Tooltip("Seconds to wait after arriving at the ship so you can see the ship hum and glow first.")]
    public float delay = 1.5f;

    [Header("Look")]
    public Color titleColor = new Color(1f, 0.85f, 0.3f);
    public Color panelColor = new Color(0.04f, 0.05f, 0.09f, 0.92f);

    [Header("Flare (turn off any you don't like)")]
    public bool lightRays = true;
    public bool ringBursts = true;
    public bool fireworks = true;
    public bool confetti = true;
    public bool twinklingStars = true;
    public bool playJingle = true;
    [Range(10, 120)] public int confettiCount = 60;

    // True while the screen is showing (other UI can hide itself).
    public static bool Active { get; private set; }

    private PlayerController player;
    private GridManager grid;
    private DisasterManager disasters;
    private PlacementSystem placement;

    private float wonTime = -1f;
    private bool jingle1, jingle2;
    private float[] cx, cy, cs, cv, cp;
    private Color[] cc;
    private static readonly Color[] Palette =
    {
        new Color(1f, 0.85f, 0.3f), new Color(0.5f, 1f, 0.6f), new Color(1f, 0.55f, 0.2f),
        new Color(1f, 0.4f, 0.4f), new Color(0.6f, 0.9f, 1f)
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate() { Ensure(); }

    // Makes sure there is one Win Screen. Safe to call any number of times.
    public static void Ensure()
    {
        if (FindObjectOfType<WinScreen>() != null) return;
        new GameObject("WinScreen").AddComponent<WinScreen>();
    }

    void Start()
    {
        player = FindObjectOfType<PlayerController>();
        grid = FindObjectOfType<GridManager>();
        disasters = FindObjectOfType<DisasterManager>();
        placement = FindObjectOfType<PlacementSystem>();
        if (player != null) player.WasReset += Hide;

        int n = confettiCount;
        cx = new float[n]; cy = new float[n]; cs = new float[n]; cv = new float[n]; cp = new float[n]; cc = new Color[n];
        for (int i = 0; i < n; i++)
        {
            cx[i] = Random.value; cy[i] = Random.value; cs[i] = Random.Range(4f, 10f);
            cv[i] = Random.Range(0.08f, 0.25f); cp[i] = Random.value * 6.28f;
            cc[i] = Palette[Random.Range(0, Palette.Length)];
        }
    }

    void OnDestroy() { if (player != null) player.WasReset -= Hide; Active = false; }

    void Hide() { wonTime = -1f; Active = false; jingle1 = jingle2 = false; }

    void Update()
    {
        if (player == null) return;
        if (player.HasWon && wonTime < 0f) wonTime = Time.unscaledTime;
        if (!player.HasWon && wonTime >= 0f) Hide();
        Active = wonTime >= 0f && Time.unscaledTime - wonTime >= delay;

        if (Active && playJingle)
        {
            float t = Time.unscaledTime - wonTime - delay;
            if (!jingle1) { jingle1 = true; GameSfx.Play(GameSfx.Sound.DomeEnter); }
            if (!jingle2 && t > 0.4f) { jingle2 = true; GameSfx.Play(GameSfx.Sound.DomeFound); }
        }
    }

    // ---------- Small drawing helpers ----------

    static void Box(Rect r, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
    }

    static void Ring(Vector2 center, float radius, float width, Color c)
    {
        GUI.color = c;
        GUI.DrawTexture(new Rect(center.x - radius, center.y - radius, radius * 2f, radius * 2f), Texture2D.whiteTexture,
            ScaleMode.StretchToFill, true, 0f, Color.white, new Vector4(width, width, width, width), radius);
    }

    // A square turned 45 degrees: a little diamond sparkle.
    static void Diamond(Vector2 center, float size, Color c)
    {
        Matrix4x4 m = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, center);
        Box(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), c);
        GUI.matrix = m;
    }

    static float EaseOutBack(float x)
    {
        x = Mathf.Clamp01(x);
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(x - 1f, 3f) + c1 * Mathf.Pow(x - 1f, 2f);
    }

    void OnGUI()
    {
        if (!Active || player == null) return;
        GUI.depth = -200;

        float t = Time.unscaledTime - wonTime - delay;
        float fade = Mathf.Clamp01(t / 0.7f);
        float sc = Mathf.Clamp(Screen.height / 720f, 0.8f, 2.5f);
        Matrix4x4 baseMatrix = GUI.matrix;

        float pw = 560f * sc, ph = 410f * sc;
        Rect panel = new Rect((Screen.width - pw) * 0.5f, (Screen.height - ph) * 0.5f, pw, ph);
        Vector2 center = panel.center;

        // Dim the game.
        Box(new Rect(0, 0, Screen.width, Screen.height), new Color(0.01f, 0.02f, 0.04f, 0.74f * fade));

        // Slowly turning light rays behind the panel.
        if (lightRays)
        {
            float rayLen = Mathf.Max(Screen.width, Screen.height);
            for (int i = 0; i < 12; i++)
            {
                GUI.matrix = baseMatrix;
                GUIUtility.RotateAroundPivot(i * 30f + t * 8f, center);
                float a = (0.07f + 0.05f * Mathf.Sin(t * 1.5f + i)) * fade;
                Box(new Rect(center.x - 22f * sc, center.y, 44f * sc, rayLen), new Color(titleColor.r, titleColor.g, titleColor.b, a));
            }
            GUI.matrix = baseMatrix;
        }

        // Rings that burst outwards when the screen opens.
        if (ringBursts)
        {
            for (int i = 0; i < 3; i++)
            {
                float k = (t - 0.1f - i * 0.18f) / 1.1f;
                if (k < 0f || k > 1f) continue;
                float r = Mathf.Lerp(40f, 520f, 1f - Mathf.Pow(1f - k, 3f)) * sc;
                Ring(center, r, 3f * sc * (1f - k) + 1f, new Color(titleColor.r, titleColor.g, titleColor.b, 0.8f * (1f - k)));
            }
        }

        // Fireworks: little bursts that go off now and then.
        if (fireworks)
        {
            const float gap = 0.85f, life = 1.5f;
            for (int k = 0; k <= (int)(t / gap); k++)
            {
                float age = t - (0.5f + k * gap);
                if (age < 0f || age > life) continue;
                var rng = new System.Random(k * 7919 + 13);
                Vector2 origin = new Vector2(
                    Screen.width * (0.12f + 0.76f * (float)rng.NextDouble()),
                    Screen.height * (0.10f + 0.40f * (float)rng.NextDouble()));
                Color col = Palette[rng.Next(Palette.Length)];
                for (int p = 0; p < 16; p++)
                {
                    float ang = p / 16f * Mathf.PI * 2f + (float)rng.NextDouble() * 0.3f;
                    float speed = (110f + (float)rng.NextDouble() * 90f) * sc;
                    Vector2 pos = origin + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * speed * age
                                  + new Vector2(0f, 90f * sc * age * age);
                    float a = Mathf.Clamp01(1f - age / life) * fade;
                    float s = (6f - 3f * age / life) * sc;
                    Box(new Rect(pos.x - s * 0.5f, pos.y - s * 0.5f, s, s), new Color(col.r, col.g, col.b, a));
                }
                // The flash at the start.
                if (age < 0.15f) Ring(origin, 30f * sc * (age / 0.15f), 3f, new Color(1f, 1f, 1f, 1f - age / 0.15f));
            }
        }

        // Falling sparkles.
        if (confetti && cx != null)
        {
            for (int i = 0; i < cx.Length; i++)
            {
                float y = Mathf.Repeat(cy[i] + t * cv[i], 1f);
                float x = cx[i] + Mathf.Sin(t * 1.4f + cp[i]) * 0.02f;
                float tw = 0.55f + 0.45f * Mathf.Sin(t * 5f + cp[i]);
                float s = cs[i] * sc;
                Box(new Rect(x * Screen.width, y * Screen.height, s, s * (0.5f + 0.5f * Mathf.Abs(Mathf.Sin(t * 3f + cp[i])))),
                    new Color(cc[i].r, cc[i].g, cc[i].b, tw * fade));
            }
        }

        // Panel: grows in with a little overshoot, then floats gently.
        float pop = Mathf.LerpUnclamped(0.6f, 1f, EaseOutBack(t / 0.55f));
        float bob = Mathf.Sin(t * 1.6f) * 3f * sc;
        GUI.matrix = baseMatrix;
        GUIUtility.ScaleAroundPivot(Vector2.one * pop, center);
        GUI.matrix = GUI.matrix * Matrix4x4.Translate(new Vector3(0f, bob, 0f));

        // Soft glow behind the panel.
        for (int g = 3; g >= 1; g--)
        {
            float grow = g * 10f * sc;
            GUI.color = new Color(titleColor.r, titleColor.g, titleColor.b, (0.05f + 0.025f * Mathf.Sin(t * 2f)) * fade);
            GUI.DrawTexture(new Rect(panel.x - grow, panel.y - grow, panel.width + grow * 2f, panel.height + grow * 2f),
                Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, (18f + grow) * sc);
        }
        GUI.color = new Color(panelColor.r, panelColor.g, panelColor.b, panelColor.a * fade);
        GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, 18f * sc);

        // A light that sweeps across the top edge.
        float sweep = Mathf.Repeat(t * 0.5f, 1.6f) - 0.3f;
        Box(new Rect(panel.x + panel.width * Mathf.Clamp01(sweep) - 40f * sc * 0.5f, panel.y, 40f * sc, 4f * sc), new Color(1f, 1f, 1f, 0.9f * fade));
        Box(new Rect(panel.x, panel.y, panel.width, 4f * sc), new Color(titleColor.r, titleColor.g, titleColor.b, 0.55f * fade));

        // Twinkling stars at the corners.
        if (twinklingStars)
        {
            Vector2[] spots = { new Vector2(panel.x + 26f * sc, panel.y + 30f * sc), new Vector2(panel.xMax - 26f * sc, panel.y + 30f * sc),
                                new Vector2(panel.x + 18f * sc, panel.yMax - 40f * sc), new Vector2(panel.xMax - 18f * sc, panel.yMax - 40f * sc) };
            for (int i = 0; i < spots.Length; i++)
            {
                float tw = Mathf.Abs(Mathf.Sin(t * 2.2f + i * 1.7f));
                Diamond(spots[i], (6f + 10f * tw) * sc, new Color(1f, 0.95f, 0.7f, (0.4f + 0.6f * tw) * fade));
            }
        }

        // Title: each letter drops in with a bounce, then ripples, with a shine passing through.
        var letter = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(56 * sc), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        float total = 0f;
        float[] widths = new float[title.Length];
        for (int i = 0; i < title.Length; i++)
        {
            widths[i] = letter.CalcSize(new GUIContent(title[i].ToString())).x;
            total += widths[i];
        }
        float lx = center.x - total * 0.5f;
        float shine = Mathf.Repeat(t * 0.55f - 0.6f, 2.2f);
        for (int i = 0; i < title.Length; i++)
        {
            float k = (t - 0.2f - i * 0.06f) / 0.5f;
            if (k > 0f && title[i] != ' ')
            {
                float drop = (1f - EaseOutBack(k)) * -80f * sc;
                float wave = k >= 1f ? Mathf.Sin(t * 3f + i * 0.6f) * 4f * sc : 0f;
                float a = Mathf.Clamp01(k * 2f) * fade;
                float glint = Mathf.Clamp01(1f - Mathf.Abs(i / (float)Mathf.Max(1, title.Length - 1) - shine) * 5f);
                Rect r = new Rect(lx, panel.y + 30f * sc + drop + wave, widths[i] + 4f, 80f * sc);

                letter.normal.textColor = new Color(0f, 0f, 0f, 0.5f * a);
                GUI.Label(new Rect(r.x + 3f, r.y + 3f, r.width, r.height), title[i].ToString(), letter);
                Color tc = Color.Lerp(titleColor, Color.white, glint);
                letter.normal.textColor = new Color(tc.r, tc.g, tc.b, a);
                GUI.Label(r, title[i].ToString(), letter);
            }
            lx += widths[i];
        }

        // Subtitle fades up.
        var mid = new GUIStyle(letter) { fontSize = Mathf.RoundToInt(20 * sc), fontStyle = FontStyle.Normal, wordWrap = true };
        float sa = Mathf.Clamp01((t - 0.9f) / 0.4f) * fade;
        mid.normal.textColor = new Color(0.9f, 0.95f, 1f, sa);
        GUI.Label(new Rect(panel.x + 20f * sc, panel.y + 118f * sc + (1f - sa) * 10f * sc, panel.width - 40f * sc, 40f * sc), subtitle, mid);

        // Stats: slide in one after another, and the numbers count up.
        var small = new GUIStyle(letter) { fontSize = Mathf.RoundToInt(19 * sc), fontStyle = FontStyle.Normal, alignment = TextAnchor.MiddleLeft };
        int domes = grid != null ? grid.Goals.Count : 0;
        int turns = disasters != null ? disasters.Turn : 0;
        DrawStat(panel, 0, sc, t, small, "Domes visited", domes, new Color(0.6f, 0.9f, 1f));
        DrawStat(panel, 1, sc, t, small, "Turns taken", turns, new Color(1f, 0.85f, 0.3f));

        ResourceColors rc = ResourceColors.Get();
        DrawStat(panel, 2, sc, t, small, "Bio left", player.GetResource(ResourceType.Bio), rc.ColorFor(ResourceType.Bio));
        DrawStat(panel, 3, sc, t, small, "Scrap left", player.GetResource(ResourceType.Scrap), rc.ColorFor(ResourceType.Scrap));
        DrawStat(panel, 4, sc, t, small, "Rations left", player.GetResource(ResourceType.Rations), rc.ColorFor(ResourceType.Rations));

        // Restart button: breathes, and grows when the mouse is over it.
        float ba = Mathf.Clamp01((t - 1.9f) / 0.4f);
        Rect btn = new Rect(center.x - 110f * sc, panel.yMax - 74f * sc, 220f * sc, 52f * sc);
        bool hover = btn.Contains(Event.current.mousePosition);
        float breathe = 1f + 0.03f * Mathf.Sin(t * 3.5f) + (hover ? 0.06f : 0f);
        Matrix4x4 keep = GUI.matrix;
        GUIUtility.ScaleAroundPivot(Vector2.one * breathe, btn.center);
        GUI.color = new Color(titleColor.r, titleColor.g, titleColor.b, 0.25f * ba * (0.6f + 0.4f * Mathf.Sin(t * 3.5f)));
        GUI.DrawTexture(new Rect(btn.x - 6f * sc, btn.y - 6f * sc, btn.width + 12f * sc, btn.height + 12f * sc),
            Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, Color.white, Vector4.zero, 10f * sc);
        GUI.color = new Color(1f, 1f, 1f, ba);
        var bs = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(22 * sc), fontStyle = FontStyle.Bold };
        if (GUI.Button(btn, "Play Again", bs) && ba > 0.8f)
        {
            if (placement != null) placement.RestartGame();
            else player.ResetPlayer();
        }
        GUI.matrix = keep;

        GUI.color = Color.white;
        GUI.matrix = baseMatrix;
    }

    void DrawStat(Rect panel, int index, float sc, float t, GUIStyle style, string label, int value, Color dot)
    {
        float k = Mathf.Clamp01((t - 1.2f - index * 0.14f) / 0.4f);
        if (k <= 0f) return;

        float slide = (1f - EaseOutBack(k)) * -60f * sc;
        float shown = Mathf.Round(value * Mathf.Clamp01((t - 1.2f - index * 0.14f) / 0.8f)); // counts up
        float y = panel.y + (170f + index * 34f) * sc;
        float x = panel.x + 110f * sc + slide;

        Box(new Rect(x, y + 9f * sc, 14f * sc, 14f * sc), new Color(dot.r, dot.g, dot.b, k));

        style.alignment = TextAnchor.MiddleLeft;
        style.normal.textColor = new Color(0.85f, 0.9f, 1f, k);
        GUI.Label(new Rect(x + 26f * sc, y, 260f * sc, 32f * sc), label, style);

        style.alignment = TextAnchor.MiddleRight;
        style.normal.textColor = new Color(1f, 1f, 1f, k);
        GUI.Label(new Rect(x + 230f * sc, y, 100f * sc, 32f * sc), shown.ToString("0"), style);
        style.alignment = TextAnchor.MiddleLeft;
    }
}