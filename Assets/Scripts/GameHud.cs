using System.Collections.Generic;
using UnityEngine;

// The main on-screen HUD, redrawn big and clear, with small animations:
//   Top centre : the TURN counter, the disaster countdown (with a progress bar) and the "Sheltered" badge
//   Top right  : the dome count, one progress square per dome, and the current goal
//
// Design rules used: three levels of importance (big numbers, medium titles, small labels), a consistent 8-point spacing,
// strong contrast on dark panels, colour always paired with text (green = safe, amber = soon, red = danger),
// and everything scales with the screen height so it stays readable on any monitor.
//
// This creates itself, so nothing needs setting up. It replaces the old small HUD text automatically.
// To go back to the old text, untick this component (or delete the "Game HUD" object once it exists in the scene).
public class GameHud : MonoBehaviour
{
    public static bool Active { get; private set; }
    public static float RightBottom { get; private set; } // lets the controls panel sit underneath

    [Tooltip("Make the whole HUD bigger or smaller. 1 = scaled to your screen height.")]
    [Range(0.6f, 2f)] [SerializeField] private float sizeMultiplier = 1f;

    [Tooltip("Off: the HUD is completely still (no pops, flares or sparkles).")]
    [SerializeField] private bool animations = true;

    private static readonly Color Panel = new Color(0.07f, 0.08f, 0.12f, 0.90f);
    private static readonly Color Edge = new Color(1f, 1f, 1f, 0.14f);
    private static readonly Color Dim = new Color(0.62f, 0.68f, 0.80f);
    private static readonly Color Cool = new Color(0.55f, 0.82f, 1f);
    private static readonly Color Amber = new Color(1f, 0.75f, 0.3f);
    private static readonly Color Danger = new Color(1f, 0.38f, 0.30f);
    private static readonly Color Safe = new Color(0.45f, 1f, 0.58f);
    private static readonly Color Gold = new Color(1f, 0.85f, 0.25f);
    private static readonly Color Purple = new Color(0.78f, 0.55f, 1f);

    private PlayerController player;
    private GridManager grid;
    private DisasterManager disasters;
    private float nextLookup;

    private readonly List<DisasterCountdown> countdowns = new List<DisasterCountdown>();
    private readonly Dictionary<string, int> lastLeft = new Dictionary<string, int>();
    private readonly Dictionary<string, float> pipFlash = new Dictionary<string, float>();

    private float startTime;
    private int lastTurn = -1;
    private float turnPopTime = -10f;
    private float struckTime = -10f;
    private bool lastSafe;
    private float safeChangeTime = -10f;
    private string lastObjective = "";
    private float objectiveTime = -10f;
    private bool[] lastVisited = new bool[0];
    private float[] visitedTime = new float[0];

    private GUIStyle labelStyle;
    private float sc = 1f;
    private float now;

    void OnEnable()
    {
        Active = true;
        startTime = Time.unscaledTime;
    }

    void OnDisable()
    {
        Active = false;
        RightBottom = 0f;
        if (disasters != null) disasters.DisasterStruck -= OnStruck;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate() { Ensure(); }

    // Makes sure there is one Game HUD. Safe to call any number of times (the Player calls it too,
    // so the HUD exists in builds even if the automatic start-up hook doesn't run).
    public static void Ensure()
    {
        if (FindObjectOfType<GameHud>() != null) return;
        if (FindObjectOfType<PlayerController>() == null || FindObjectOfType<GridManager>() == null) return;
        new GameObject("Game HUD").AddComponent<GameHud>();
    }

    void OnStruck(DisasterDefinition disaster, string summary)
    {
        struckTime = Time.unscaledTime;
    }

    // ---------- Reading the game ----------

    void Update()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (grid == null) grid = FindObjectOfType<GridManager>();

        if (disasters == null && Time.unscaledTime >= nextLookup)
        {
            nextLookup = Time.unscaledTime + 0.5f;
            disasters = FindObjectOfType<DisasterManager>();
            if (disasters != null) disasters.DisasterStruck += OnStruck;
        }
        if (player == null || grid == null) return;

        now = Time.unscaledTime;

        // Turn changed: pop the number.
        int turn = disasters != null ? disasters.Turn : 0;
        if (lastTurn >= 0 && turn != lastTurn && turn > lastTurn) turnPopTime = now;
        lastTurn = turn;

        // Sheltered state changed: slide the badge.
        bool safe = disasters != null && disasters.IsPlayerSafe();
        if (safe != lastSafe) { lastSafe = safe; safeChangeTime = now; }

        // Domes newly visited: flare their square.
        int total = grid.Goals.Count;
        if (lastVisited.Length != total)
        {
            lastVisited = new bool[total];
            visitedTime = new float[total];
            for (int i = 0; i < total; i++) { lastVisited[i] = player.HasVisited(grid.Goals[i]); visitedTime[i] = -10f; }
        }
        for (int i = 0; i < total; i++)
        {
            bool visited = player.HasVisited(grid.Goals[i]);
            if (visited && !lastVisited[i]) visitedTime[i] = now;
            lastVisited[i] = visited;
        }

        // Goal text changed: shine across it.
        string objective = Objective();
        if (objective != lastObjective)
        {
            if (lastObjective != "") objectiveTime = now;
            lastObjective = objective;
        }

        // Disaster countdown: flash the pip that just filled.
        if (disasters != null)
        {
            disasters.GetCountdowns(countdowns);
            foreach (DisasterCountdown c in countdowns)
            {
                if (lastLeft.TryGetValue(c.name, out int before) && c.turnsLeft < before) pipFlash[c.name] = now;
                lastLeft[c.name] = c.turnsLeft;
            }
        }
    }

    string Objective()
    {
        if (player.HasWon) return "Run complete!";
        if (player.CellarFound) return "Return to the ship";
        if (grid.HasCellar) return "Find the Cellar";
        return "Visit every dome";
    }

    Color ObjectiveColor()
    {
        if (player.HasWon) return Safe;
        if (player.CellarFound) return Gold;
        if (grid.HasCellar) return Purple;
        return Color.white;
    }

    // ---------- Drawing helpers ----------

    static float EaseOut(float t) { t = Mathf.Clamp01(t); return 1f - (1f - t) * (1f - t) * (1f - t); }

    // 0 -> 1 over `duration` seconds, starting `delay` seconds after the HUD appeared. 1 when animations are off.
    float Entrance(float delay)
    {
        if (!animations) return 1f;
        return EaseOut((now - startTime - delay) / 0.6f);
    }

    static Color A(Color c, float alpha) { return new Color(c.r, c.g, c.b, c.a * alpha); }

    static void Rounded(Rect r, Color c, float radius)
    {
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, Vector4.zero, new Vector4(radius, radius, radius, radius));
    }

    static void Outline(Rect r, Color c, float radius, float width)
    {
        GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, c, new Vector4(width, width, width, width), new Vector4(radius, radius, radius, radius));
    }

    void Text(Rect r, string text, float size, Color color, TextAnchor anchor)
    {
        if (labelStyle == null)
            labelStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };

        labelStyle.fontSize = Mathf.Max(8, Mathf.RoundToInt(size * sc));
        labelStyle.alignment = anchor;

        float o = Mathf.Max(1f, 1.5f * sc);
        labelStyle.normal.textColor = new Color(0f, 0f, 0f, 0.65f * color.a);
        GUI.Label(new Rect(r.x + o, r.y + o, r.width, r.height), text, labelStyle);
        labelStyle.normal.textColor = color;
        GUI.Label(r, text, labelStyle);
    }

    // A small four-point twinkle.
    void Sparkle(Vector2 c, float size, Color color, float alpha)
    {
        if (alpha <= 0.01f) return;
        float len = size * sc, thick = Mathf.Max(1.5f, size * 0.22f * sc);
        Color col = A(color, alpha);
        Rounded(new Rect(c.x - len, c.y - thick * 0.5f, len * 2f, thick), col, thick * 0.5f);
        Rounded(new Rect(c.x - thick * 0.5f, c.y - len, thick, len * 2f), col, thick * 0.5f);
    }

    float Twinkle(float seed)
    {
        if (!animations) return 0f;
        float v = Mathf.Sin(now * 1.6f + seed * 7.3f);
        return Mathf.Pow(Mathf.Max(0f, v), 8f);
    }

    // ---------- Drawing ----------

    void OnGUI()
    {
        if (player == null || grid == null) return;

        GUI.depth = -90; // above the cards, below the full-screen disaster banners
        sc = Mathf.Clamp(Screen.height / 1080f, 0.75f, 1.8f) * sizeMultiplier;
        now = Time.unscaledTime;

        float y = 14f * sc;
        y = DrawTurnCard(y);
        bool running = !player.HasWon && !player.GameOver;
        if (running)
        {
            y = DrawDisasters(y);
            DrawSheltered(y);
        }
        DrawDomeCard();

        GUI.color = Color.white;
    }

    float DrawTurnCard(float top)
    {
        float w = 200f * sc, h = 86f * sc;
        float e = Entrance(0f);
        Rect card = new Rect((Screen.width - w) * 0.5f, top - (1f - e) * (h + top), w, h);

        float pop = animations ? Mathf.Clamp01((now - turnPopTime) / 0.45f) : 1f;
        float k = 1f + 0.35f * Mathf.Sin(pop * Mathf.PI) * (1f - pop);

        // A ring of light spreads out from the card when the turn changes.
        if (animations && pop < 1f)
        {
            float grow = EaseOut(pop) * 18f * sc;
            Outline(new Rect(card.x - grow, card.y - grow, card.width + grow * 2f, card.height + grow * 2f), A(Cool, (1f - pop) * 0.7f), 16f * sc + grow, 2.5f * sc);
        }

        Rounded(card, Panel, 16f * sc);
        Outline(card, Edge, 16f * sc, 1.5f * sc);

        Text(new Rect(card.x, card.y + 8f * sc, card.width, 20f * sc), "TURN", 15f, Dim, TextAnchor.MiddleCenter);

        Matrix4x4 saved = GUI.matrix;
        GUIUtility.ScaleAroundPivot(new Vector2(k, k), new Vector2(card.center.x, card.y + 52f * sc));
        string turnText = (disasters != null ? disasters.Turn : 0).ToString();
        Text(new Rect(card.x, card.y + 24f * sc, card.width, 56f * sc), turnText, 46f, Color.white, TextAnchor.MiddleCenter);
        GUI.matrix = saved;

        Sparkle(new Vector2(card.x + 22f * sc, card.y + 22f * sc), 6f, Color.white, Twinkle(1f) * e);
        Sparkle(new Vector2(card.xMax - 22f * sc, card.yMax - 20f * sc), 5f, Cool, Twinkle(2.4f) * e);

        return card.yMax + 10f * sc;
    }

    float DrawDisasters(float top)
    {
        float y = top;
        for (int i = 0; i < countdowns.Count; i++)
        {
            DrawCountdownCard(countdowns[i], ref y, i);
        }
        return y;
    }

    void DrawCountdownCard(DisasterCountdown c, ref float y, int index)
    {
        float w = 440f * sc, h = 78f * sc;
        float e = Entrance(0.12f + index * 0.1f);

        bool imminent = c.turnsLeft <= 1;
        bool soon = c.turnsLeft == 2;
        Color tone = imminent ? Danger : soon ? Amber : Cool;

        float x = (Screen.width - w) * 0.5f;

        // Shake right after a disaster strikes.
        float sinceStruck = now - struckTime;
        if (animations && sinceStruck < 0.6f) x += Mathf.Sin(now * 70f) * 6f * sc * (1f - sinceStruck / 0.6f);

        Rect card = new Rect(x, y - (1f - e) * (h + y), w, h);

        float pulse = animations && imminent ? 0.5f + 0.5f * Mathf.Sin(now * 6f) : 0f;
        Rounded(card, Panel, 14f * sc);
        if (imminent) Rounded(card, A(Danger, 0.10f + 0.12f * pulse), 14f * sc);
        if (animations && sinceStruck < 0.5f) Rounded(card, A(Color.white, 0.35f * (1f - sinceStruck / 0.5f)), 14f * sc);
        Outline(card, imminent ? A(Danger, 0.6f + 0.4f * pulse) : A(tone, 0.45f), 14f * sc, (imminent ? 2.5f : 1.5f) * sc);

        // Warning badge on the left.
        float badge = 40f * sc;
        Rect b = new Rect(card.x + 14f * sc, card.y + 10f * sc, badge, badge);
        float throb = animations && (imminent || soon) ? 1f + 0.08f * Mathf.Sin(now * (imminent ? 9f : 5f)) : 1f;
        Rect bb = new Rect(b.center.x - badge * 0.5f * throb, b.center.y - badge * 0.5f * throb, badge * throb, badge * throb);
        Rounded(bb, A(tone, 0.25f), badge * 0.5f);
        Outline(bb, tone, badge * 0.5f, 2f * sc);
        Text(bb, "!", 26f, tone, TextAnchor.MiddleCenter);

        // Name and time left.
        string sub = imminent ? "STRIKES AFTER YOUR NEXT MOVE" : "in " + c.turnsLeft + " turns";
        Text(new Rect(card.x + 66f * sc, card.y + 6f * sc, card.width - 80f * sc, 28f * sc), c.name, 22f, Color.white, TextAnchor.MiddleLeft);
        Text(new Rect(card.x + 66f * sc, card.y + 32f * sc, card.width - 80f * sc, 22f * sc), sub, 16f, tone, TextAnchor.MiddleLeft);

        // Progress pips: they fill up as the strike gets closer.
        int pips = Mathf.Clamp(c.total, 1, 12);
        float gap = 4f * sc;
        float areaX = card.x + 66f * sc, areaW = card.width - 66f * sc - 16f * sc;
        float pipW = Mathf.Min(34f * sc, (areaW - gap * (pips - 1)) / pips);
        float pipH = 8f * sc, pipY = card.yMax - 16f * sc;
        int filled = Mathf.Clamp(Mathf.RoundToInt((float)(c.total - c.turnsLeft) / c.total * pips), 0, pips);

        float flashT = pipFlash.TryGetValue(c.name, out float ft) ? Mathf.Clamp01((now - ft) / 0.5f) : 1f;
        for (int p = 0; p < pips; p++)
        {
            Rect r = new Rect(areaX + p * (pipW + gap), pipY, pipW, pipH);
            bool on = p < filled;
            if (on && animations && p == filled - 1 && flashT < 1f)
            {
                float g = (1f - flashT) * 5f * sc;
                r = new Rect(r.x - g * 0.5f, r.y - g, r.width + g, r.height + g * 2f);
                Rounded(new Rect(r.x - g, r.y - g, r.width + g * 2f, r.height + g * 2f), A(Color.white, (1f - flashT) * 0.35f), pipH);
            }
            Rounded(r, on ? tone : new Color(1f, 1f, 1f, 0.12f), pipH * 0.5f);
        }

        Sparkle(new Vector2(card.xMax - 18f * sc, card.y + 16f * sc), 5f, tone, Twinkle(3.7f + index) * e);

        y = card.yMax + 10f * sc;
    }

    void DrawSheltered(float top)
    {
        if (!lastSafe && now - safeChangeTime > 0.4f) return;

        float w = 330f * sc, h = 40f * sc;
        float since = Mathf.Clamp01((now - safeChangeTime) / 0.35f);
        float shown = lastSafe ? (animations ? EaseOut(since) : 1f) : 1f - (animations ? since : 1f);
        if (shown <= 0.01f) return;

        Rect card = new Rect((Screen.width - w) * 0.5f, top - (1f - shown) * 18f * sc, w, h);
        float breathe = animations ? 0.5f + 0.5f * Mathf.Sin(now * 2.2f) : 0.5f;

        // A soft green glow that breathes.
        float glow = (4f + 5f * breathe) * sc;
        Outline(new Rect(card.x - glow, card.y - glow, card.width + glow * 2f, card.height + glow * 2f), A(Safe, (0.12f + 0.16f * breathe) * shown), h * 0.5f + glow, 2f * sc);

        Rounded(card, A(new Color(0.06f, 0.20f, 0.12f, 0.92f), shown), h * 0.5f);
        Outline(card, A(Safe, 0.8f * shown), h * 0.5f, 2f * sc);

        // A little shield drawn from shapes.
        Rect s = new Rect(card.x + 14f * sc, card.y + 9f * sc, 20f * sc, 22f * sc);
        Rounded(s, A(Safe, shown), 8f * sc);
        Rounded(new Rect(s.x + 5f * sc, s.y + 5f * sc, s.width - 10f * sc, s.height - 11f * sc), A(new Color(0.06f, 0.20f, 0.12f), shown), 4f * sc);

        Text(new Rect(card.x + 42f * sc, card.y, card.width - 52f * sc, card.height), "SHELTERED - safe from disasters", 16f, A(Safe, shown), TextAnchor.MiddleLeft);

        Sparkle(new Vector2(card.xMax - 20f * sc, card.y + 10f * sc), 5f, Safe, Twinkle(5.1f) * shown);
    }

    void DrawDomeCard()
    {
        int total = grid.Goals.Count;
        float w = 360f * sc;
        float x = Screen.width - w - 14f * sc;
        float e = Entrance(0.2f);
        float y = 58f * sc; // under the Restart button

        float box = 36f * sc, gap = 10f * sc;
        float h = 196f * sc;
        Rect card = new Rect(x + (1f - e) * (w + 20f * sc), y, w, h);
        RightBottom = card.yMax;

        Rounded(card, Panel, 16f * sc);
        Outline(card, Edge, 16f * sc, 1.5f * sc);

        // Count: the biggest thing on this card.
        Text(new Rect(card.x + 18f * sc, card.y + 10f * sc, 120f * sc, 20f * sc), "DOMES", 15f, Dim, TextAnchor.MiddleLeft);
        Text(new Rect(card.x + 18f * sc, card.y + 28f * sc, 200f * sc, 52f * sc), player.GoalsVisited + " / " + total, 44f, Color.white, TextAnchor.MiddleLeft);

        // One square per dome.
        float rowY = card.y + 90f * sc;
        for (int i = 0; i < total; i++)
        {
            Rect r = new Rect(card.x + 18f * sc + i * (box + gap), rowY, box, box);
            DrawDomeSquare(r, i);
        }

        // The current goal, on its own line, with a shine when it changes.
        Rect goal = new Rect(card.x + 12f * sc, card.y + 140f * sc, card.width - 24f * sc, 44f * sc);
        Rounded(goal, new Color(1f, 1f, 1f, 0.06f), 10f * sc);

        GUI.BeginGroup(goal);
        Text(new Rect(12f * sc, 3f * sc, 120f * sc, 16f * sc), "GOAL", 12f, Dim, TextAnchor.MiddleLeft);
        Text(new Rect(12f * sc, 16f * sc, goal.width - 20f * sc, 26f * sc), Objective(), 21f, ObjectiveColor(), TextAnchor.MiddleLeft);

        float shine = animations ? Mathf.Clamp01((now - objectiveTime) / 0.9f) : 1f;
        if (shine < 1f)
        {
            float bandW = 46f * sc;
            float bx = Mathf.Lerp(-bandW, goal.width, EaseOut(shine));
            Rounded(new Rect(bx, 0f, bandW, goal.height), A(Color.white, 0.22f * (1f - shine)), bandW * 0.5f);
        }
        GUI.EndGroup();

        Sparkle(new Vector2(card.xMax - 24f * sc, card.y + 24f * sc), 6f, Gold, Twinkle(6.2f) * e);
        Sparkle(new Vector2(card.xMax - 56f * sc, card.y + 50f * sc), 4f, Color.white, Twinkle(8.8f) * e);
    }

    void DrawDomeSquare(Rect r, int i)
    {
        bool visited = i < lastVisited.Length && lastVisited[i];
        float since = i < visitedTime.Length && animations ? now - visitedTime[i] : 10f;

        if (!visited)
        {
            Rounded(r, new Color(1f, 1f, 1f, 0.08f), 9f * sc);
            Outline(r, new Color(1f, 1f, 1f, 0.28f), 9f * sc, 2f * sc);
            Text(r, (i + 1).ToString(), 18f, new Color(1f, 1f, 1f, 0.35f), TextAnchor.MiddleCenter);
            return;
        }

        // Newly visited: the square pops, a ring flies out and little sparkles scatter.
        float k = 1f;
        if (since < 0.4f) k = 1f + 0.5f * Mathf.Sin(Mathf.Clamp01(since / 0.4f) * Mathf.PI) * (1f - Mathf.Clamp01(since / 0.4f)) + 0.15f * (1f - EaseOut(since / 0.4f));
        Rect rr = new Rect(r.center.x - r.width * 0.5f * k, r.center.y - r.height * 0.5f * k, r.width * k, r.height * k);

        if (since < 0.8f)
        {
            float t = since / 0.8f;
            float grow = EaseOut(t) * 22f * sc;
            Outline(new Rect(r.x - grow, r.y - grow, r.width + grow * 2f, r.height + grow * 2f), A(Safe, (1f - t) * 0.8f), 9f * sc + grow, 2.5f * sc);

            for (int s = 0; s < 8; s++)
            {
                float ang = s * Mathf.PI * 0.25f + 0.3f;
                float dist = EaseOut(t) * 34f * sc;
                Vector2 p = r.center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (box(r) * 0.5f + dist);
                Sparkle(p, 4f * (1f - t * 0.6f), s % 2 == 0 ? Safe : Gold, 1f - t);
            }
        }

        Rounded(rr, Safe, 9f * sc);
        Rounded(new Rect(rr.x + 3f * sc, rr.y + 3f * sc, rr.width - 6f * sc, rr.height * 0.42f), new Color(1f, 1f, 1f, 0.28f), 7f * sc); // highlight

        // A check mark drawn from two bars.
        Vector2 c = rr.center;
        Matrix4x4 saved = GUI.matrix;
        GUIUtility.RotateAroundPivot(45f, new Vector2(c.x - 3f * sc, c.y + 2f * sc));
        Rounded(new Rect(c.x - 8f * sc, c.y + 2f * sc, 6f * sc, 12f * sc), new Color(0.05f, 0.25f, 0.1f), 2f * sc);
        GUI.matrix = saved;
        GUIUtility.RotateAroundPivot(-45f, new Vector2(c.x + 3f * sc, c.y + 3f * sc));
        Rounded(new Rect(c.x + 1f * sc, c.y - 9f * sc, 6f * sc, 18f * sc), new Color(0.05f, 0.25f, 0.1f), 2f * sc);
        GUI.matrix = saved;
    }

    static float box(Rect r) { return r.width; }
}