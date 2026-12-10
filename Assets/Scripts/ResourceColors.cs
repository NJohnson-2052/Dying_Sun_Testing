using UnityEngine;

// The colours of the resource tiles, in one place: Bio, Scrap and Rations.
// The path material of each placed tile is tinted with its resource colour, and the cards use the same colours.
//
// To change them: select the "Resource Colors" object in the scene (Path Game > Add Resource Colors To Scene makes it)
// and click the colour boxes. If there is no such object the game makes one with the default colours.
public class ResourceColors : MonoBehaviour
{
    [Header("Colours")]
    public Color bio = new Color(0.30f, 0.80f, 0.35f);       // greenish
    public Color scrap = new Color(1.00f, 0.55f, 0.10f);     // orange
    public Color rations = new Color(0.90f, 0.20f, 0.20f);   // red
    public Color plain = new Color(0.80f, 0.80f, 0.80f);     // plain tiles (only used if Tint Plain Tiles is on)

    [Header("What gets tinted")]
    [Tooltip("Off: tiles keep the colours of their materials and nothing is tinted.")]
    public bool tintTiles = true;

    [Tooltip("On: plain tiles are tinted with the Plain colour too.")]
    public bool tintPlainTiles = false;

    [Tooltip("Only materials whose name contains this are tinted (not case sensitive). 'path' catches Path, Stright Path, Snowy Path... Leave empty to tint every material on the tile.")]
    public string materialNameContains = "path";

    [Tooltip("Materials whose name contains this are left alone. For example 'snow' keeps Snowy Path white. Leave empty to skip nothing.")]
    public string skipNameContains = "";

    [Tooltip("0 = keep the material's own colour, 1 = fully the resource colour.")]
    [Range(0f, 1f)] public float strength = 1f;

    [Tooltip("Write the names of the materials that were tinted to the Console (once per tile type), so you can fine-tune the two name boxes above.")]
    public bool logTintedMaterials = true;

    private static ResourceColors instance;
    private readonly System.Collections.Generic.HashSet<string> logged = new System.Collections.Generic.HashSet<string>();

    public static ResourceColors Get()
    {
        if (instance == null) instance = FindObjectOfType<ResourceColors>();
        if (instance == null) instance = new GameObject("Resource Colors").AddComponent<ResourceColors>();
        return instance;
    }

    public Color ColorFor(ResourceType type)
    {
        switch (type)
        {
            case ResourceType.Bio: return bio;
            case ResourceType.Scrap: return scrap;
            case ResourceType.Rations: return rations;
            default: return plain;
        }
    }

    bool Matches(string materialName)
    {
        string n = materialName.ToLowerInvariant();
        if (!string.IsNullOrEmpty(materialNameContains) && !n.Contains(materialNameContains.ToLowerInvariant())) return false;
        if (!string.IsNullOrEmpty(skipNameContains) && n.Contains(skipNameContains.ToLowerInvariant())) return false;
        return true;
    }

    // Tints the matching materials of a placed tile. Uses a property block, so the material assets themselves never change.
    public void Apply(GameObject tile, ResourceType type)
    {
        if (!tintTiles || tile == null) return;
        if (type == ResourceType.None && !tintPlainTiles) return;

        Color target = ColorFor(type);
        var block = new MaterialPropertyBlock();
        var names = new System.Collections.Generic.List<string>();

        foreach (Renderer rend in tile.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = rend.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material m = mats[i];
                if (m == null || !Matches(m.name)) continue;

                string prop = m.HasProperty("_Color") ? "_Color" : (m.HasProperty("_BaseColor") ? "_BaseColor" : null);
                if (prop == null) continue;

                rend.GetPropertyBlock(block, i);
                block.SetColor(prop, Color.Lerp(m.GetColor(prop), target, strength));
                rend.SetPropertyBlock(block, i);
                names.Add(m.name);
            }
        }

        if (logTintedMaterials && logged.Add(tile.name))
            Debug.Log("Resource Colors: tinted " + type + " tile '" + tile.name + "' - materials: " +
                      (names.Count == 0 ? "NONE matched (check Material Name Contains)" : string.Join(", ", names)));
    }
}