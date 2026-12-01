using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Plays the model's animation clips to match what the player is doing. No Animator Controller needed:
// just drag the clips into the slots below. Any slot you leave empty is simply skipped.
//
//   Idle     - standing still
//   Walk     - while walking along the path
//   Collect  - plays once when the player picks up a resource
//   Win      - plays when the run is complete (back at the ship after the Cellar)
//   Fail     - plays on Game Over
//
// Put this on the Player (the object with Player Controller). It finds the model's Animator by itself.
public class PlayerAnimator : MonoBehaviour
{
    [SerializeField] private PlayerController player;

    [Tooltip("The Animator on the model. Leave empty to find it automatically on the model child.")]
    [SerializeField] private Animator animator;

    [Header("Clips (expand the FBX in the Project window and drag them in)")]
    [SerializeField] private AnimationClip idle;
    [SerializeField] private AnimationClip walk;
    [SerializeField] private AnimationClip collect;
    [SerializeField] private AnimationClip win;
    [SerializeField] private AnimationClip fail;

    [Header("Feel")]
    [Tooltip("How long it takes to blend from one animation to the next, in seconds.")]
    [Min(0f)] [SerializeField] private float blendTime = 0.2f;

    [Tooltip("Plays the walk animation faster (above 1) or slower (below 1).")]
    [Min(0.1f)] [SerializeField] private float walkSpeed = 1f;

    [Tooltip("On: picking something up while walking briefly plays the Collect clip. Off: Collect only plays when standing still.")]
    [SerializeField] private bool collectWhileWalking = true;

    private enum State { Idle = 0, Walk = 1, Collect = 2, Win = 3, Fail = 4 }
    private const int StateCount = 5;

    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private readonly AnimationClipPlayable[] playables = new AnimationClipPlayable[StateCount];
    private readonly AnimationClip[] clips = new AnimationClip[StateCount];
    private readonly bool[] exists = new bool[StateCount];
    private readonly float[] weights = new float[StateCount];

    private int current = -1;
    private int lastTotal = -1; // -1 = take a fresh reading before comparing
    private float collectUntil;

    void Awake()
    {
        if (player == null) player = GetComponent<PlayerController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();

        if (animator == null)
        {
            Debug.LogWarning("PlayerAnimator: no Animator found on the model. On the FBX, open the Rig tab, set Animation Type to Generic (or Humanoid), and click Apply.");
            enabled = false;
            return;
        }

        animator.applyRootMotion = false; // the game moves the player, not the animation

        clips[(int)State.Idle] = idle;
        clips[(int)State.Walk] = walk;
        clips[(int)State.Collect] = collect;
        clips[(int)State.Win] = win;
        clips[(int)State.Fail] = fail;

        graph = PlayableGraph.Create("PlayerAnimator");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        mixer = AnimationMixerPlayable.Create(graph, StateCount);
        AnimationPlayableOutput output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        output.SetSourcePlayable(mixer);

        for (int i = 0; i < StateCount; i++)
        {
            if (clips[i] == null) continue;

            playables[i] = AnimationClipPlayable.Create(graph, clips[i]);
            exists[i] = true;
            graph.Connect(playables[i], 0, mixer, i);
            mixer.SetInputWeight(i, 0f);
        }

        if (exists[(int)State.Walk]) playables[(int)State.Walk].SetSpeed(walkSpeed);

        graph.Play();

        // A quick report in the Console so it's obvious what is and isn't set up.
        Debug.Log("PlayerAnimator ready on '" + animator.name + "'. Clips assigned: " +
                  "Idle " + (exists[0] ? "yes" : "NO") + ", Walk " + (exists[1] ? "yes" : "NO") +
                  ", Collect " + (exists[2] ? "yes" : "NO") + ", Win " + (exists[3] ? "yes" : "NO") +
                  ", Fail " + (exists[4] ? "yes" : "NO") +
                  ". Avatar: " + (animator.avatar != null ? animator.avatar.name : "NONE (set the FBX Rig tab to Generic or Humanoid)"));

        if (!exists[(int)State.Idle])
            Debug.LogWarning("PlayerAnimator: the Idle slot is empty, so the model will stay in its T-pose while standing still.");
    }

    void OnEnable()
    {
        if (player != null) player.WasReset += OnReset;
    }

    void OnDisable()
    {
        if (player != null) player.WasReset -= OnReset;
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

    void OnReset()
    {
        collectUntil = 0f;
        lastTotal = -1;
    }

    void Update()
    {
        if (!graph.IsValid() || player == null) return;

        // Picked something up? (the total went up)
        int total = player.TotalResources;
        if (lastTotal < 0) lastTotal = total; // starting resources aren't a pickup
        if (total > lastTotal && exists[(int)State.Collect] && (collectWhileWalking || !player.IsMoving))
        {
            collectUntil = Time.time + clips[(int)State.Collect].length;
            playables[(int)State.Collect].SetTime(0);
        }
        lastTotal = total;

        // Which animation should be playing now?
        int target = Resolve(Choose());
        if (target != current)
        {
            // One-shot clips start from the beginning every time.
            if (target == (int)State.Collect || target == (int)State.Win || target == (int)State.Fail)
                playables[target].SetTime(0);
            current = target;
        }

        // Blend towards the chosen animation.
        float step = blendTime > 0f ? Time.deltaTime / blendTime : 1f;
        for (int i = 0; i < StateCount; i++)
        {
            if (!exists[i]) continue;
            weights[i] = Mathf.MoveTowards(weights[i], i == current ? 1f : 0f, step);
            mixer.SetInputWeight(i, weights[i]);
        }

        // Keep the looping clips looping.
        WrapLoop(State.Idle);
        WrapLoop(State.Walk);
    }

    State Choose()
    {
        if (player.GameOver) return State.Fail;
        if (player.HasWon) return State.Win;
        if (Time.time < collectUntil) return State.Collect;
        return player.IsMoving ? State.Walk : State.Idle;
    }

    // If the wanted clip was not assigned, fall back to Idle (or nothing at all).
    int Resolve(State wanted)
    {
        if (exists[(int)wanted]) return (int)wanted;
        if (exists[(int)State.Idle]) return (int)State.Idle;
        return -1;
    }

    void WrapLoop(State state)
    {
        int i = (int)state;
        if (!exists[i] || clips[i].length <= 0f) return;

        double time = playables[i].GetTime();
        if (time > clips[i].length) playables[i].SetTime(time % clips[i].length);
    }
}