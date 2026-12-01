using System.Collections.Generic;
using System.Collections;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

// One voice per speaker. Add one to the Dialogue Manager's "Voices" list for each name that talks.
[System.Serializable]
public class DialogueVoice
{
    [Tooltip("Must match the name shown in the Name slot (not case sensitive). Example: Werm")]
    public string characterName;

    [Header("Generated retro voice (used when Custom Blips is empty)")]
    public RetroBlip.Wave wave = RetroBlip.Wave.Square;
    [Tooltip("Base note in Hz. About 250 is deep, 500 is normal, 800 is squeaky.")]
    [Range(100f, 1500f)] public float baseFrequency = 500f;
    [Tooltip("How long each blip lasts, in seconds.")]
    [Range(0.02f, 0.2f)] public float blipLength = 0.05f;

    [Header("Playback")]
    [Tooltip("1 = normal. Lower is deeper, higher is squeakier.")]
    [Range(0.5f, 2f)] public float pitch = 1f;
    [Tooltip("How much the pitch wobbles on each blip.")]
    [Range(0f, 0.5f)] public float pitchVariation = 0.1f;
    [Range(0f, 1f)] public float volume = 1f;

    [Header("Optional")]
    [Tooltip("Your own sound files. If you fill this, they are used instead of the generated blips.")]
    public AudioClip[] customBlips;

    [System.NonSerialized] public AudioClip[] generated;
}

public class DialogueManager : MonoBehaviour
{

    public static DialogueManager Instance;

    public Image characterIcon;
    public TextMeshProUGUI characterName;
    public TextMeshProUGUI dialogueArea;

    private Queue<DialogueLine> lines = new Queue<DialogueLine>();

    public bool isDialogueActive = false;
    public float typingSpeed = 0.2f;
    public Animator animator;

    [Header("Sound")]
    [Tooltip("The speaker that plays all dialogue sounds. Leave empty and one is added automatically.")]
    public AudioSource voiceSource;

    [Tooltip("Play one blip every this many letters. 1 = every letter, 2 = every other letter. Spaces and punctuation stay quiet.")]
    [Min(1)] public int lettersPerBlip = 2;

    [Header("Voices (one per speaker, matched by the name in the Name slot)")]
    public List<DialogueVoice> voices = new List<DialogueVoice>();

    [Header("Anyone without a voice entry")]
    [Tooltip("Generate old-school blips for speakers that have no entry in Voices and no clips of their own.")]
    public bool useRetroBlipsForOthers = true;
    public RetroBlip.Wave otherWave = RetroBlip.Wave.Square;
    [Range(100f, 1500f)] public float otherFrequency = 500f;
    [Tooltip("Optional sound files for speakers without a voice entry.")]
    public AudioClip[] defaultBlips;

    [Header("Extra sounds (optional)")]
    [Tooltip("Plays each time a new line of dialogue starts.")]
    public AudioClip lineStartSound;

    [Tooltip("Plays when the dialogue box closes.")]
    public AudioClip endSound;

    private AudioClip[] otherGenerated;

    void Start()
    {
        if (Instance == null)
        {
            Instance = this;
        }

        // No speaker assigned? Add one so the sounds just work.
        if (voiceSource == null)
        {
            voiceSource = gameObject.AddComponent<AudioSource>();
            voiceSource.playOnAwake = false;
            voiceSource.spatialBlend = 0f; // 2D: the same volume wherever the camera is
        }
    }

    public void StartDialogue(Dialogue dialogue)
    {
        isDialogueActive = true;

        animator.Play("show");
        //inputManagerName.inputName.disable(); Or Enable if there is no input manager already.

        if (lines != null)
        {
            lines.Clear();
        }

        foreach (DialogueLine dialogueLine in dialogue.dialogueLines)
        {
            lines.Enqueue(dialogueLine);
        }

        DisplayNextDialogueLine();
    }

    public void DisplayNextDialogueLine()
    {
        if (lines.Count == 0)
        {
            EndDialogue();
            return;
        }

        DialogueLine currentLine = lines.Dequeue();

        characterIcon.sprite = currentLine.character.icon;
        characterName.text = currentLine.character.name;

        if (lineStartSound != null && voiceSource != null)
        {
            voiceSource.pitch = 1f;
            voiceSource.PlayOneShot(lineStartSound);
        }

        StopAllCoroutines();

        StartCoroutine(TypeSentence(currentLine));
    }

    IEnumerator TypeSentence(DialogueLine dialogueLine)
    {
        dialogueArea.text = "";
        int letterCount = 0;

        foreach (char letter in dialogueLine.line.ToCharArray())
        {
            dialogueArea.text += letter;

            // Only letters and numbers make a sound, so spaces and punctuation stay quiet.
            if (char.IsLetterOrDigit(letter))
            {
                if (letterCount % Mathf.Max(1, lettersPerBlip) == 0) PlayBlip(dialogueLine.character);
                letterCount++;
            }

            yield return new WaitForSeconds(typingSpeed);
        }
    }

    // Finds the voice entry whose name matches the speaker (ignores case and extra spaces).
    DialogueVoice FindVoice(string speaker)
    {
        if (string.IsNullOrEmpty(speaker)) return null;
        string wanted = speaker.Trim();

        for (int i = 0; i < voices.Count; i++)
        {
            DialogueVoice v = voices[i];
            if (v != null && !string.IsNullOrEmpty(v.characterName) &&
                string.Equals(v.characterName.Trim(), wanted, System.StringComparison.OrdinalIgnoreCase))
                return v;
        }
        return null;
    }

    // One little "talking" sound for the current speaker.
    void PlayBlip(DialogueCharacter character)
    {
        if (voiceSource == null || character == null) return;

        AudioClip[] pool = null;
        float pitch = 1f, variation = 0f, volume = 1f;

        DialogueVoice voice = FindVoice(character.name);
        if (voice != null)
        {
            if (voice.customBlips != null && voice.customBlips.Length > 0)
            {
                pool = voice.customBlips;
            }
            else
            {
                if (voice.generated == null)
                    voice.generated = RetroBlip.CreateSet(voice.wave, voice.baseFrequency, voice.blipLength);
                pool = voice.generated;
            }
            pitch = voice.pitch;
            variation = voice.pitchVariation;
            volume = voice.volume;
        }
        else
        {
            // No voice entry: use the character's own clips, then the default clips, then generated blips.
            if (character.voiceBlips != null && character.voiceBlips.Length > 0) pool = character.voiceBlips;
            else if (defaultBlips != null && defaultBlips.Length > 0) pool = defaultBlips;
            else if (useRetroBlipsForOthers)
            {
                if (otherGenerated == null)
                    otherGenerated = RetroBlip.CreateSet(otherWave, otherFrequency, 0.05f);
                pool = otherGenerated;
            }

            pitch = character.pitch;
            variation = character.pitchVariation;
            volume = character.volume;
        }

        if (pool == null || pool.Length == 0) return;

        AudioClip clip = pool[Random.Range(0, pool.Length)];
        if (clip == null) return;

        voiceSource.pitch = pitch + Random.Range(-variation, variation);
        voiceSource.PlayOneShot(clip, volume);
    }

    void EndDialogue()
    {
        isDialogueActive = false;
        animator.Play("hide");

        if (endSound != null && voiceSource != null)
        {
            voiceSource.pitch = 1f;
            voiceSource.PlayOneShot(endSound);
        }
        //inputManagerName.inputName.enable(); Or disable if there is no input manager already
    }

}