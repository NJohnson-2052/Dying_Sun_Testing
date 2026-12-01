using UnityEngine;

// Spend materials to get a hint about the nearest dome you haven't found yet.
// The game marks an AREA on the map and the dome is somewhere inside it, but not necessarily in the middle.
// The marked area disappears once you find the dome.
[CreateAssetMenu(menuName = "Path Game/Crafting/Scout", fileName = "NewScout")]
public class ScoutRecipe : CraftingRecipe
{
    [Tooltip("How big the marked area is. 1 = a 3x3 area, 2 = 5x5, 3 = 7x7. Bigger means a vaguer hint.")]
    [Min(0)] public int areaRadius = 2;

    protected override string AutoDescription =>
        "Mark an area where the nearest hidden dome is.";

    // The closest dome the player hasn't found yet (measured in steps), or false if there isn't one.
    static bool FindNearestHidden(CraftContext context, out Vector2Int dome)
    {
        dome = default;
        bool found = false;
        int best = int.MaxValue;
        Vector2Int from = context.player.CurrentCell;

        foreach (Vector2Int g in context.grid.Goals)
        {
            if (context.grid.IsRevealed(g) || context.player.HasVisited(g)) continue;

            int d = Mathf.Abs(g.x - from.x) + Mathf.Abs(g.y - from.y);
            if (d < best) { best = d; dome = g; found = true; }
        }
        return found;
    }

    public override string BlockedReason(CraftContext context)
    {
        return FindNearestHidden(context, out _) ? null : "No hidden dome left to find";
    }

    public override string Apply(CraftContext context, Vector2Int cell)
    {
        if (!FindNearestHidden(context, out Vector2Int dome)) return "Nothing to find";

        int r = Mathf.Max(0, areaRadius);

        // Shift the area at random so the dome is inside it but not always in the middle.
        Vector2Int center = dome;
        if (r > 0)
        {
            for (int tries = 0; tries < 12; tries++)
            {
                var offset = new Vector2Int(Random.Range(-r, r + 1), Random.Range(-r, r + 1));
                if (offset != Vector2Int.zero) { center = dome + offset; break; }
            }
        }
        // Keep the middle on the board. (This only ever moves it closer to the dome, so the dome stays inside.)
        center.x = Mathf.Clamp(center.x, 0, context.grid.width - 1);
        center.y = Mathf.Clamp(center.y, 0, context.grid.height - 1);

        context.grid.SetScoutHint(dome, center, r);

        // How far away the area is, so the hint is also a number.
        Vector2Int from = context.player.CurrentCell;
        int near = int.MaxValue, far = 0;
        for (int x = center.x - r; x <= center.x + r; x++)
        for (int y = center.y - r; y <= center.y + r; y++)
        {
            if (!context.grid.IsInBounds(new Vector2Int(x, y))) continue;
            int d = Mathf.Abs(x - from.x) + Mathf.Abs(y - from.y);
            near = Mathf.Min(near, d);
            far = Mathf.Max(far, d);
        }

        return near == far
            ? "Dome marked, " + near + " tiles away"
            : "Dome is in the marked area, about " + near + " to " + far + " tiles away";
    }
}