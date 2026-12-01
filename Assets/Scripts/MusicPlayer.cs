using UnityEngine;

// Background music that follows the run. Drag mp3s into the slots, nothing else to set up.
//
//   Main Tracks       - plays while exploring. With two or more it plays them one after another (or shuffled).
//   All Domes Track   - optional: takes over once every dome has been visited
//   Cellar Track      - optional: takes over once the Cellar has been visited (the run home)
//   Win Track         - optional: plays when the run is complete
//   Game Over Track   - optional: plays on Game Over
//   Dialogue Track    - optional: plays while a dialogue box is open. When the dialogue ends, the
//                       music you interrupted carries on from where it stopped.
//
// A slot you leave empty just keeps the current music going. Changes crossfade smoothly.
// The music gets quieter while dialogue is on screen. Press M in game to mute.
//
// Setup: Path Game > Add Music To Scene, then drag your clips into the new "Music" object.
public class MusicPlayer : MonoBehaviour
{
    [SerializeField] private PlayerController player;
    [SerializeField] private GridManager grid;

    [Header("Tracks")]
    public AudioClip[] mainTracks;
    public AudioClip allDomesTrack;
    public AudioClip cellarTrack;
    public AudioClip winTrack;
    public AudioClip gameOverTrack;

    [Tooltip("Plays while a dialogue box is open. The normal music pauses and picks up again afterwards. Leave empty to just turn the normal music down instead.")]
    public AudioClip dialogueTrack;

    [Header("Sound")]
    [Range(0f, 1f)] public float volume = 0.5f;

    [Tooltip("Seconds it takes to crossfade from one track to the next.")]
    [Min(0.1f)] public float fadeTime = 1.5f;

    [Tooltip("With several Main Tracks: pick them in random order instead of one after another.")]
    public bool shuffle = false;

    [Tooltip("The music drops to this fraction of its volume while someone is talking. 1 = no change.")]
    [Range(0f, 1f)] public float volumeWhileTalking = 0.4f;

    [Tooltip("Press this key in game to mute or unmute the music.")]
    public KeyCode muteKey = KeyCode.M;

    public bool playOnStart = true;

    private enum Stage { Explore, AllDomes, Cellar, Win, Fail }

    private readonly AudioSource[] sources = new AudioSource[2];
    private readonly float[] weight = new float[2];
    private int active;
    private Stage stage = (Stage)(-1);
    private int lastTrack = -1;
    private bool muted;
    private bool inDialogue;
    private int resumeIndex = -1; // the speaker holding the music that dialogue interrupted
    private float master = 1f;

    void Awake()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (grid == null) grid = FindObjectOfType<GridManager>();

        for (int i = 0; i < 2; i++)
        {
            sources[i] = gameObject.AddComponent<AudioSource>();
            sources[i].playOnAwake = false;
            sources[i].spatialBlend = 0f; // 2D: same volume everywhere
            sources[i].volume = 0f;
        }
    }

    void Start()
    {
        if (playOnStart) ChangeStage(Choose());
    }

    Stage Choose()
    {
        if (player == null) return Stage.Explore;
        if (player.GameOver) return Stage.Fail;
        if (player.HasWon) return Stage.Win;
        if (player.CellarFound) return Stage.Cellar;
        if (grid != null && grid.Goals.Count > 0 && player.GoalsVisited >= grid.Goals.Count) return Stage.AllDomes;
        return Stage.Explore;
    }

    void Update()
    {
        if (Input.GetKeyDown(muteKey)) muted = !muted;

        bool talking = DialogueManager.Instance != null && DialogueManager.Instance.isDialogueActive;
        UpdateDialogueMusic(talking);

        if (playOnStart && !inDialogue)
        {
            Stage wanted = Choose();
            if (wanted != stage)
            {
                ChangeStage(wanted);
            }
            else if (stage == Stage.Explore && mainTracks != null && mainTracks.Length > 1)
            {
                // The current track ran out: on to the next one.
                AudioSource now = sources[active];
                if (now.clip != null && !now.isPlaying) Play(PickMain(), false);
            }
        }

        // Volume: duck while talking, mute on request, crossfade between the two speakers.
        bool duck = talking && dialogueTrack == null; // with a dialogue track there is nothing to turn down
        float masterTarget = muted ? 0f : (duck ? volumeWhileTalking : 1f);
        master = Mathf.MoveTowards(master, masterTarget, Time.unscaledDeltaTime * 2f);

        float step = Time.unscaledDeltaTime / Mathf.Max(0.1f, fadeTime);
        for (int i = 0; i < 2; i++)
        {
            weight[i] = Mathf.MoveTowards(weight[i], i == active ? 1f : 0f, step);
            sources[i].volume = weight[i] * master * volume;
            if (i != active && weight[i] <= 0f && sources[i].isPlaying)
            {
                if (inDialogue && i == resumeIndex) sources[i].Pause(); // keep its place for after the dialogue
                else sources[i].Stop();
            }
        }
    }

    // Swaps to the dialogue track when a conversation opens, and back to the interrupted music when it closes.
    void UpdateDialogueMusic(bool talking)
    {
        if (dialogueTrack == null) return;

        if (talking && !inDialogue)
        {
            inDialogue = true;
            resumeIndex = sources[active].clip != null ? active : -1;
            Play(dialogueTrack, false);
        }
        else if (!talking && inDialogue)
        {
            inDialogue = false;
            if (resumeIndex >= 0 && sources[resumeIndex].clip != null)
            {
                active = resumeIndex;
                sources[resumeIndex].UnPause();
            }
            resumeIndex = -1;
        }
    }

    void ChangeStage(Stage next)
    {
        stage = next;

        AudioClip clip = null;
        switch (next)
        {
            case Stage.Explore: clip = PickMain(); break;
            case Stage.AllDomes: clip = allDomesTrack != null ? allDomesTrack : null; break;
            case Stage.Cellar: clip = cellarTrack != null ? cellarTrack : allDomesTrack; break;
            case Stage.Win: clip = winTrack; break;
            case Stage.Fail: clip = gameOverTrack; break;
        }

        // An empty slot keeps whatever is playing. (Starting out with nothing playing? Fall back to the main music.)
        if (clip == null && sources[active].clip == null) clip = PickMain();
        if (clip == null) return;

        Play(clip, next == Stage.Explore && mainTracks != null && mainTracks.Length > 1);
    }

    // Starts a clip on the idle speaker and fades it in while the other one fades out.
    void Play(AudioClip clip, bool playsThrough)
    {
        if (clip == null) return;

        AudioSource now = sources[active];
        if (now.clip == clip && now.isPlaying)
        {
            now.loop = !playsThrough;
            return; // already playing it
        }

        active = 1 - active;
        AudioSource src = sources[active];
        src.clip = clip;
        src.loop = !playsThrough; // several main tracks: let each one finish, then the next begins
        weight[active] = 0f;
        src.volume = 0f;
        src.Play();
    }

    AudioClip PickMain()
    {
        if (mainTracks == null || mainTracks.Length == 0) return null;
        if (mainTracks.Length == 1) { lastTrack = 0; return mainTracks[0]; }

        int index;
        if (shuffle)
        {
            do { index = Random.Range(0, mainTracks.Length); } while (index == lastTrack);
        }
        else
        {
            index = (lastTrack + 1) % mainTracks.Length;
        }

        lastTrack = index;
        return mainTracks[index];
    }
}