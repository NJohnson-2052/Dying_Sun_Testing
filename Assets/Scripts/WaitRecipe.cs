using UnityEngine;

// Spend materials to let a turn pass without moving. Disasters count it like any other turn.
// Useful for waiting out a storm in a dome, or lining up the next disaster.
[CreateAssetMenu(menuName = "Path Game/Crafting/Wait", fileName = "NewWait")]
public class WaitRecipe : CraftingRecipe
{
    [Tooltip("How many turns pass each time it is used.")]
    [Min(1)] public int turnsToPass = 1;

    protected override string AutoDescription =>
        turnsToPass == 1 ? "Rest and let one turn pass." : "Rest and let " + turnsToPass + " turns pass.";

    public override string BlockedReason(CraftContext context)
    {
        if (Object.FindObjectOfType<DisasterManager>() == null) return "Nothing to wait for";
        return null;
    }

    public override string Apply(CraftContext context, Vector2Int cell)
    {
        DisasterManager disasters = Object.FindObjectOfType<DisasterManager>();
        if (disasters == null) return "Nothing happened";

        for (int i = 0; i < turnsToPass; i++)
        {
            disasters.PassTurn();
            if (context.player != null && (context.player.GameOver || context.player.HasWon)) break;
        }
        return turnsToPass == 1 ? "You wait a turn" : "You wait " + turnsToPass + " turns";
    }
}