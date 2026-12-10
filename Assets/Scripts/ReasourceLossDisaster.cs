using System.Collections.Generic;
using UnityEngine;

// A disaster that takes resources away from the player. The Blizzard is one of these.
// Make more with right-click > Create > Path Game > Disaster > Resource Loss, for example:
//   a Sandstorm that only takes Scrap every 6 turns, or a Famine that takes 3 Rations every 10 turns.
[CreateAssetMenu(menuName = "Path Game/Disaster/Resource Loss", fileName = "NewDisaster")]
public class ResourceLossDisaster : DisasterDefinition
{
    [Tooltip("Which resources it takes from. Leave empty for all of them.")]
    public ResourceType[] affects = new ResourceType[0];

    [Tooltip("On: it hits only ONE resource, chosen at random from the ones you actually have. Off: it hits every resource listed.")]
    public bool onlyOneRandomType = false;

    [Tooltip("Each resource it hits loses a random amount between these two numbers (never more than you have).")]
    [Min(0)] public int minLoss = 1;
    [Min(0)] public int maxLoss = 2;

    [Header("Gets worse over time")]
    [Tooltip("Every turn that passes, the Min Loss grows by this much (it can be a fraction). 0.04 means +1 after 25 turns.")]
    [Min(0f)] public float minGrowthPerTurn = 0.04f;

    [Tooltip("Every turn that passes, the Max Loss grows by this much. 0.1 means +1 every 10 turns. Set both growth numbers to 0 for a disaster that never changes.")]
    [Min(0f)] public float maxGrowthPerTurn = 0.1f;

    [Tooltip("The most any one resource can lose in a single strike, however bad it gets. 0 = no cap.")]
    [Min(0)] public int lossCap = 6;

    [Header("Damages the map (the Meteor)")]
    [Tooltip("Placed tiles destroyed by one strike: a random number between Min and Max. 0 and 0 = none.")]
    [Min(0)] public int tilesDestroyedMin = 0;
    [Min(0)] public int tilesDestroyedMax = 0;

    [Tooltip("Placed tiles turned a random way by one strike (this can break paths). 0 and 0 = none.")]
    [Min(0)] public int tilesTurnedMin = 0;
    [Min(0)] public int tilesTurnedMax = 0;

    [Tooltip("On: the map is still hit while the player is sheltered in a dome (only the player is protected). Off: a sheltered player is fully safe, map and all.")]
    public bool damageMapWhenSheltered = true;

    [Tooltip("Seconds between one meteor landing and the next.")]
    [Min(0f)] public float secondsBetweenImpacts = 0.3f;

    // Picks random placed tiles (never the one the player stands on), then sends a meteor at each.
    // Some are destroyed, some are turned. Returns a short sentence, or null if this disaster doesn't hurt tiles.
    string DamageTiles(DisasterContext context)
    {
        int destroy = Mathf.Max(0, UnityEngine.Random.Range(tilesDestroyedMin, Mathf.Max(tilesDestroyedMin, tilesDestroyedMax) + 1));
        int turn = Mathf.Max(0, UnityEngine.Random.Range(tilesTurnedMin, Mathf.Max(tilesTurnedMin, tilesTurnedMax) + 1));
        if (destroy + turn == 0 || context.grid == null) return null;

        GridManager grid = context.grid;
        List<Vector2Int> cells = grid.PlacedCells();
        cells.Remove(context.player.CurrentCell);

        // Shuffle.
        for (int i = cells.Count - 1; i > 0; i--)
        {
            int j = UnityEngine.Random.Range(0, i + 1);
            Vector2Int tmp = cells[i]; cells[i] = cells[j]; cells[j] = tmp;
        }

        destroy = Mathf.Min(destroy, cells.Count);
        turn = Mathf.Min(turn, cells.Count - destroy);
        if (destroy + turn == 0) return "no tiles to hit";

        float delay = 0.25f;
        for (int i = 0; i < destroy; i++)
        {
            Vector2Int cell = cells[i];
            GameObject model = grid.DetachTile(cell);
            if (model == null) continue;

            MeteorStrike meteor = MeteorStrike.Launch(grid.CellToWorld(cell), grid.cellSize, delay);
            meteor.tile = model;
            meteor.effect = MeteorStrike.Effect.Crumble;
            meteor.onImpact = () => grid.ShowBlank(cell);
            delay += secondsBetweenImpacts * UnityEngine.Random.Range(0.6f, 1.4f);
        }

        for (int i = 0; i < turn; i++)
        {
            Vector2Int cell = cells[destroy + i];
            GameObject model = grid.RotateTile(cell, UnityEngine.Random.Range(1, 4), out Vector3 pos, out Quaternion rot);
            if (model == null) continue;

            MeteorStrike meteor = MeteorStrike.Launch(grid.CellToWorld(cell), grid.cellSize, delay);
            meteor.tile = model;
            meteor.effect = MeteorStrike.Effect.Spin;
            meteor.toPosition = pos;
            meteor.toRotation = rot;
            delay += secondsBetweenImpacts * UnityEngine.Random.Range(0.6f, 1.4f);
        }

        var parts = new List<string>();
        if (destroy > 0) parts.Add(destroy + (destroy == 1 ? " tile destroyed" : " tiles destroyed"));
        if (turn > 0) parts.Add(turn + (turn == 1 ? " tile turned" : " tiles turned"));
        return string.Join(", ", parts);
    }

    public override string TriggerSheltered(DisasterContext context)
    {
        if (!damageMapWhenSheltered) return null;
        string hit = DamageTiles(context);
        return hit == null ? null : "Safe in the dome, but " + hit;
    }

    public override string Trigger(DisasterContext context)
    {
        // 1. Which resources can it hit?
        var targets = new List<ResourceType>();
        if (affects != null && affects.Length > 0)
        {
            foreach (ResourceType type in affects)
                if (type != ResourceType.None && !targets.Contains(type)) targets.Add(type);
        }
        else
        {
            targets.Add(ResourceType.Bio);
            targets.Add(ResourceType.Scrap);
            targets.Add(ResourceType.Rations);
        }

        // 2. Optionally narrow it down to a single resource the player really has.
        if (onlyOneRandomType)
        {
            targets.RemoveAll(type => context.player.GetResource(type) <= 0);
            if (targets.Count > 1)
            {
                ResourceType pick = targets[UnityEngine.Random.Range(0, targets.Count)];
                targets.Clear();
                targets.Add(pick);
            }
        }

        // 3. Take the resources and report what was lost.
        // The range creeps up the longer the run goes on.
        float lowF = Mathf.Max(0, minLoss) + minGrowthPerTurn * context.turnsActive;
        float highF = Mathf.Max(lowF, Mathf.Max(0, maxLoss) + maxGrowthPerTurn * context.turnsActive);
        if (highF < lowF) highF = lowF;

        var lost = new List<string>();
        foreach (ResourceType type in targets)
        {
            int wanted = Mathf.RoundToInt(UnityEngine.Random.Range(lowF, highF));
            if (lossCap > 0) wanted = Mathf.Min(wanted, lossCap);
            int taken = context.player.RemoveResource(type, wanted);
            if (taken > 0) lost.Add("-" + taken + " " + type);
        }

        string mapDamage = DamageTiles(context);
        string resourceText = lost.Count > 0 ? string.Join(", ", lost) : null;
        if (mapDamage != null) return resourceText != null ? resourceText + ", " + mapDamage : mapDamage;
        return resourceText ?? "You had nothing to lose";
    }
}