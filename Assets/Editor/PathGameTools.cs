#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Editor-only helpers. This file MUST live in a folder named "Editor" (Assets/Editor/PathGameTools.cs).
// They appear in the top menu under "Path Game".
public static class PathGameTools
{
    // ---------------------------------------------------------------------------------
    // NAMING RULES THIS TOOL ASSUMES - edit here if your letters mean something else.
    //   Shape letters:   S = Straight, C = Cross, V = Curve (the V in "curVe")
    //   Resource prefix: B = Bio, S = Scrap, R = Rations, (none) = plain
    //   Example: Tile_B_V = Bio Curve, Tile_S = plain Straight, Tile_S_S = Scrap Straight
    // ---------------------------------------------------------------------------------
    static readonly (string letter, PathType shape, string name)[] Shapes =
    {
        ("S", PathType.Straight, "Straight"),
        ("C", PathType.Cross,    "Cross"),
        ("V", PathType.Corner,   "Curve"),
    };

    static readonly (string prefix, ResourceType resource, string name)[] Resources =
    {
        ("",  ResourceType.None,    "Plain"),
        ("B", ResourceType.Bio,     "Bio"),
        ("S", ResourceType.Scrap,   "Scrap"),
        ("R", ResourceType.Rations, "Rations"),
    };

    [MenuItem("Path Game/Create 12 Tile Definitions")]
    static void CreateTileDefinitions()
    {
        const string folder = "Assets/Data";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "Data");

        var created = new List<TileDefinition>();

        foreach (var res in Resources)
        foreach (var shape in Shapes)
        {
            string prefabName = "Tile_" + (res.prefix == "" ? "" : res.prefix + "_") + shape.letter;
            GameObject prefab = FindPrefab(prefabName);
            if (prefab == null)
            {
                Debug.LogWarning("Path Game: couldn't find prefab '" + prefabName + "'. Skipped.");
                continue;
            }

            string label = res.name + " " + shape.name;
            string path = folder + "/" + label + ".asset";

            TileDefinition def = AssetDatabase.LoadAssetAtPath<TileDefinition>(path);
            if (def == null)
            {
                def = ScriptableObject.CreateInstance<TileDefinition>();
                AssetDatabase.CreateAsset(def, path);
            }

            def.displayName = label;
            def.pathType = shape.shape;
            def.resource = res.resource;
            def.prefab = prefab;
            EditorUtility.SetDirty(def);
            created.Add(def);
        }

        AssetDatabase.SaveAssets();

        // Put them straight into the TileDeck's pool.
        TileDeck deck = Object.FindObjectOfType<TileDeck>();
        if (deck != null)
        {
            Undo.RecordObject(deck, "Assign tile pool");
            deck.pool = created.ToArray();
            deck.recipe = TileDeck.BuildDefaultRecipe(created); // the default 80-card deck, editable in the Inspector
            EditorUtility.SetDirty(deck);
            EditorSceneManager.MarkSceneDirty(deck.gameObject.scene);
        }
        else
        {
            Debug.LogWarning("Path Game: no TileDeck found in the open scene. Drag the definitions into its Pool by hand.");
        }

        Debug.Log("Path Game: created/updated " + created.Count + " tile definitions in " + folder + ".");
    }

    // Logs each tile prefab's size and how far its visual center is from its pivot.
    // Size X/Z should match your Grid's Cell Size; center offset should be about 0.
    [MenuItem("Path Game/Check Tile Prefabs")]
    static void CheckTilePrefabs()
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs/Tiles" });
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0)
            {
                Debug.Log(prefab.name + ": no renderers found.");
            }
            else
            {
                Bounds b = renderers[0].bounds;
                for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
                Vector3 offset = b.center - instance.transform.position;

                Debug.Log(string.Format(
                    "{0}: size X {1:F2}  Y {2:F2}  Z {3:F2} | center offset X {4:F2}  Z {5:F2} | bottom Y {6:F2} | root scale {7} rotation {8}",
                    prefab.name, b.size.x, b.size.y, b.size.z, offset.x, offset.z, b.min.y - instance.transform.position.y,
                    instance.transform.localScale, instance.transform.eulerAngles));
            }

            Object.DestroyImmediate(instance);
        }
    }

    // Select an object in the scene (like your map), then run this to see its corners and top surface height.
    [MenuItem("Path Game/Log Selected Object Bounds")]
    static void LogSelectedBounds()
    {
        GameObject go = Selection.activeGameObject;
        if (go == null) { Debug.LogWarning("Path Game: select an object in the scene first."); return; }

        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) { Debug.LogWarning("Path Game: " + go.name + " has no renderers."); return; }

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);

        Debug.Log(string.Format("{0}: min {1} max {2} size {3}  (top surface Y = {4:F3})",
            go.name, b.min, b.max, b.size, b.max.y));
    }

    struct Region
    {
        public int count, minX, maxX, minZ, maxZ;
        public float heightSum;
    }

    // Finds the sunken recess ("divot") in the map and moves the Grid to sit in it.
    // Method: fire rays straight down over the map, find the lower areas, pick the one closest to the grid's size.
    [MenuItem("Path Game/Snap Grid To Map Divot")]
    static void SnapGridToMapDivot()
    {
        GridManager grid = Object.FindObjectOfType<GridManager>();
        if (grid == null) { Debug.LogWarning("Path Game: no GridManager in the open scene."); return; }

        // Use the selected object if it has a collider, otherwise look for the map by name.
        Collider col = null;
        if (Selection.activeGameObject != null) col = Selection.activeGameObject.GetComponentInChildren<Collider>();
        if (col == null)
        {
            GameObject map = GameObject.Find("Agricolony Map");
            if (map != null) col = map.GetComponentInChildren<Collider>();
        }
        if (col == null) { Debug.LogWarning("Path Game: select the map object (it needs a Mesh Collider) and try again."); return; }

        Physics.SyncTransforms();

        // 1. Sample the surface height on a lattice of downward rays.
        Bounds b = col.bounds;
        float step = Mathf.Max(0.05f, Mathf.Max(b.size.x, b.size.z) / 500f);
        int nx = Mathf.Max(1, Mathf.CeilToInt(b.size.x / step));
        int nz = Mathf.Max(1, Mathf.CeilToInt(b.size.z / step));

        var heights = new float[nx, nz];
        var hit = new bool[nx, nz];
        float top = float.MinValue;

        for (int ix = 0; ix < nx; ix++)
        for (int iz = 0; iz < nz; iz++)
        {
            var origin = new Vector3(b.min.x + (ix + 0.5f) * step, b.max.y + 1f, b.min.z + (iz + 0.5f) * step);
            if (col.Raycast(new Ray(origin, Vector3.down), out RaycastHit h, b.size.y + 2f))
            {
                heights[ix, iz] = h.point.y;
                hit[ix, iz] = true;
                top = Mathf.Max(top, h.point.y);
            }
        }

        if (top == float.MinValue) { Debug.LogWarning("Path Game: the rays didn't hit the map's collider."); return; }

        // 2. Group the sunken samples into connected regions.
        var low = new bool[nx, nz];
        for (int ix = 0; ix < nx; ix++)
        for (int iz = 0; iz < nz; iz++)
            low[ix, iz] = hit[ix, iz] && heights[ix, iz] < top - 0.02f;

        var regions = new List<Region>();
        var visited = new bool[nx, nz];
        var stack = new Stack<Vector2Int>();

        for (int sx = 0; sx < nx; sx++)
        for (int sz = 0; sz < nz; sz++)
        {
            if (visited[sx, sz] || !low[sx, sz]) continue;

            var region = new Region { minX = sx, maxX = sx, minZ = sz, maxZ = sz };
            visited[sx, sz] = true;
            stack.Push(new Vector2Int(sx, sz));

            while (stack.Count > 0)
            {
                Vector2Int p = stack.Pop();
                region.count++;
                region.heightSum += heights[p.x, p.y];
                region.minX = Mathf.Min(region.minX, p.x);
                region.maxX = Mathf.Max(region.maxX, p.x);
                region.minZ = Mathf.Min(region.minZ, p.y);
                region.maxZ = Mathf.Max(region.maxZ, p.y);

                for (int d = 0; d < 4; d++)
                {
                    int qx = p.x + (d == 0 ? 1 : d == 1 ? -1 : 0);
                    int qz = p.y + (d == 2 ? 1 : d == 3 ? -1 : 0);
                    if (qx < 0 || qz < 0 || qx >= nx || qz >= nz) continue;
                    if (visited[qx, qz] || !low[qx, qz]) continue;
                    visited[qx, qz] = true;
                    stack.Push(new Vector2Int(qx, qz));
                }
            }

            if (region.count >= 25) regions.Add(region);
        }

        if (regions.Count == 0)
        {
            Debug.LogWarning("Path Game: no recess found. The map's top surface is at Y = " + top.ToString("F3") +
                             " and nothing is lower than that by more than 0.02.");
            return;
        }

        // 3. Pick the region closest in size to the grid (the recess is meant to hold it).
        float gridW = grid.width * grid.cellSize;
        float gridH = grid.height * grid.cellSize;
        int best = 0;
        float bestScore = float.MaxValue;

        for (int i = 0; i < regions.Count; i++)
        {
            Region r = regions[i];
            float sizeX = (r.maxX - r.minX + 1) * step;
            float sizeZ = (r.maxZ - r.minZ + 1) * step;
            float floorY = r.heightSum / r.count;
            Debug.Log("Path Game: recess " + i + ": " + sizeX.ToString("F2") + " x " + sizeZ.ToString("F2") +
                      ", floor Y " + floorY.ToString("F3") + " (map top Y " + top.ToString("F3") + ")");

            float score = Mathf.Abs(sizeX - gridW) + Mathf.Abs(sizeZ - gridH);
            if (score < bestScore) { bestScore = score; best = i; }
        }

        // 4. Center the grid in it, at floor height.
        Region pick = regions[best];
        float minXw = b.min.x + pick.minX * step;
        float maxXw = b.min.x + (pick.maxX + 1) * step;
        float minZw = b.min.z + pick.minZ * step;
        float maxZw = b.min.z + (pick.maxZ + 1) * step;
        float centerX = (minXw + maxXw) * 0.5f;
        float centerZ = (minZw + maxZw) * 0.5f;
        float floor = pick.heightSum / pick.count;

        Undo.RecordObject(grid.transform, "Snap grid to map divot");
        grid.transform.position = new Vector3(centerX - gridW * 0.5f, floor, centerZ - gridH * 0.5f);
        EditorUtility.SetDirty(grid.transform);
        EditorSceneManager.MarkSceneDirty(grid.gameObject.scene);

        float pickW = maxXw - minXw;
        float pickH = maxZw - minZw;
        Debug.Log("Path Game: moved the Grid into recess " + best + " (" + pickW.ToString("F2") + " x " + pickH.ToString("F2") +
                  "). The grid is " + gridW.ToString("F2") + " x " + gridH.ToString("F2") + ". New Grid position: " + grid.transform.position);

        if (Mathf.Abs(pickW - gridW) > step * 3f || Mathf.Abs(pickH - gridH) > step * 3f)
            Debug.LogWarning("Path Game: the recess and the grid aren't the same size. Adjust the Grid's Width/Height (cell size is set by your tile).");
    }

    // Fills the TileDeck's recipe list with the default 80-card deck so you can edit the numbers in the Inspector.
    // Run it again any time to put the recipe back to the defaults.
    [MenuItem("Path Game/Reset Deck Recipe To Default")]
    static void ResetDeckRecipe()
    {
        TileDeck deck = Object.FindObjectOfType<TileDeck>();
        if (deck == null || deck.pool == null || deck.pool.Length == 0)
        {
            Debug.LogWarning("Path Game: the TileDeck needs its Pool filled first (run Path Game > Create 12 Tile Definitions).");
            return;
        }

        Undo.RecordObject(deck, "Reset deck recipe");
        deck.recipe = TileDeck.BuildDefaultRecipe(deck.pool);
        EditorUtility.SetDirty(deck);
        EditorSceneManager.MarkSceneDirty(deck.gameObject.scene);

        int total = 0;
        foreach (DeckEntry entry in deck.recipe) total += entry.copies;
        Debug.Log("Path Game: deck recipe reset to the default (" + total + " cards). Select the TileDeck to edit the copies of each tile.");
    }

    // One click: creates the Blizzard disaster (every 4 turns), adds a Disaster Manager to the scene,
    // and wires the player, the grid and the Blizzard into it.
    // Safe to run again: it reuses what already exists and only adds what's missing.
    // Gives every resource tile a gain RANGE (1 to 3) if it is still on the old fixed 1.
    // Tiles you already tuned yourself are left alone. After this, tune each one in its Inspector (Gain Min / Gain Max).
    [MenuItem("Path Game/Give Resource Tiles A Gain Range")]
    static void GiveGainRanges()
    {
        int changed = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:TileDefinition"))
        {
            var def = AssetDatabase.LoadAssetAtPath<TileDefinition>(AssetDatabase.GUIDToAssetPath(guid));
            if (def == null || def.resource == ResourceType.None) continue;
            if (def.gainMin != 1 || def.gainMax != 1) continue;

            def.gainMax = 3;
            EditorUtility.SetDirty(def);
            changed++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: " + changed + " resource tile(s) now pay out 1 to 3. Change Gain Min / Gain Max on each Tile Definition to taste.");
    }

    // Adds a "Music" object with the MusicPlayer on it. Then drag your mp3s into its slots.
    [MenuItem("Path Game/Add Music To Scene")]
    static void AddMusic()
    {
        MusicPlayer music = Object.FindObjectOfType<MusicPlayer>();
        if (music == null)
        {
            GameObject go = new GameObject("Music");
            Undo.RegisterCreatedObjectUndo(go, "Add music");
            music = go.AddComponent<MusicPlayer>();
        }

        var so = new SerializedObject(music);
        so.FindProperty("player").objectReferenceValue = Object.FindObjectOfType<PlayerController>();
        so.FindProperty("grid").objectReferenceValue = Object.FindObjectOfType<GridManager>();
        so.ApplyModifiedProperties();

        EditorSceneManager.MarkSceneDirty(music.gameObject.scene);
        Selection.activeObject = music.gameObject;
        Debug.Log("Path Game: music ready. Drag your mp3 files into the Music object's Main Tracks list.");
    }

    [MenuItem("Path Game/Add Disaster System To Scene")]
    static void AddDisasterSystem()
    {
        PlayerController player = Object.FindObjectOfType<PlayerController>();
        GridManager grid = Object.FindObjectOfType<GridManager>();
        if (player == null)
        {
            Debug.LogWarning("Path Game: no Player (PlayerController) found in the open scene.");
            return;
        }

        // 1. The Blizzard and Meteor assets. Each is only created once, so your tuning is never overwritten.
        EnsureFolder("Assets", "Data");
        EnsureFolder("Assets/Data", "Disasters");
        const string path = "Assets/Data/Disasters/Blizzard.asset";

        ResourceLossDisaster blizzard = AssetDatabase.LoadAssetAtPath<ResourceLossDisaster>(path);
        if (blizzard == null)
        {
            blizzard = ScriptableObject.CreateInstance<ResourceLossDisaster>();
            blizzard.displayName = "Blizzard";
            blizzard.firstTurn = 4;
            blizzard.repeatEvery = 4;
            blizzard.minLoss = 1;
            blizzard.maxLoss = 2;
            AssetDatabase.CreateAsset(blizzard, path);
            AssetDatabase.SaveAssets();
        }

        // The Meteor: only possible once you have visited the Cellar, and it takes a lot more.
        const string meteorPath = "Assets/Data/Disasters/Meteor.asset";
        ResourceLossDisaster meteor = AssetDatabase.LoadAssetAtPath<ResourceLossDisaster>(meteorPath);
        if (meteor == null)
        {
            meteor = ScriptableObject.CreateInstance<ResourceLossDisaster>();
            meteor.displayName = "Meteor";
            meteor.activeFrom = DisasterStage.AfterCellarVisited;
            meteor.weight = 2f; // twice as likely as the Blizzard to be the next pick
            meteor.minLoss = 2;
            meteor.maxLoss = 3;
            meteor.tilesDestroyedMin = 2;
            meteor.tilesDestroyedMax = 4;
            meteor.tilesTurnedMin = 1;
            meteor.tilesTurnedMax = 3;
            meteor.visuals = new DisasterVisuals
            {
                tint = new Color(1f, 0.4f, 0.1f, 0.28f),
                particleColor = new Color(1f, 0.65f, 0.25f, 1f),
                particleCount = 90,
                fallSpeed = 900f,
                sideDrift = 350f,
                sizeRange = new Vector2(4f, 10f),
                streaks = true,
                duration = 3f,
                cameraShake = 0.45f
            };
            AssetDatabase.CreateAsset(meteor, meteorPath);
            AssetDatabase.SaveAssets();
        }

        // 2. The manager object.
        DisasterManager manager = Object.FindObjectOfType<DisasterManager>();
        if (manager == null)
        {
            GameObject go = new GameObject("Disasters");
            Undo.RegisterCreatedObjectUndo(go, "Add disaster system");
            manager = go.AddComponent<DisasterManager>();
        }

        // 3. Wire it up (the fields are private, so go through the serialized object).
        var so = new SerializedObject(manager);
        so.FindProperty("player").objectReferenceValue = player;
        so.FindProperty("grid").objectReferenceValue = grid;

        SerializedProperty list = so.FindProperty("disasters");
        foreach (DisasterDefinition disaster in new DisasterDefinition[] { blizzard, meteor })
        {
            bool alreadyListed = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == disaster) alreadyListed = true;

            if (!alreadyListed)
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = disaster;
            }
        }

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);

        Selection.activeObject = blizzard; // so you can tune it right away
        Debug.Log("Path Game: disaster system ready. The Blizzard and Meteor assets are in Assets/Data/Disasters. " +
                  "Make more with right-click > Create > Path Game > Disaster, then add them to the Disasters object's list.");
    }

    // One click: adds the flashlight energy and the chase camera, and wires them up.
    // Safe to run again: it reuses what already exists.
    [MenuItem("Path Game/Add Energy And Chase Camera To Scene")]
    static void AddEnergyAndChaseCamera()
    {
        PlayerController player = Object.FindObjectOfType<PlayerController>();
        GridManager grid = Object.FindObjectOfType<GridManager>();
        PlacementSystem placement = Object.FindObjectOfType<PlacementSystem>();
        Camera cam = Camera.main;

        if (player == null)
        {
            Debug.LogWarning("Path Game: no Player (PlayerController) found in the open scene.");
            return;
        }

        // 1. The flashlight energy object.
        FlashlightEnergy energy = Object.FindObjectOfType<FlashlightEnergy>();
        if (energy == null)
        {
            GameObject go = new GameObject("Flashlight Energy");
            Undo.RegisterCreatedObjectUndo(go, "Add flashlight energy");
            energy = go.AddComponent<FlashlightEnergy>();
        }

        var energySO = new SerializedObject(energy);
        energySO.FindProperty("player").objectReferenceValue = player;
        energySO.FindProperty("grid").objectReferenceValue = grid;
        energySO.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(energy.gameObject.scene);

        // 2. Tell the placement system about it.
        if (placement != null)
        {
            var placementSO = new SerializedObject(placement);
            SerializedProperty energyProp = placementSO.FindProperty("energy");
            if (energyProp != null) energyProp.objectReferenceValue = energy;
            placementSO.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(placement.gameObject.scene);
        }
        else
        {
            Debug.LogWarning("Path Game: no PlacementSystem found, so tiles won't cost energy yet.");
        }

        // 3. The chase camera goes on the Main Camera (the one tagged MainCamera).
        if (cam == null)
        {
            Debug.LogWarning("Path Game: no camera tagged MainCamera found, so the chase camera was not added.");
        }
        else
        {
            CameraFollow follow = cam.GetComponent<CameraFollow>();
            if (follow == null) follow = Undo.AddComponent<CameraFollow>(cam.gameObject);

            var followSO = new SerializedObject(follow);
            followSO.FindProperty("player").objectReferenceValue = player;
            followSO.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(cam.gameObject.scene);
        }

        Selection.activeObject = energy.gameObject;
        Debug.Log("Path Game: energy and chase camera ready. Tune them on the Flashlight Energy object and the Main Camera.");
    }

    // One click: saves the four starter crafting recipes as assets you can edit (Assets/Data/Crafting),
    // adds a Crafting Manager to the scene, and fills its recipe list.
    // Safe to run again: existing recipe assets are kept, so your edited prices are never overwritten.
    [MenuItem("Path Game/Add Crafting System To Scene")]
    static void AddCraftingSystem()
    {
        PlayerController player = Object.FindObjectOfType<PlayerController>();
        GridManager grid = Object.FindObjectOfType<GridManager>();
        if (player == null || grid == null)
        {
            Debug.LogWarning("Path Game: no Player or Grid found in the open scene.");
            return;
        }

        // 1. The recipe assets. A recipe that already has an asset is left alone.
        EnsureFolder("Assets", "Data");
        EnsureFolder("Assets/Data", "Crafting");

        var assets = new List<CraftingRecipe>();
        foreach (CraftingRecipe recipe in CraftingManager.BuildDefaultRecipes())
        {
            string path = "Assets/Data/Crafting/" + recipe.displayName.Replace(" ", "") + ".asset";
            CraftingRecipe existing = AssetDatabase.LoadAssetAtPath<CraftingRecipe>(path);
            if (existing != null)
            {
                assets.Add(existing);
                Object.DestroyImmediate(recipe);
            }
            else
            {
                AssetDatabase.CreateAsset(recipe, path);
                assets.Add(recipe);
            }
        }
        AssetDatabase.SaveAssets();

        // 2. The manager object.
        CraftingManager manager = Object.FindObjectOfType<CraftingManager>();
        if (manager == null)
        {
            GameObject go = new GameObject("Crafting");
            Undo.RegisterCreatedObjectUndo(go, "Add crafting system");
            manager = go.AddComponent<CraftingManager>();
        }

        // 3. Wire it up (the fields are private, so go through the serialized object).
        var so = new SerializedObject(manager);
        so.FindProperty("player").objectReferenceValue = player;
        so.FindProperty("grid").objectReferenceValue = grid;
        so.FindProperty("energy").objectReferenceValue = Object.FindObjectOfType<FlashlightEnergy>();
        so.FindProperty("deck").objectReferenceValue = Object.FindObjectOfType<TileDeck>();

        SerializedProperty list = so.FindProperty("recipes");
        foreach (CraftingRecipe asset in assets)
        {
            bool alreadyListed = false;
            for (int i = 0; i < list.arraySize; i++)
                if (list.GetArrayElementAtIndex(i).objectReferenceValue == asset) alreadyListed = true;

            if (!alreadyListed)
            {
                list.arraySize++;
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = asset;
            }
        }

        so.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);

        Selection.activeObject = assets.Count > 0 ? (Object)assets[0] : manager.gameObject;
        Debug.Log("Path Game: crafting ready. Recipes are in Assets/Data/Crafting: click one to change its prices. " +
                  "Make more with right-click > Create > Path Game > Crafting, then add them to the Crafting object's list.");
    }

    static void EnsureFolder(string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
    }

    // Pink materials = the material's shader doesn't work in this render pipeline.
    // Select the pink materials (in the Project window), then run this to switch them all to the built-in Standard shader.
    // Their colour and any texture are kept.
    [MenuItem("Path Game/Fix Pink Materials (set selected to Standard)")]
    static void FixPinkMaterials()
    {
        Shader standard = Shader.Find("Standard");
        if (standard == null) { Debug.LogWarning("Path Game: couldn't find the Standard shader."); return; }

        int fixedCount = 0;
        foreach (Object obj in Selection.GetFiltered(typeof(Material), SelectionMode.Assets))
        {
            var mat = (Material)obj;
            Color keep = mat.HasProperty("_Color") ? mat.color : Color.white;
            Undo.RecordObject(mat, "Fix material shader");
            mat.shader = standard;
            if (mat.HasProperty("_Color")) mat.color = keep;
            EditorUtility.SetDirty(mat);
            fixedCount++;
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: " + fixedCount + " material(s) set to the Standard shader. " +
                  (fixedCount == 0 ? "Select the materials in the Project window first." : ""));
    }

    // The tile FBX has no plain Cross, so that tile still used its old (now broken, pink) prefab.
    // This builds it from the Bio Cross model, with the materials of the plain Curve tile.
    // Run Match Models To Tiles first, so Tile_B_C and Tile_V already use the new models.
    [MenuItem("Path Game/Make Plain Cross From Bio Cross")]
    static void MakePlainCross()
    {
        GameObject bioCross = FindPrefab("Tile_B_C");
        GameObject plainCurve = FindPrefab("Tile_V");
        if (bioCross == null || plainCurve == null)
        {
            Debug.LogWarning("Path Game: needs the Tile_B_C (Bio Cross) and Tile_V (plain Curve) prefabs. Run Match Models To Tiles first.");
            return;
        }

        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets/Prefabs", "Tiles");

        GameObject existing = FindPrefab("Tile_C");
        string targetPath = existing != null ? AssetDatabase.GetAssetPath(existing) : "Assets/Prefabs/Tiles/Tile_C.prefab";
        if (existing != null && FindPrefab("Tile_C_old") == null)
            AssetDatabase.CopyAsset(targetPath, "Assets/Prefabs/Tiles/Tile_C_old.prefab"); // backup

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(bioCross);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        instance.name = "Tile_C";
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        CopyMaterialsFrom(plainCurve, instance);
        CarryScripts(FindPrefab("Tile_C_old"), instance);

        PrefabUtility.SaveAsPrefabAsset(instance, targetPath);
        Object.DestroyImmediate(instance);

        string linked = LinkToNewPrefab("Tile_C", AssetDatabase.LoadAssetAtPath<GameObject>(targetPath));
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: built " + targetPath + " from the Bio Cross. " + linked);
    }

    // Finds every Tile Definition whose Prefab is missing (deleted or never set) and links it to the
    // prefab with the matching name (Tile_C, Tile_B_S, ...). The plain Cross is rebuilt if it is gone.
    [MenuItem("Path Game/Repair Missing Tile Prefabs")]
    static void RepairMissingTilePrefabs()
    {
        int fixedCount = 0, stillBroken = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:TileDefinition"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var def = AssetDatabase.LoadAssetAtPath<TileDefinition>(path);
            if (def == null || def.prefab != null) continue; // fine

            string wanted = null;
            foreach (var res in Resources)
            foreach (var shape in Shapes)
                if (def.resource == res.resource && def.pathType == shape.shape)
                    wanted = "Tile_" + (res.prefix == "" ? "" : res.prefix + "_") + shape.letter;

            GameObject prefab = wanted != null ? FindPrefab(wanted) : null;
            if (prefab == null && wanted == "Tile_C")
            {
                MakePlainCross();
                prefab = FindPrefab("Tile_C");
            }

            if (prefab == null)
            {
                stillBroken++;
                Debug.LogWarning("Path Game: '" + def.name + "' has no Prefab and I couldn't find " + (wanted ?? "a match") + ". Drag a tile prefab onto its Prefab slot.", def);
                continue;
            }

            def.prefab = prefab;
            EditorUtility.SetDirty(def);
            fixedCount++;
            Debug.Log("Path Game: '" + def.name + "' now uses " + prefab.name + ".", def);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: repaired " + fixedCount + " Tile Definition(s), " + stillBroken + " still need a prefab by hand.");
    }

    // Makes the "Resource Colors" object, where the Bio / Scrap / Rations colours are changed.
    // Puts the Game HUD, Controls HUD and Win Screen into the scene itself, so they are certain to be in a build.
    // Safe to run again. Remember to save the scene (Ctrl+S).
    [MenuItem("Path Game/Add HUD And Win Screen To Scene")]
    static void AddHudToScene()
    {
        int added = 0;
        if (Object.FindObjectOfType<GameHud>() == null)
        {
            var go = new GameObject("Game HUD");
            go.AddComponent<GameHud>();
            Undo.RegisterCreatedObjectUndo(go, "Add Game HUD");
            added++;
        }
        if (Object.FindObjectOfType<ControlsHud>() == null)
        {
            var go = new GameObject("Controls HUD");
            go.AddComponent<ControlsHud>();
            Undo.RegisterCreatedObjectUndo(go, "Add Controls HUD");
            added++;
        }
        if (Object.FindObjectOfType<WinScreen>() == null)
        {
            var go = new GameObject("WinScreen");
            go.AddComponent<WinScreen>();
            Undo.RegisterCreatedObjectUndo(go, "Add Win Screen");
            added++;
        }

        GridManager anyScene = Object.FindObjectOfType<GridManager>();
        if (anyScene != null) EditorSceneManager.MarkSceneDirty(anyScene.gameObject.scene);
        Debug.Log("Path Game: added " + added + " HUD object(s) to the scene. Save the scene with Ctrl+S, then build.");
    }

    [MenuItem("Path Game/Add Resource Colors To Scene")]
    static void AddResourceColors()
    {
        ResourceColors colors = Object.FindObjectOfType<ResourceColors>();
        if (colors == null)
        {
            var go = new GameObject("Resource Colors");
            Undo.RegisterCreatedObjectUndo(go, "Add resource colors");
            colors = go.AddComponent<ResourceColors>();
            EditorSceneManager.MarkSceneDirty(go.scene);
        }
        Selection.activeObject = colors.gameObject;
        Debug.Log("Path Game: click the colour boxes on the Resource Colors object to change Bio / Scrap / Rations.");
    }

    // The names of the 12 tile prefabs the game expects (Tile_S, Tile_B_V, ...). Tile_Blank is separate.
    public static List<string> AllTilePrefabNames()
    {
        var names = new List<string>();
        foreach (var res in Resources)
        foreach (var shape in Shapes)
            names.Add("Tile_" + (res.prefix == "" ? "" : res.prefix + "_") + shape.letter);
        return names;
    }

    // Rebuilds the prefab called `prefabName` from an FBX. The prefab file stays, so everything that
    // points at it keeps working. The old prefab is copied to <name>_old.prefab first. No prefab of that name yet = a new one.
    // nodePath: when ONE FBX holds many tiles, this is the path of the tile inside it (null = use the whole FBX).
    public static bool ReplaceOne(Object model, string prefabName, string nodePath = null, bool copyOldMaterials = false)
    {
        string modelPath = AssetDatabase.GetAssetPath(model);
        if (string.IsNullOrEmpty(modelPath) || modelPath.EndsWith(".prefab")) return false; // only models, never an existing prefab

        EnsureFolder("Assets", "Prefabs");
        EnsureFolder("Assets/Prefabs", "Tiles");

        GameObject existing = FindPrefab(prefabName);
        string targetPath = existing != null ? AssetDatabase.GetAssetPath(existing) : "Assets/Prefabs/Tiles/" + prefabName + ".prefab";

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        GameObject toSave;

        if (string.IsNullOrEmpty(nodePath))
        {
            toSave = instance;
            toSave.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            toSave.transform.localScale = Vector3.one;
        }
        else
        {
            Transform node = instance.transform.Find(nodePath);
            if (node == null)
            {
                Debug.LogWarning("Path Game: couldn't find '" + nodePath + "' inside " + modelPath);
                Object.DestroyImmediate(instance);
                return false;
            }

            // A fresh root with just this one tile copied into it, sitting at the root's origin.
            toSave = new GameObject(prefabName);
            GameObject clone = Object.Instantiate(node.gameObject, toSave.transform);
            clone.name = node.name;
            clone.transform.localPosition = Vector3.zero;
        }

        // The very first backup is the original tile, so it is never overwritten by a later run.
        GameObject oldLook = FindPrefab(prefabName + "_old");
        if (oldLook == null)
        {
            oldLook = existing;
            if (existing != null)
                AssetDatabase.CopyAsset(targetPath, "Assets/Prefabs/Tiles/" + prefabName + "_old.prefab"); // backup
        }

        // Keep the old colours: put the old tile's materials on the new model (before the old prefab is overwritten).
        if (copyOldMaterials) CopyMaterialsFrom(oldLook, toSave);

        // Keep the old tile's scripts (dialogue triggers, colliders...), so swapping the model doesn't wipe them.
        int carried = CarryScripts(existing, toSave) + CarryScripts(oldLook, toSave); // the current prefab first, then the backup
        if (carried > 0) Debug.Log("Path Game: kept " + carried + " script/collider component(s) from the old " + prefabName + ".");

        PrefabUtility.SaveAsPrefabAsset(toSave, targetPath);
        Object.DestroyImmediate(toSave);
        if (toSave != instance) Object.DestroyImmediate(instance);

        // Point everything that uses this tile at the new prefab, so the swap never depends on the old prefab's name or place.
        GameObject saved = AssetDatabase.LoadAssetAtPath<GameObject>(targetPath);
        string linked = LinkToNewPrefab(prefabName, saved);

        // The dome model becomes the Grid's Goal Prefab.
        if (prefabName == "Tile_Dome")
        {
            GridManager grid = Object.FindObjectOfType<GridManager>();
            if (grid != null)
            {
                var so = new SerializedObject(grid);
                so.FindProperty("goalPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<GameObject>(targetPath);
                so.ApplyModifiedProperties();
                EditorSceneManager.MarkSceneDirty(grid.gameObject.scene);
            }
        }

        Debug.Log("Path Game: " + (existing != null ? "rebuilt " : "created ") + targetPath + " from " + modelPath +
                  (string.IsNullOrEmpty(nodePath) ? "" : " (" + nodePath + ")") + ". " + linked);
        return true;
    }

    // Copies every script and collider from the old tile's root onto the new one (dialogue triggers and so on).
    // Components the new tile already has are left alone. Models, renderers and the transform are never copied.
    static int CarryScripts(GameObject from, GameObject to)
    {
        if (from == null || to == null) return 0;

        int count = 0;
        foreach (Component c in from.GetComponents<Component>())
        {
            if (c == null) continue; // a script that is already missing
            if (c is Transform || c is MeshFilter || c is Renderer) continue;
            if (to.GetComponent(c.GetType()) != null) continue;

            if (UnityEditorInternal.ComponentUtility.CopyComponent(c) &&
                UnityEditorInternal.ComponentUtility.PasteComponentAsNew(to))
                count++;
        }
        return count;
    }

    // Brings the scripts back onto the tiles that were already replaced. Every replaced tile has a backup of the
    // original called Tile_X_old, so this copies the dialogue triggers (and colliders) from the backup onto the new tile.
    // Safe to run more than once: components a tile already has are skipped.
    [MenuItem("Path Game/Restore Scripts On Tiles From Old Backups")]
    static void RestoreScriptsFromBackups()
    {
        int tiles = 0, components = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Prefabs" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(path);
            if (name.EndsWith("_old")) continue;

            GameObject old = FindPrefab(name + "_old");
            if (old == null) continue;

            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            int n = CarryScripts(old, contents);
            if (n > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(contents, path);
                tiles++;
                components += n;
                Debug.Log("Path Game: restored " + n + " component(s) on " + name + " from " + name + "_old.");
            }
            PrefabUtility.UnloadPrefabContents(contents);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: restored " + components + " component(s) on " + tiles + " prefab(s). " +
                  (tiles == 0 ? "Nothing needed restoring, or there are no Tile_X_old backups." : ""));
    }

    // Select a folder of OLD tile prefabs (ones that still have the dialogue scripts, for example pulled out of git history),
    // then run this. Every prefab in it is matched BY NAME to the one in Assets/Prefabs/Tiles, and its scripts and
    // colliders are copied across. Components the new tile already has are skipped, so it is safe to run twice.
    [MenuItem("Path Game/Copy Scripts From Old Prefab Folder (select the folder)")]
    static void CopyScriptsFromFolder()
    {
        string folder = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : "";
        if (string.IsNullOrEmpty(folder) || !AssetDatabase.IsValidFolder(folder))
        {
            Debug.LogWarning("Path Game: select the folder of old prefabs in the Project window first.");
            return;
        }

        int tiles = 0, components = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
        {
            string sourcePath = AssetDatabase.GUIDToAssetPath(guid);
            string name = Path.GetFileNameWithoutExtension(sourcePath);
            string targetPath = "Assets/Prefabs/Tiles/" + name + ".prefab";

            GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
            if (source == null || AssetDatabase.LoadAssetAtPath<GameObject>(targetPath) == null)
            {
                Debug.Log("Path Game: no tile called " + name + " in Assets/Prefabs/Tiles, skipped.");
                continue;
            }

            GameObject contents = PrefabUtility.LoadPrefabContents(targetPath);
            int n = CarryScripts(source, contents);
            if (n > 0)
            {
                PrefabUtility.SaveAsPrefabAsset(contents, targetPath);
                tiles++;
                components += n;
                Debug.Log("Path Game: copied " + n + " component(s) onto " + name + ".");
            }
            PrefabUtility.UnloadPrefabContents(contents);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Path Game: copied " + components + " component(s) onto " + tiles + " tile(s).");
    }

    // Puts the materials of the old tile on the new model, so the colours stay as they were.
    static void CopyMaterialsFrom(GameObject oldPrefab, GameObject target)
    {
        if (oldPrefab == null || target == null) return;

        Renderer[] olds = oldPrefab.GetComponentsInChildren<Renderer>(true);
        Renderer[] news = target.GetComponentsInChildren<Renderer>(true);
        if (olds.Length == 0 || news.Length == 0) return;

        for (int i = 0; i < news.Length; i++)
        {
            Material[] oldMats = olds[Mathf.Min(i, olds.Length - 1)].sharedMaterials;
            if (oldMats.Length == 0) continue;

            var mats = new Material[news[i].sharedMaterials.Length];
            for (int j = 0; j < mats.Length; j++) mats[j] = oldMats[Mathf.Min(j, oldMats.Length - 1)];
            news[i].sharedMaterials = mats;
        }
    }

    // Sets the Prefab field on the matching Tile Definition(s) (or the Grid's Blank Prefab) to the new prefab.
    static string LinkToNewPrefab(string prefabName, GameObject prefab)
    {
        if (prefab == null) return "";

        if (prefabName == "Tile_DomeBase")
        {
            GridManager grid = Object.FindObjectOfType<GridManager>();
            if (grid == null) return "No Grid in the open scene, so the Dome Base Prefab was not assigned.";

            var so = new SerializedObject(grid);
            so.FindProperty("domeBasePrefab").objectReferenceValue = prefab;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(grid.gameObject.scene);
            return "Assigned as the Grid's Dome Base Prefab (the tile under each dome).";
        }

        if (prefabName == "Tile_Blank")
        {
            GridManager grid = Object.FindObjectOfType<GridManager>();
            if (grid == null) return "No Grid in the open scene, so the Blank Prefab was not assigned.";

            var so = new SerializedObject(grid);
            so.FindProperty("blankPrefab").objectReferenceValue = prefab;
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(grid.gameObject.scene);
            return "Assigned as the Grid's Blank Prefab.";
        }

        foreach (var res in Resources)
        foreach (var shape in Shapes)
        {
            string name = "Tile_" + (res.prefix == "" ? "" : res.prefix + "_") + shape.letter;
            if (name != prefabName) continue;

            int count = 0;
            foreach (string guid in AssetDatabase.FindAssets("t:TileDefinition"))
            {
                var def = AssetDatabase.LoadAssetAtPath<TileDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                if (def == null || def.resource != res.resource || def.pathType != shape.shape) continue;

                def.prefab = prefab;
                EditorUtility.SetDirty(def);
                count++;
            }
            return count > 0 ? "Assigned to " + count + " Tile Definition(s)." : "WARNING: no Tile Definition found for " + res.name + " " + shape.name + " (run Path Game > Create 12 Tile Definitions).";
        }
        return "";
    }

    // Quick version for when the FBX files are already named like the prefabs (Tile_B_V, Tile_Blank...).
    // If they are not, use Path Game > Match Models To Tiles instead.
    [MenuItem("Path Game/Replace Tile Prefabs From Selected Models")]
    static void ReplaceTilePrefabs()
    {
        Object[] picked = Selection.GetFiltered(typeof(GameObject), SelectionMode.Assets);
        if (picked.Length == 0)
        {
            Debug.LogWarning("Path Game: select the new FBX files in the Project window first (all the tiles at once is fine).");
            return;
        }

        int done = 0;
        foreach (Object obj in picked)
            if (ReplaceOne(obj, Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(obj)))) done++;

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Path Game: " + done + " prefab(s) rebuilt or created. Next: run Path Game > Check Tile Prefabs to compare sizes.");
    }

    [MenuItem("Path Game/Match Models To Tiles...")]
    static void OpenModelMatcher()
    {
        TileModelMatcherWindow.Open();
    }

    static GameObject FindPrefab(string name)
    {
        foreach (string guid in AssetDatabase.FindAssets(name + " t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!path.EndsWith(".prefab")) continue; // skip FBX model files that share the name
            if (Path.GetFileNameWithoutExtension(path) == name)
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }
}

// A small window: pick which tile each imported model should become, so the FBX files never need renaming.
// It also handles ONE FBX that holds many tiles: every tile inside it gets its own row.
public class TileModelMatcherWindow : EditorWindow
{
    class Row
    {
        public GameObject model;   // the FBX asset
        public string nodePath;    // the tile inside it (null = the whole FBX is one tile)
        public string label;
        public int slot;           // 0 = skip
    }

    private readonly List<Row> rows = new List<Row>();
    private string[] slotNames;   // 0 = (skip), 1 = Tile_Blank, then the 12 tiles, then Tile_Dome
    private Vector2 scroll;
    private bool keepOldLook = true;
    private string status = "";

    public static void Open()
    {
        var window = GetWindow<TileModelMatcherWindow>("Match Models");
        window.minSize = new Vector2(470f, 320f);
        window.BuildSlots();
        window.LoadSelection();
        window.Show();
    }

    void OnEnable()
    {
        BuildSlots();
    }

    void BuildSlots()
    {
        var list = new List<string> { "(skip)", "Tile_Blank" };
        list.AddRange(PathGameTools.AllTilePrefabNames());
        list.Add("Tile_Dome");
        list.Add("Tile_DomeBase");
        slotNames = list.ToArray();
    }

    void LoadSelection()
    {
        if (slotNames == null) BuildSlots();
        rows.Clear();
        var taken = new HashSet<int>();

        // Collect the model files: the FBX itself, something inside it (a mesh or material), or a whole folder.
        var problems = new List<string>();
        var modelPaths = new List<string>();
        foreach (Object picked in Selection.objects)
        {
            if (picked == null) continue;
            string p = AssetDatabase.GetAssetPath(picked);
            if (string.IsNullOrEmpty(p)) continue;

            if (AssetDatabase.IsValidFolder(p))
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { p }))
                    AddModelPath(modelPaths, AssetDatabase.GUIDToAssetPath(guid));
            }
            else AddModelPath(modelPaths, p);
        }

        foreach (string path in modelPaths)
        {
            GameObject obj = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (obj == null) continue;

            // Look inside the FBX: if it holds several separate meshes, each one is its own tile.
            GameObject inst = null;
            try
            {
                inst = PrefabUtility.InstantiatePrefab(obj) as GameObject;
                if (inst == null)
                {
                    problems.Add(obj.name + ": Unity could not open this file as a model.");
                    continue;
                }

                var nodes = new List<Transform>();
                foreach (MeshFilter mf in inst.GetComponentsInChildren<MeshFilter>(true))
                    if (mf != null && mf.transform != inst.transform) nodes.Add(mf.transform);

                if (nodes.Count <= 1)
                {
                    AddRow(new Row { model = obj, nodePath = null, label = obj.name }, new[] { obj.name }, taken);
                }
                else
                {
                    foreach (Transform node in nodes)
                    {
                        var mf = node.GetComponent<MeshFilter>();
                        string meshName = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name : "";
                        string nodePath = AnimationUtility.CalculateTransformPath(node, inst.transform);
                        AddRow(new Row { model = obj, nodePath = nodePath, label = node.name }, new[] { node.name, meshName }, taken);
                    }
                }
            }
            catch (System.Exception e)
            {
                problems.Add(obj.name + ": " + e.GetType().Name + " - " + e.Message);
            }
            finally
            {
                if (inst != null) Object.DestroyImmediate(inst);
            }
        }

        if (problems.Count > 0) status = "Problem: " + string.Join(" | ", problems);
        else if (rows.Count > 0) status = "";
        else if (Selection.objects.Length == 0) status = "Nothing is selected. Click the FBX file in the Project window first, then click the button again.";
        else
        {
            var names = new List<string>();
            foreach (Object o in Selection.objects) if (o != null) names.Add(o.name + " (" + o.GetType().Name + ")");
            status = "No FBX model found in the selection. You have selected: " + string.Join(", ", names) +
                     ". Click the FBX file itself in the Project window (the file with the cube icon, e.g. Tile Assets).";
        }
        Repaint();
    }

    static void AddModelPath(List<string> list, string path)
    {
        if (AssetImporter.GetAtPath(path) is ModelImporter && !list.Contains(path)) list.Add(path);
    }

    // Picking something else in the Project window updates the list by itself.
    void OnSelectionChange()
    {
        LoadSelection();
    }

    void AddRow(Row row, string[] names, HashSet<int> taken)
    {
        int slot = Guess(names);

        // A second blank tile is most likely the one that goes under the domes.
        if (slot == 1 && taken.Contains(1)) slot = System.Array.IndexOf(slotNames, "Tile_DomeBase");

        if (slot > 0 && !taken.Add(slot)) slot = 0; // already given to another model: leave this one on skip
        row.slot = slot;
        rows.Add(row);
    }

    static string Normalize(string raw)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw.ToLowerInvariant()) if (char.IsLetterOrDigit(c)) sb.Append(c);
        return sb.ToString();
    }

    int Guess(string[] names)
    {
        foreach (string name in names)
        {
            if (string.IsNullOrEmpty(name)) continue;
            int slot = GuessOne(name);
            if (slot > 0) return slot;
        }
        return 0;
    }

    // Best guess from a name: an exact tile name, or words like "bio", "scrap", "ration", "straight", "curve", "cross", "blank", "dome".
    int GuessOne(string raw)
    {
        string n = Normalize(raw);

        for (int i = 1; i < slotNames.Length; i++)
            if (Normalize(slotNames[i]) == n) return i;

        if (n.Contains("dome")) return System.Array.IndexOf(slotNames, "Tile_Dome");
        if (n.Contains("blank") || n.Contains("empty")) return 1;

        string resource = n.Contains("bio") ? "B_" : n.Contains("scrap") ? "S_" : n.Contains("ration") ? "R_" : "";

        string shape = "";
        if (n.Contains("straigh")) shape = "S";   // also catches a typo like "Straigh"
        else if (n.Contains("curve") || n.Contains("corner") || n.Contains("bend") || n.Contains("turn")) shape = "V";
        else if (n.Contains("cross") || n.Contains("junction") || n.Contains("intersection")) shape = "C";
        if (shape == "") return 0;

        return Mathf.Max(0, System.Array.IndexOf(slotNames, "Tile_" + resource + shape));
    }

    void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "1. Select the new FBX file(s) in the Project window. One FBX that holds all the tiles is fine.\n" +
            "2. Click 'Use current selection'.\n" +
            "3. Check what each model will become (guessed from its name), fix any that are wrong, then Apply.",
            MessageType.Info);

        if (GUILayout.Button("Use current selection")) LoadSelection();

        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Warning);

        keepOldLook = EditorGUILayout.ToggleLeft(
            "Keep the old colours (copy the old tile's materials onto the new model)", keepOldLook);

        EditorGUILayout.Space();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        var used = new Dictionary<int, int>();
        foreach (Row row in rows)
            if (row.slot > 0) used[row.slot] = used.ContainsKey(row.slot) ? used[row.slot] + 1 : 1;

        bool conflict = false;
        foreach (Row row in rows)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(row.label, GUILayout.MinWidth(150f));
            GUILayout.Label("becomes", GUILayout.Width(52f));
            row.slot = EditorGUILayout.Popup(row.slot, slotNames, GUILayout.Width(120f));

            if (row.slot > 0 && used[row.slot] > 1)
            {
                conflict = true;
                GUILayout.Label("used twice!", GUILayout.Width(70f));
            }
            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndScrollView();

        // Which tiles still have no model.
        var missing = new List<string>();
        for (int i = 1; i < slotNames.Length; i++)
            if (!used.ContainsKey(i)) missing.Add(slotNames[i]);
        if (rows.Count > 0 && missing.Count > 0)
            EditorGUILayout.HelpBox("No model chosen for: " + string.Join(", ", missing) + "\n(They keep their old model.)", MessageType.None);

        if (conflict) EditorGUILayout.HelpBox("Two models are set to become the same tile. Change one of them (or set it to skip).", MessageType.Warning);

        EditorGUI.BeginDisabledGroup(conflict || rows.Count == 0);
        if (GUILayout.Button("Apply", GUILayout.Height(28f)))
        {
            int done = 0;
            foreach (Row row in rows)
                if (row.slot > 0 && PathGameTools.ReplaceOne(row.model, slotNames[row.slot], row.nodePath, keepOldLook)) done++;

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("Path Game: " + done + " tile prefab(s) rebuilt or created. Next: run Path Game > Check Tile Prefabs to compare sizes.");
        }
        EditorGUI.EndDisabledGroup();
    }
}
#endif