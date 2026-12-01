using UnityEngine;

// Little 8-bit sound effects made in code, so no sound files are needed.
//   TileLand  - a crunchy, pixelated crush when a tile lands on the board
//   DomeFound - a quick sparkly chiptune blip when a hidden dome is discovered
//   DomeEnter - a chiptune arpeggio when the player steps into a dome
//
// This creates itself the first time a sound is played, so there is nothing to set up.
// To change the settings or use your own sound files, add this component to any object in the scene
// (for example an empty object called "Sfx"). If a clip slot is filled, it is used instead of the generated sound.
public class GameSfx : MonoBehaviour
{
    public enum Sound { TileLand, DomeFound, DomeEnter }

    [Range(0f, 1f)] public float volume = 0.8f;

    [Header("Tile landing (generated crush)")]
    [Range(0f, 1f)] public float landVolume = 1f;
    [Tooltip("Each landing is shifted up or down a little so it doesn't sound identical every time.")]
    [Range(0f, 0.4f)] public float landPitchVariation = 0.12f;
    [Tooltip("Lower = grittier and more pixelated. 2 is very crunchy, 8 is mild.")]
    [Range(2, 8)] public int landCrushBits = 3;
    [Tooltip("Higher = more crackly and low-resolution.")]
    [Range(1, 8)] public int landDownsample = 4;

    [Header("Dome sounds")]
    [Range(0f, 1f)] public float domeFoundVolume = 0.7f;
    [Range(0f, 1f)] public float domeEnterVolume = 0.8f;

    [Header("Optional: your own sound files (replace the generated ones)")]
    public AudioClip tileLandClip;
    public AudioClip domeFoundClip;
    public AudioClip domeEnterClip;

    private static GameSfx instance;
    private AudioSource[] sources;
    private int next;

    // Call this from anywhere: GameSfx.Play(GameSfx.Sound.TileLand);
    public static void Play(Sound sound)
    {
        if (instance == null) instance = FindObjectOfType<GameSfx>();
        if (instance == null)
        {
            var go = new GameObject("GameSfx");
            instance = go.AddComponent<GameSfx>();
        }
        instance.PlayInternal(sound);
    }

    void Awake()
    {
        if (instance == null) instance = this;

        sources = new AudioSource[4]; // a few speakers, so quick sounds don't cut each other off
        for (int i = 0; i < sources.Length; i++)
        {
            sources[i] = gameObject.AddComponent<AudioSource>();
            sources[i].playOnAwake = false;
            sources[i].spatialBlend = 0f;
        }

        if (tileLandClip == null) tileLandClip = MakeCrush();
        if (domeFoundClip == null) domeFoundClip = MakeArpeggio(new[] { 783.99f, 1046.5f, 1318.5f }, 0.06f, 0.25f, 0.1f);
        if (domeEnterClip == null) domeEnterClip = MakeArpeggio(new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.07f, 0.5f, 0.14f);
    }

    void PlayInternal(Sound sound)
    {
        AudioClip clip;
        float vol;
        float pitch = 1f;

        switch (sound)
        {
            case Sound.TileLand:
                clip = tileLandClip; vol = landVolume;
                pitch = 1f + Random.Range(-landPitchVariation, landPitchVariation);
                break;
            case Sound.DomeFound: clip = domeFoundClip; vol = domeFoundVolume; break;
            default: clip = domeEnterClip; vol = domeEnterVolume; break;
        }
        if (clip == null) return;

        AudioSource src = sources[next];
        next = (next + 1) % sources.Length;
        src.pitch = pitch;
        src.PlayOneShot(clip, vol * volume);
    }

    // ---------- Generated sounds ----------

    // A crunchy thud: noise + a falling square wave, squashed down to a few bits and a low sample rate.
    AudioClip MakeCrush()
    {
        const int rate = 22050;
        int samples = Mathf.RoundToInt(rate * 0.2f);
        var data = new float[samples];

        float phase = 0f;
        float held = 0f;
        int hold = Mathf.Max(1, landDownsample);
        float levels = Mathf.Pow(2f, Mathf.Clamp(landCrushBits, 2, 8)) / 2f;

        for (int i = 0; i < samples; i++)
        {
            float n = i / (float)samples; // 0 -> 1 across the sound

            float noise = (Random.value * 2f - 1f) * Mathf.Exp(-n * 9f);               // the crunch
            phase += Mathf.Lerp(190f, 45f, n) / rate;                                    // the thud sinks in pitch
            float thud = (Mathf.Repeat(phase, 1f) < 0.5f ? 1f : -1f) * Mathf.Exp(-n * 5f);

            float v = noise * 0.6f + thud * 0.5f;

            if (i % hold == 0) held = v;                                                 // low sample rate
            v = Mathf.Round(held * levels) / levels;                                     // few bits

            float attack = Mathf.Clamp01(i / 40f);                                       // no click at the start
            data[i] = Mathf.Clamp(v * 0.55f * attack, -1f, 1f);
        }

        AudioClip clip = AudioClip.Create("TileCrush", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    // A run of square/pulse notes, like an old console jingle.
    AudioClip MakeArpeggio(float[] notes, float noteLength, float duty, float tail)
    {
        const int rate = 22050;
        float total = noteLength * notes.Length + tail;
        int samples = Mathf.RoundToInt(rate * total);
        var data = new float[samples];

        float phase = 0f;
        for (int i = 0; i < samples; i++)
        {
            float time = i / (float)rate;
            int index = Mathf.Min(notes.Length - 1, (int)(time / noteLength));
            bool last = index == notes.Length - 1;

            float into = time - index * noteLength;                          // seconds into this note
            float span = last ? noteLength + tail : noteLength;              // the last note rings out
            float k = Mathf.Clamp01(into / span);

            float envelope = Mathf.Clamp01(into / 0.003f) * (1f - k * 0.85f);

            phase += notes[index] / rate;
            float wave = Mathf.Repeat(phase, 1f) < duty ? 1f : -1f;

            data[i] = wave * envelope * 0.3f;
        }

        AudioClip clip = AudioClip.Create("ChipArp", samples, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}