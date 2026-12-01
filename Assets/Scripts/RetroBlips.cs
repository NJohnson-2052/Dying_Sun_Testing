using UnityEngine;

// Makes old-school talking blips out of pure code, so no sound files are needed.
// The Dialogue Manager uses these automatically when a character has no blip clips of their own.
public static class RetroBlip
{
    public enum Wave
    {
        Square,    // the classic harsh 8-bit voice
        Pulse,     // thinner and more nasal
        Triangle,  // soft and round, like a flute
        Noise      // a breathy, whispery "ssh" voice
    }

    // Builds a few blips at slightly different notes, so the talking doesn't sound like one repeated beep.
    // The pitch setting on each character then shifts these up or down to give every character their own voice.
    public static AudioClip[] CreateSet(Wave wave, float baseFrequency, float length)
    {
        float[] notes = { 1f, 1.122f, 1.26f, 1.498f };   // four notes of a simple scale
        var clips = new AudioClip[notes.Length];
        for (int i = 0; i < notes.Length; i++)
            clips[i] = Create(wave, baseFrequency * notes[i], length);
        return clips;
    }

    public static AudioClip Create(Wave wave, float frequency, float length, int sampleRate = 22050)
    {
        int samples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * length));
        var data = new float[samples];

        float phase = 0f;
        int attackSamples = Mathf.Max(1, Mathf.RoundToInt(sampleRate * 0.003f)); // a tiny fade-in so it doesn't click

        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)samples;
            float envelope = Mathf.Clamp01(i / (float)attackSamples) * (1f - t); // quick start, fades to silence

            phase += frequency / sampleRate;
            phase -= Mathf.Floor(phase);

            float value;
            switch (wave)
            {
                case Wave.Pulse:    value = phase < 0.25f ? 1f : -1f; break;
                case Wave.Triangle: value = 4f * Mathf.Abs(phase - 0.5f) - 1f; break;
                case Wave.Noise:    value = Random.value * 2f - 1f; break;
                default:            value = phase < 0.5f ? 1f : -1f; break;   // Square
            }

            data[i] = value * envelope * 0.3f; // kept quiet because square waves are loud
        }

        AudioClip clip = AudioClip.Create("RetroBlip", samples, 1, sampleRate, false);
        clip.SetData(data, 0);
        return clip;
    }
}