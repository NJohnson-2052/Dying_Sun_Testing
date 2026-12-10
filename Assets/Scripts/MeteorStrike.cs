using System;
using System.Collections.Generic;
using UnityEngine;

// One meteor: it falls onto a cell, throws up debris and then either crumbles the tile there or spins it round.
// The Meteor disaster creates these. You don't add this to anything yourself.
public class MeteorStrike : MonoBehaviour
{
    public enum Effect { Crumble, Spin }

    // What happens to the tile the meteor hits. (The Meteor disaster fills these in.)
    public GameObject tile;
    public Effect effect = Effect.Crumble;
    public Vector3 toPosition;
    public Quaternion toRotation = Quaternion.identity;
    public Action onImpact;

    private Vector3 target, start;
    private float size = 2f;
    private float delay;
    private float timer;
    private const float FallTime = 0.45f;
    private const float EffectTime = 0.4f;
    private const float DebrisTime = 0.9f;

    private bool impacted;
    private float sinceImpact;
    private GameObject rock;

    private Vector3 tileStartPos, tileStartScale;
    private Quaternion tileStartRot;

    private class Piece { public Transform t; public Vector3 vel; public Vector3 spin; public Vector3 scale; }
    private readonly List<Piece> debris = new List<Piece>();

    // Starts a meteor that lands on `target` after `delay` seconds.
    public static MeteorStrike Launch(Vector3 target, float cellSize, float delay)
    {
        var go = new GameObject("Meteor");
        var m = go.AddComponent<MeteorStrike>();
        m.target = target;
        m.size = Mathf.Max(0.5f, cellSize);
        m.delay = delay;
        m.start = target + new Vector3(1.6f, 6.5f, 1.0f) * m.size;
        return m;
    }

    static Material FlatMaterial(Color color)
    {
        var m = new Material(Shader.Find("Sprites/Default"));
        m.color = color;
        return m;
    }

    static GameObject Ball(PrimitiveType type, Transform parent, Color color, Vector3 scale)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        Destroy(g.GetComponent<Collider>()); // never block mouse clicks
        g.transform.SetParent(parent, false);
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().material = FlatMaterial(color);
        return g;
    }

    void CreateRock()
    {
        rock = Ball(PrimitiveType.Sphere, transform, new Color(1f, 0.55f, 0.12f), Vector3.one * size * 0.45f);
        Ball(PrimitiveType.Sphere, rock.transform, new Color(1f, 0.4f, 0.05f, 0.30f), Vector3.one * 2.2f); // glow around it
        rock.transform.position = start;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        timer += dt;

        if (!impacted)
        {
            if (timer < delay) return;
            if (rock == null) CreateRock();

            float p = Mathf.Clamp01((timer - delay) / FallTime);
            rock.transform.position = Vector3.Lerp(start, target + Vector3.up * 0.1f, p * p);
            if (p >= 1f) Impact();
            return;
        }

        sinceImpact += dt;
        UpdateTile();
        UpdateDebris(dt);

        if (sinceImpact >= DebrisTime) Destroy(gameObject);
    }

    void Impact()
    {
        impacted = true;
        if (rock != null) Destroy(rock);

        if (onImpact != null) onImpact();
        CameraThump.Thump(0.22f, 0.28f);
        GameSfx.Play(GameSfx.Sound.TileLand);

        if (tile != null)
        {
            tileStartPos = tile.transform.position;
            tileStartRot = tile.transform.rotation;
            tileStartScale = tile.transform.localScale;
        }

        // A burst of debris: dark rock and glowing embers.
        for (int i = 0; i < 12; i++)
        {
            bool ember = i % 3 == 0;
            Color col = ember ? new Color(1f, 0.6f, 0.15f) : new Color(0.22f, 0.15f, 0.12f);
            float s = size * UnityEngine.Random.Range(0.08f, 0.18f);
            GameObject piece = Ball(PrimitiveType.Cube, transform, col, Vector3.one * s);
            piece.transform.position = target + Vector3.up * 0.15f;

            Vector2 flat = UnityEngine.Random.insideUnitCircle.normalized * UnityEngine.Random.Range(0.8f, 2.4f) * size;
            debris.Add(new Piece
            {
                t = piece.transform,
                vel = new Vector3(flat.x, UnityEngine.Random.Range(2.5f, 5f) * size * 0.6f, flat.y),
                spin = UnityEngine.Random.insideUnitSphere * 540f,
                scale = Vector3.one * s
            });
        }
    }

    void UpdateTile()
    {
        if (tile == null) return;

        float k = Mathf.Clamp01(sinceImpact / EffectTime);
        Transform t = tile.transform;

        if (effect == Effect.Crumble)
        {
            float shake = (1f - k) * 0.04f * size;
            t.position = tileStartPos + Vector3.down * 0.6f * size * k * k +
                         new Vector3(UnityEngine.Random.Range(-shake, shake), 0f, UnityEngine.Random.Range(-shake, shake));
            t.localScale = tileStartScale * Mathf.Max(0.001f, 1f - k * k);
            if (k >= 1f) { Destroy(tile); tile = null; }
        }
        else
        {
            // Spin to the new direction with a little hop and overshoot.
            float over = 1f + 1.2f * Mathf.Pow(k - 1f, 3f) + 0.2f * Mathf.Pow(k - 1f, 2f); // eases out past 1 and settles
            t.rotation = Quaternion.SlerpUnclamped(tileStartRot, toRotation, Mathf.Clamp(over, 0f, 1.15f));
            t.position = Vector3.Lerp(tileStartPos, toPosition, k) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.35f * size;
            if (k >= 1f)
            {
                t.SetPositionAndRotation(toPosition, toRotation);
                tile = null;
            }
        }
    }

    void UpdateDebris(float dt)
    {
        float life = Mathf.Clamp01(sinceImpact / DebrisTime);
        foreach (Piece p in debris)
        {
            if (p.t == null) continue;
            p.vel += Vector3.down * 9f * size * dt;
            p.t.position += p.vel * dt;
            p.t.Rotate(p.spin * dt);
            p.t.localScale = p.scale * Mathf.Max(0f, 1f - life * life);
        }
    }
}