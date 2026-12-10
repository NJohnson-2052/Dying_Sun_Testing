using System.Collections.Generic;
using UnityEngine;

public class PlacedTile
{
    public TileDefinition definition;
    public int rotationSteps;
    public Openings openings;
    public GameObject instance;
}

// Owns the grid data: size, cell <-> world conversion, what is placed where, and the goals (domes).
// The grid lies flat on the XZ plane. Put this on an empty GameObject at the grid's corner.
public class GridManager : MonoBehaviour
{
    [Header("Grid")]
    public int width = 8;
    public int height = 8;
    public float cellSize = 1f;

    [Tooltip("Lifts everything on the grid (tiles, blanks, goal, player) above the map surface. Raise it if tiles look sunk into, or level with, the ground.")]
    public float surfaceOffset = 0.05f;

    [Header("Rules")]
    [Tooltip("Where the player starts. Tiles must connect outward from here.")]
    public Vector2Int startCell = new Vector2Int(0, 0);

    [Tooltip("Off: a new tile needs at least one matching connection. On: every neighbouring tile that touches it must also match (stricter).")]
    public bool requireAllNeighborsMatch = false;

    [Header("Goals (domes)")]
    [Tooltip("Optional. Leave empty to get a simple gold disc until you have a real model. Used for every dome.")]
    public GameObject goalPrefab;

    [Tooltip("Optional: the tile model that sits UNDER every dome (the second blank tile from your tile FBX). Leave empty to keep the normal Blank Prefab under the dome.")]
    public GameObject domeBasePrefab;

    [Tooltip("On: every dome except the first stays hidden (just a blank tile) until the player gets close.")]
    public bool hideFarDomes = true;

    [Tooltip("How close the player has to be (in tiles, counting steps) before a hidden dome appears.")]
    [Min(1)] public int domeRevealDistance = 2;

    [Tooltip("How many domes the player has to reach to win.")]
    [Min(1)] public int goalCount = 3;

    [Tooltip("Every dome is at least this many steps (Manhattan distance) from the start.")]
    public int minGoalDistance = 4;

    [Tooltip("Off: you can build out of a dome (on all 4 sides, like the start tile) once you have visited it. On: you can build out of any dome, even one you haven't reached yet.")]
    public bool buildFromUnvisitedDomes = false;

    [Tooltip("Dome 1 is always close to the start so the player gets an early goal: between these two distances (in steps) from the start.")]
    public int firstGoalMinDistance = 2;
    public int firstGoalMaxDistance = 4;

    [Tooltip("Every dome is at least this many steps from every OTHER dome. Bigger = the domes are more spread out, so the player has to explore more of the board. Try 6 for 8x8 and 9 or more for 16x16. If the board is too small for it, it is relaxed automatically.")]
    public int minGoalSpacing = 6;

    [Header("Cellar (the final stop)")]
    [Tooltip("Optional model for the Cellar. Leave empty to get a purple disc until you have one.")]
    public GameObject cellarPrefab;

    [Tooltip("When the last dome is visited, the Cellar appears at least this many steps from the start (the ship).")]
    public int cellarMinDistanceFromStart = 6;

    [Tooltip("...and at least this many steps from where the player is standing at that moment.")]
    public int cellarMinDistanceFromPlayer = 3;

    [Header("Visuals")]
    [Tooltip("Shown on every empty cell until a tile is placed there (your Tile_Blank prefab).")]
    public GameObject blankPrefab;

    [Tooltip("At start, measure the Blank Prefab: use its footprint as the Cell Size, and line every tile up with the cell (center and ground level), even if its pivot isn't centered.")]
    public bool autoFitToBlank = true;

    [Header("Drop animation")]
    [Tooltip("How far above its cell a tile starts when placed. 0 turns the animation off.")]
    public float dropHeight = 3f;

    [Tooltip("How long the drop and bounce takes, in seconds.")]
    public float dropDuration = 0.45f;

    [Tooltip("How hard the camera thumps when a tile lands. 0 turns it off. Try 0.3 if the map is far from the camera.")]
    public float landingThump = 0.15f;

    [Header("Debug")]
    public bool drawGizmos = true;

    // Where the domes are. Filled in when the game starts and again on every Restart.
    public IReadOnlyList<Vector2Int> Goals => goals;
    private readonly List<Vector2Int> goals = new List<Vector2Int>();

    // The Cellar: the final stop. It only exists after every dome has been visited.
    public bool HasCellar { get; private set; }
    public Vector2Int CellarCell { get; private set; }

    public bool IsDome(Vector2Int c) => goals.Contains(c);
    public bool IsCellar(Vector2Int c) => HasCellar && c == CellarCell;

    // True for any destination cell: a dome or the Cellar. They behave alike (crossroads you can walk into).
    public bool IsGoal(Vector2Int c) => IsDome(c) || IsCellar(c);

    // Domes the player has stepped on. A visited dome works like the start tile: you can build out of it on all 4 sides.
    private readonly HashSet<Vector2Int> visitedGoalCells = new HashSet<Vector2Int>();
    public void MarkGoalVisited(Vector2Int c) { if (IsGoal(c)) visitedGoalCells.Add(c); }

    // Hidden-dome support: each dome's marker, and which domes the player has already discovered.
    private readonly Dictionary<Vector2Int, GameObject> domeMarkers = new Dictionary<Vector2Int, GameObject>();
    private readonly HashSet<Vector2Int> revealedGoals = new HashSet<Vector2Int>();
    private PlayerController revealPlayer;

    // The hint from the Scout crafting option: an area on the map that contains a hidden dome.
    private bool scoutActive;
    private Vector2Int scoutDome, scoutCenter;
    private int scoutRadius;

    public void SetScoutHint(Vector2Int dome, Vector2Int center, int radius)
    {
        scoutActive = true;
        scoutDome = dome;
        scoutCenter = center;
        scoutRadius = radius;
    }

    // The area to mark on screen (false once the dome has been found or there is no hint).
    public bool TryGetScoutArea(out Vector2Int center, out int radius)
    {
        center = scoutCenter;
        radius = scoutRadius;
        if (scoutActive && IsRevealed(scoutDome)) scoutActive = false; // found it, the hint is done
        return scoutActive;
    }

    // True if the player can see this dome (the cellar and the start are always visible).
    public bool IsRevealed(Vector2Int c) => !IsDome(c) || !hideFarDomes || revealedGoals.Contains(c);

    // Shows any hidden dome that is within reach of the given cell.
    public void RevealNear(Vector2Int playerCell)
    {
        foreach (Vector2Int g in goals)
        {
            if (revealedGoals.Contains(g)) continue;
            if (Manhattan(g, playerCell) <= domeRevealDistance) RevealDome(g);
        }
    }

    // Testing helper: shows every hidden dome at once.
    public void RevealAllDomes()
    {
        foreach (Vector2Int g in goals)
            if (!revealedGoals.Contains(g)) RevealDome(g);
    }

    void RevealDome(Vector2Int g)
    {
        revealedGoals.Add(g);
        GameSfx.Play(GameSfx.Sound.DomeFound);
        if (domeMarkers.TryGetValue(g, out GameObject marker) && marker != null)
        {
            marker.SetActive(true);
            StartCoroutine(PopIn(marker));
        }
        SetDomeCellVisuals(g, true);
    }

    // What sits under a dome. With a Dome Base Prefab: that tile replaces the blank once the dome is visible.
    // Without one: the normal blank tile simply stays under the dome.
    void SetDomeCellVisuals(Vector2Int g, bool revealed)
    {
        if (domeBasePrefab == null)
        {
            SetBlankActive(g, true);
            return;
        }

        SetBlankActive(g, !revealed);
        if (revealed && !domeBases.ContainsKey(g))
        {
            GameObject baseTile = Instantiate(domeBasePrefab, PositionFor(domeBasePrefab, g, 0), Quaternion.identity, transform);
            domeBases[g] = baseTile;
            goalMarkers.Add(baseTile); // cleaned up with the other markers on restart
        }
    }

    // A quick grow-in so a dome doesn't just blink into existence.
    System.Collections.IEnumerator PopIn(GameObject marker)
    {
        Vector3 full = marker.transform.localScale;
        for (float t = 0f; t < 0.35f; t += Time.deltaTime)
        {
            if (marker == null) yield break;
            float k = t / 0.35f;
            marker.transform.localScale = full * (1f - (1f - k) * (1f - k));
            yield return null;
        }
        if (marker != null) marker.transform.localScale = full;
    }

    void Update()
    {
        if (!hideFarDomes) return;
        if (revealPlayer == null) revealPlayer = FindObjectOfType<PlayerController>();
        if (revealPlayer != null) RevealNear(revealPlayer.CurrentCell);
    }

    private PlacedTile[,] cells;
    private readonly Dictionary<TileDefinition, int> placedCounts = new Dictionary<TileDefinition, int>();
    private readonly List<GameObject> goalMarkers = new List<GameObject>();
    private readonly Dictionary<Vector2Int, GameObject> domeBases = new Dictionary<Vector2Int, GameObject>();
    private GameObject[,] blanks;

    // Each prefab is measured once: from its pivot to the center of its BASE (x, z) and to its bottom (y).
    // Every tile model can have a different pivot, so each one gets its own offset.
    private readonly Dictionary<GameObject, Vector3> pivotOffsets = new Dictionary<GameObject, Vector3>();

    void Awake()
    {
        MeasureBlank();
        cells = new PlacedTile[width, height];
        SpawnBlanks();
        PlaceGoals();
    }

    // ---------- Fitting tiles to the grid ----------

    // Measures a prefab's BASE: its lowest-lying parts (the tile slab), ignoring trees and props on top.
    bool MeasureBase(GameObject prefab, out Bounds baseBounds, out Vector3 pivotWorld)
    {
        baseBounds = new Bounds();
        GameObject probe = Instantiate(prefab, transform.position, Quaternion.identity);
        pivotWorld = probe.transform.position;

        Renderer[] renderers = probe.GetComponentsInChildren<Renderer>();
        bool found = renderers.Length > 0;

        if (found)
        {
            float lowest = float.MaxValue;
            foreach (Renderer r in renderers) lowest = Mathf.Min(lowest, r.bounds.min.y);

            bool first = true;
            foreach (Renderer r in renderers)
            {
                if (r.bounds.min.y > lowest + 0.05f) continue; // skip things standing on top of the slab
                if (first) { baseBounds = r.bounds; first = false; }
                else baseBounds.Encapsulate(r.bounds);
            }
        }

        probe.SetActive(false);
        Destroy(probe);
        return found;
    }

    // The blank tile decides the Cell Size.
    void MeasureBlank()
    {
        if (!autoFitToBlank || blankPrefab == null) return;
        if (!MeasureBase(blankPrefab, out Bounds b, out Vector3 pivot)) return;

        float size = Mathf.Max(b.size.x, b.size.z);
        if (Mathf.Abs(b.size.x - b.size.z) > 0.05f * size)
            Debug.LogWarning("Grid: the blank tile isn't square (" + b.size.x.ToString("F2") + " x " + b.size.z.ToString("F2") + "). Using the larger side.");

        if (size > 0.01f) cellSize = size;
        Debug.Log("Grid: fitted to the blank tile. Cell Size = " + cellSize.ToString("F3"));
    }

    Vector3 GetPivotOffset(GameObject prefab)
    {
        if (!autoFitToBlank || prefab == null) return Vector3.zero;
        if (pivotOffsets.TryGetValue(prefab, out Vector3 cached)) return cached;

        Vector3 offset = Vector3.zero;
        if (MeasureBase(prefab, out Bounds b, out Vector3 pivot))
        {
            offset = new Vector3(b.center.x - pivot.x, b.min.y - pivot.y, b.center.z - pivot.z);
            Debug.Log("Grid: " + prefab.name + " base " + b.size.x.ToString("F2") + " x " + b.size.z.ToString("F2") +
                      ", pivot offset " + offset.ToString("F3"));
        }

        pivotOffsets[prefab] = offset;
        return offset;
    }

    // Where to put this prefab's pivot so its base is centered on the cell and sits on the ground.
    // visualRotationSteps is how many 90-degree turns the model itself gets.
    public Vector3 PositionFor(GameObject prefab, Vector2Int c, int visualRotationSteps)
    {
        Vector3 offset = GetPivotOffset(prefab);
        Vector3 flat = new Vector3(offset.x, 0f, offset.z);
        Vector3 rotated = Quaternion.Euler(0f, 90f * visualRotationSteps, 0f) * flat;
        return CellToWorld(c) - rotated - new Vector3(0f, offset.y, 0f);
    }

    // ---------- Blank tiles (visual filler for empty cells) ----------

    void SpawnBlanks()
    {
        blanks = new GameObject[width, height];
        if (blankPrefab == null) return;

        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
            blanks[x, y] = Instantiate(blankPrefab, PositionFor(blankPrefab, new Vector2Int(x, y), 0), Quaternion.identity, transform);
    }

    void SetBlankActive(Vector2Int c, bool active)
    {
        if (blanks == null || !IsInBounds(c) || blanks[c.x, c.y] == null) return;
        blanks[c.x, c.y].SetActive(active);
    }

    void RestoreAllBlanks()
    {
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
            SetBlankActive(new Vector2Int(x, y), true);
    }

    // ---------- Coordinate helpers ----------

    public bool IsInBounds(Vector2Int c) => c.x >= 0 && c.y >= 0 && c.x < width && c.y < height;

    public bool IsOccupied(Vector2Int c) => IsInBounds(c) && cells[c.x, c.y] != null;

    public PlacedTile GetTile(Vector2Int c) => IsInBounds(c) ? cells[c.x, c.y] : null;

    // Center of a cell in world space.
    public Vector3 CellToWorld(Vector2Int c)
    {
        return transform.position + new Vector3((c.x + 0.5f) * cellSize, surfaceOffset, (c.y + 0.5f) * cellSize);
    }

    public Vector2Int WorldToCell(Vector3 world)
    {
        Vector3 local = world - transform.position;
        return new Vector2Int(Mathf.FloorToInt(local.x / cellSize), Mathf.FloorToInt(local.z / cellSize));
    }

    // ---------- Goals (domes) ----------

    // Picks the dome cells. Each dome has to be far enough from the start AND from every other dome,
    // so the player has to explore the whole board instead of finding all of them close together.
    void PlaceGoals()
    {
        goals.Clear();

        int wanted = Mathf.Max(1, goalCount);
        bool done = false;
        int usedSpacing = -1;

        // Try the spacing you asked for first. If the board is too small for it, relax it one step at a time.
        for (int spacing = Mathf.Max(0, minGoalSpacing); spacing >= 0 && !done; spacing--)
        {
            for (int attempt = 0; attempt < 40 && !done; attempt++)
                done = TryPickGoals(minGoalDistance, spacing, wanted, true);
            if (done) usedSpacing = spacing;
        }

        if (!done)
        {
            TryPickGoals(0, 0, wanted, false); // last resort: any free cells at all
        }
        else if (usedSpacing < minGoalSpacing)
        {
            Debug.LogWarning("Grid: the board is too small for Min Goal Spacing " + minGoalSpacing +
                             ", so the domes are only " + usedSpacing + " steps apart. Lower Goal Count or Min Goal Spacing, or enlarge the board.");
        }

        domeMarkers.Clear();
        domeBases.Clear();
        revealedGoals.Clear();
        for (int i = 0; i < goals.Count; i++)
        {
            Vector2Int g = goals[i];
            SpawnGoalMarker(g);
            domeMarkers[g] = goalMarkers[goalMarkers.Count - 1];

            // The first dome is always visible. The others stay hidden (a plain blank tile) until the player is near.
            if (hideFarDomes && i > 0)
            {
                domeMarkers[g].SetActive(false);
                SetDomeCellVisuals(g, false);
            }
            else
            {
                revealedGoals.Add(g);
                SetDomeCellVisuals(g, true);
            }
        }
    }

    // One attempt at picking all the domes at random. Returns false if it got stuck.
    bool TryPickGoals(int minFromStart, int minBetween, int wanted, bool firstNearStart)
    {
        goals.Clear();

        var candidates = new List<Vector2Int>();
        var nearStart = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            var c = new Vector2Int(x, y);
            if (c == startCell) continue;

            int fromStart = Manhattan(c, startCell);
            if (fromStart >= minFromStart) candidates.Add(c);
            if (fromStart >= firstGoalMinDistance && fromStart <= firstGoalMaxDistance) nearStart.Add(c);
        }

        // Dome 1 goes close to the start, so the first goal is always within easy reach.
        if (firstNearStart)
        {
            if (nearStart.Count == 0) return false;
            goals.Add(nearStart[Random.Range(0, nearStart.Count)]);
        }

        while (goals.Count < wanted)
        {
            // Cells that are far enough from every dome picked so far.
            List<Vector2Int> valid = candidates.FindAll(c => goals.TrueForAll(g => c != g && Manhattan(c, g) >= minBetween));
            if (valid.Count == 0) break;
            goals.Add(valid[Random.Range(0, valid.Count)]);
        }

        return goals.Count == wanted;
    }

    static int Manhattan(Vector2Int a, Vector2Int b) => Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    void SpawnGoalMarker(Vector2Int cell) => SpawnMarker(cell, goalPrefab, new Color(1f, 0.85f, 0.1f), "GoalMarker");

    void SpawnMarker(Vector2Int cell, GameObject prefab, Color placeholderColor, string markerName)
    {
        if (prefab != null)
        {
            goalMarkers.Add(Instantiate(prefab, PositionFor(prefab, cell, 0), Quaternion.identity, transform));
            return;
        }

        // Placeholder: a flat colored disc.
        GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        marker.name = markerName;
        marker.transform.SetParent(transform);
        marker.transform.position = CellToWorld(cell) + Vector3.up * 0.03f;
        marker.transform.localScale = new Vector3(cellSize * 0.8f, 0.03f, cellSize * 0.8f);
        Destroy(marker.GetComponent<Collider>()); // never block mouse raycasts
        marker.GetComponent<Renderer>().material.color = placeholderColor;
        goalMarkers.Add(marker);
    }

    // Called when the last dome has been visited: the Cellar appears on a random free cell.
    // It keeps its distance from the start and from the player so it takes a real trip to reach.
    public bool SpawnCellar(Vector2Int playerCell)
    {
        if (HasCellar) return false;

        // Try the distances you asked for first, then relax them if the board has no room.
        int[,] tiers = { { cellarMinDistanceFromStart, cellarMinDistanceFromPlayer },
                         { cellarMinDistanceFromStart, 0 },
                         { 0, 0 } };

        var pool = new List<Vector2Int>();
        for (int t = 0; t < 3 && pool.Count == 0; t++)
        {
            for (int x = 0; x < width; x++)
            for (int y = 0; y < height; y++)
            {
                var c = new Vector2Int(x, y);
                if (c == startCell || c == playerCell || IsDome(c) || IsOccupied(c)) continue;
                if (Manhattan(c, startCell) < tiers[t, 0] || Manhattan(c, playerCell) < tiers[t, 1]) continue;
                pool.Add(c);
            }
        }

        if (pool.Count == 0)
        {
            Debug.LogWarning("Grid: there is no free cell left for the Cellar.");
            return false;
        }

        CellarCell = pool[Random.Range(0, pool.Count)];
        HasCellar = true;
        SetBlankActive(CellarCell, false); // the Cellar replaces the blank underneath
        SpawnMarker(CellarCell, cellarPrefab, new Color(0.6f, 0.3f, 0.9f), "CellarMarker");
        return true;
    }

    // Clears all tiles and picks new domes. Used by the Restart button.
    public void ResetBoard()
    {
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            if (cells[x, y] == null) continue;
            Destroy(cells[x, y].instance);
            cells[x, y] = null;
        }
        placedCounts.Clear();
        RestoreAllBlanks();

        foreach (GameObject marker in goalMarkers) if (marker != null) Destroy(marker);
        goalMarkers.Clear();
        visitedGoalCells.Clear();
        scoutActive = false;
        HasCellar = false;
        PlaceGoals();
    }

    // ---------- Placement rules ----------

    public int PlacedCount(TileDefinition def) => placedCounts.TryGetValue(def, out int n) ? n : 0;

    // The four sides and the neighbouring cell each one leads to.
    private static readonly (Openings side, Vector2Int offset)[] Directions =
    {
        (Openings.North, new Vector2Int(0, 1)),
        (Openings.East,  new Vector2Int(1, 0)),
        (Openings.South, new Vector2Int(0, -1)),
        (Openings.West,  new Vector2Int(-1, 0)),
    };

    // Openings of whatever is in a cell. The empty start and dome cells act as crossroads
    // so the player can leave the start and step into a dome.
    public Openings GetOpenings(Vector2Int c)
    {
        PlacedTile tile = GetTile(c);
        if (tile != null) return tile.openings;
        return (c == startCell || IsGoal(c))
            ? Openings.North | Openings.East | Openings.South | Openings.West
            : Openings.None;
    }

    public bool CanPlace(Vector2Int c, TileDefinition def, int rotationSteps)
    {
        if (def == null || !IsInBounds(c) || IsOccupied(c)) return false;
        if (c == startCell || IsGoal(c)) return false; // the start, the domes and the Cellar stay free
        if (def.maxCount > 0 && PlacedCount(def) >= def.maxCount) return false;

        Openings newOpenings = PathUtil.Rotate(PathUtil.BaseOpenings(def.pathType), rotationSteps);
        int connections = 0;

        foreach (var (side, offset) in Directions)
        {
            Vector2Int neighbour = c + offset;
            if (!IsInBounds(neighbour)) continue;

            // A dome you haven't reached yet is only a destination. Building from it would start a path
            // out of thin air. Once visited, it works like the start tile: a crossroads with 4 open sides.
            if (IsGoal(neighbour) && !buildFromUnvisitedDomes && !visitedGoalCells.Contains(neighbour)) continue;

            Openings neighbourOpenings = GetOpenings(neighbour);
            if (neighbourOpenings == Openings.None) continue; // empty cell, nothing to match

            bool newOpensToward = (newOpenings & side) != 0;
            bool neighbourOpensBack = (neighbourOpenings & PathUtil.Rotate(side, 2)) != 0; // opposite side

            if (newOpensToward && neighbourOpensBack) connections++;
            else if (requireAllNeighborsMatch && newOpensToward != neighbourOpensBack) return false;
        }

        return connections > 0;
    }

    // Is there ANY cell and rotation where this tile could legally go right now?
    public bool HasAnyPlacement(TileDefinition def)
    {
        if (cells == null || def == null) return false;

        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        for (int r = 0; r < 4; r++)
            if (CanPlace(new Vector2Int(x, y), def, r)) return true;

        return false;
    }

    public bool TryPlace(Vector2Int c, TileDefinition def, int rotationSteps)
    {
        rotationSteps = ((rotationSteps % 4) + 4) % 4;
        if (def == null || def.prefab == null) return false; // a tile with no model can't be placed
        if (!CanPlace(c, def, rotationSteps)) return false;

        var instance = Instantiate(def.prefab, PositionFor(def.prefab, c, rotationSteps + def.modelRotationOffset),
            Quaternion.Euler(0f, 90f * (rotationSteps + def.modelRotationOffset), 0f), transform);

        cells[c.x, c.y] = new PlacedTile
        {
            definition = def,
            rotationSteps = rotationSteps,
            openings = PathUtil.Rotate(PathUtil.BaseOpenings(def.pathType), rotationSteps),
            instance = instance
        };
        ResourceColors.Get().Apply(instance, def.resource); // Bio green, Scrap orange, Rations red (editable)
        placedCounts[def] = PlacedCount(def) + 1;
        // Drop the tile in from above. The blank underneath hides at the first impact.
        if (dropHeight > 0f)
            instance.AddComponent<TileDropAnimation>().Begin(dropHeight, dropDuration, () =>
            {
                SetBlankActive(c, false);
                GameSfx.Play(GameSfx.Sound.TileLand);
                if (landingThump > 0f) CameraThump.Thump(landingThump);
            });
        else
        {
            SetBlankActive(c, false);
            GameSfx.Play(GameSfx.Sound.TileLand);
        }
        return true;
    }

    // ---------- Tile damage (used by the Meteor disaster) ----------

    // Every cell that has a placed tile.
    public List<Vector2Int> PlacedCells()
    {
        var list = new List<Vector2Int>();
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
            if (cells[x, y] != null) list.Add(new Vector2Int(x, y));
        return list;
    }

    // Takes the tile out of the game rules right now, but hands back its model so it can be animated and destroyed.
    public GameObject DetachTile(Vector2Int c)
    {
        if (!IsOccupied(c)) return null;
        PlacedTile tile = cells[c.x, c.y];
        placedCounts[tile.definition] = PlacedCount(tile.definition) - 1;
        cells[c.x, c.y] = null;
        return tile.instance;
    }

    public void ShowBlank(Vector2Int c)
    {
        if (!IsOccupied(c)) SetBlankActive(c, true);
    }

    // Turns a placed tile by this many quarter-turns: the rules change at once (its openings move),
    // and the pose the model should end up in is handed back so it can be animated.
    public GameObject RotateTile(Vector2Int c, int quarterTurns, out Vector3 newPosition, out Quaternion newRotation)
    {
        newPosition = Vector3.zero;
        newRotation = Quaternion.identity;
        if (!IsOccupied(c)) return null;

        PlacedTile tile = cells[c.x, c.y];
        tile.rotationSteps = ((tile.rotationSteps + quarterTurns) % 4 + 4) % 4;
        tile.openings = PathUtil.Rotate(PathUtil.BaseOpenings(tile.definition.pathType), tile.rotationSteps);

        int visualSteps = tile.rotationSteps + tile.definition.modelRotationOffset;
        newPosition = PositionFor(tile.definition.prefab, c, visualSteps);
        newRotation = Quaternion.Euler(0f, 90f * visualSteps, 0f);
        return tile.instance;
    }

    public bool Remove(Vector2Int c)
    {
        if (!IsOccupied(c)) return false;
        var tile = cells[c.x, c.y];
        Destroy(tile.instance);
        placedCounts[tile.definition] = PlacedCount(tile.definition) - 1;
        cells[c.x, c.y] = null;
        SetBlankActive(c, true); // show the blank again
        return true;
    }

    // Re-applies each placed tile's model rotation and position. Used after calibrating a Model Rotation Offset,
    // so tiles that are already on the board update too.
    public void RefreshPlacedTiles()
    {
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            PlacedTile t = cells[x, y];
            if (t == null || t.instance == null) continue;

            int visualSteps = t.rotationSteps + t.definition.modelRotationOffset;
            t.instance.transform.rotation = Quaternion.Euler(0f, 90f * visualSteps, 0f);
            t.instance.transform.position = PositionFor(t.definition.prefab, new Vector2Int(x, y), visualSteps);
        }
    }

    // ---------- Gizmos (Scene view) ----------

    void OnDrawGizmos()
    {
        if (!drawGizmos) return;

        Gizmos.color = new Color(1f, 1f, 1f, 0.35f);
        for (int x = 0; x <= width; x++)
            Gizmos.DrawLine(transform.position + new Vector3(x * cellSize, 0, 0),
                            transform.position + new Vector3(x * cellSize, 0, height * cellSize));
        for (int z = 0; z <= height; z++)
            Gizmos.DrawLine(transform.position + new Vector3(0, 0, z * cellSize),
                            transform.position + new Vector3(width * cellSize, 0, z * cellSize));

        // Green marker on the start cell.
        Gizmos.color = new Color(0.2f, 1f, 0.3f, 0.5f);
        Gizmos.DrawCube(CellToWorld(startCell) + Vector3.up * 0.02f,
                        new Vector3(cellSize * 0.9f, 0.02f, cellSize * 0.9f));

        if (cells == null) return;

        // Gold marker on each dome cell (only once the game is running).
        Gizmos.color = new Color(1f, 0.85f, 0.1f, 0.6f);
        foreach (Vector2Int g in goals)
            Gizmos.DrawCube(CellToWorld(g) + Vector3.up * 0.02f,
                            new Vector3(cellSize * 0.9f, 0.02f, cellSize * 0.9f));

        // Purple marker on the Cellar, once it has appeared.
        if (HasCellar)
        {
            Gizmos.color = new Color(0.6f, 0.3f, 0.9f, 0.6f);
            Gizmos.DrawCube(CellToWorld(CellarCell) + Vector3.up * 0.02f,
                            new Vector3(cellSize * 0.9f, 0.02f, cellSize * 0.9f));
        }

        // Draw a line out of each open side so you can see rotation working on the generic prefab.
        Gizmos.color = Color.yellow;
        for (int x = 0; x < width; x++)
        for (int y = 0; y < height; y++)
        {
            var t = cells[x, y];
            if (t == null) continue;
            Vector3 center = CellToWorld(new Vector2Int(x, y)) + Vector3.up * 0.05f;
            float half = cellSize * 0.5f;
            if ((t.openings & Openings.North) != 0) Gizmos.DrawLine(center, center + Vector3.forward * half);
            if ((t.openings & Openings.East)  != 0) Gizmos.DrawLine(center, center + Vector3.right * half);
            if ((t.openings & Openings.South) != 0) Gizmos.DrawLine(center, center + Vector3.back * half);
            if ((t.openings & Openings.West)  != 0) Gizmos.DrawLine(center, center + Vector3.left * half);
        }
    }
}