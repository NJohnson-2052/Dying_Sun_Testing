using UnityEngine;

// Chase camera. While the player walks, the camera swings in behind the pill and follows it.
// When the walk ends it waits a moment, then glides back to where the camera started (the overview),
// so you can place tiles from the usual top-down view. Turn Return To Overview off to keep the
// camera where the walk ended.
//
// Free camera: in the overview you can also move the camera around the map, like a MOBA.
//   Mouse at the screen edge, or W A S D / arrow keys   - pan
//   Hold Space                                           - snap to the player
//   Y                                                    - lock the camera to the player (press again to unlock)
//   Mouse scroll wheel                                   - zoom in and out (in the overview)
//   V                                                    - switch the overview between the angled view and straight top-down
// It can't be moved far off the board.
//
// Put this on the Main Camera. Path Game > Add Energy And Chase Camera To Scene does that for you.
public class CameraFollow : MonoBehaviour
{
    [SerializeField] private PlayerController player;

    [Header("Chase view")]
    [Tooltip("How far behind the player the camera sits.")]
    [SerializeField] private float distanceBehind = 5f;

    [Tooltip("How high above the player the camera sits.")]
    [SerializeField] private float height = 4f;

    [Tooltip("The camera aims this far above the player's feet-level center.")]
    [SerializeField] private float lookAtHeight = 0.5f;

    [Tooltip("Bigger = a lazier, smoother camera. Smaller = sticks to the player.")]
    [SerializeField] private float followSmoothTime = 0.35f;

    [Tooltip("How quickly the camera swings around when the player turns a corner.")]
    [SerializeField] private float turnSpeed = 3f;

    [Header("After the walk")]
    [Tooltip("On: the camera glides back to the overview when the walk ends. Off: it stays where it is.")]
    [SerializeField] private bool returnToOverview = true;

    [Tooltip("Seconds to wait after the walk ends before going back.")]
    [SerializeField] private float returnDelay = 0.8f;

    [Header("Free camera (like League of Legends)")]
    [Tooltip("Off: the overview camera stays still, as before.")]
    [SerializeField] private bool freeCamera = true;

    [Tooltip("Move the mouse to the edge of the screen to pan.")]
    [SerializeField] private bool edgeScroll = true;

    [Tooltip("How close to the edge (in pixels) the mouse has to be to start panning.")]
    [SerializeField] private float edgeSize = 12f;

    [Tooltip("W A S D and the arrow keys pan the camera.")]
    [SerializeField] private bool keyboardPan = true;

    [Tooltip("How fast the camera pans, in world units per second.")]
    [SerializeField] private float panSpeed = 14f;

    [Tooltip("How smooth the panning feels. Smaller = snappier.")]
    [SerializeField] private float panSmoothTime = 0.1f;

    [Tooltip("How far past the edge of the board the camera is allowed to look.")]
    [SerializeField] private float panMargin = 2f;

    [Tooltip("Hold this to jump the camera to the player.")]
    [SerializeField] private KeyCode centerKey = KeyCode.Space;

    [Tooltip("Press this to lock the camera onto the player, and again to let go.")]
    [SerializeField] private KeyCode lockKey = KeyCode.Y;

    [Tooltip("Start each run with the camera locked onto the player.")]
    [SerializeField] private bool startLocked = false;

    [Header("View (angled / top-down)")]
    [Tooltip("Press this to swap the overview between the angled view (the camera as you placed it in the scene) and straight top-down. There is also a button on screen.")]
    [SerializeField] private KeyCode viewToggleKey = KeyCode.V;

    [Tooltip("Start each game in the top-down view.")]
    [SerializeField] private bool startTopDown = false;

    [Tooltip("How high the top-down camera sits, compared with the angled one. 1 = about the same distance. Smaller = closer.")]
    [Range(0.4f, 2f)] [SerializeField] private float topDownDistance = 1f;

    [Header("Zoom (scroll wheel)")]
    [Tooltip("The scroll wheel zooms the overview camera in and out.")]
    [SerializeField] private bool scrollZoom = true;

    [Tooltip("How much each notch of the wheel zooms, as a fraction of the camera's distance. 0.1 = 10%.")]
    [Range(0.02f, 0.4f)] [SerializeField] private float zoomStep = 0.1f;

    [Tooltip("The closest you can zoom in, as a fraction of the starting distance. 0.6 = up to 60% closer.")]
    [Range(0f, 0.9f)] [SerializeField] private float maxZoomIn = 0.6f;

    [Tooltip("How far you can zoom out, as a fraction of the starting distance. 0.4 = up to 40% farther.")]
    [Range(0f, 2f)] [SerializeField] private float maxZoomOut = 0.4f;

    [SerializeField] private GridManager grid;

    private bool topDown;

    public bool IsTopDown => topDown;
    public void ToggleView() => topDown = !topDown;

    // The overview camera's resting pose: as placed in the scene, or straight above the board.
    Vector3 OverviewBase() => topDown ? focusStart + Vector3.up * (focusDistance * topDownDistance) : overviewPosition;
    Quaternion OverviewRot() => topDown ? Quaternion.Euler(90f, overviewRotation.eulerAngles.y, 0f) : overviewRotation;

    private float zoomAmount;       // how far the overview has moved toward (+) or away from (-) the board
    private float focusDistance;    // distance from the starting overview to the point it looks at
    private Vector3 panOffset;      // how far the overview has been moved from where it started
    private Vector3 focusStart;     // the ground point the overview looks at before any panning
    private bool locked;
    private bool panningNow;

    private enum Mode { Overview, Chase, Hold }
    private Mode mode = Mode.Overview;

    private Vector3 overviewPosition;
    private Quaternion overviewRotation;

    // Where the camera really is, without the shake from CameraThump added on top.
    private Vector3 basePosition;
    private Quaternion baseRotation;
    private Vector3 velocity;

    private float headingYaw;        // which way the camera thinks the player is facing, in degrees
    private bool needsHeading;       // set at the start of a walk so the first step snaps the heading
    private Vector3 lastPlayerPosition;
    private float idleTime;
    private CameraThump thump;

    void Awake()
    {
        if (player == null) player = FindObjectOfType<PlayerController>();
        if (grid == null) grid = FindObjectOfType<GridManager>();
        locked = startLocked;
        topDown = startTopDown;
        CaptureOverview();
    }

    void OnEnable()
    {
        if (player != null) player.WasReset += OnPlayerReset;
    }

    void OnDisable()
    {
        if (player != null) player.WasReset -= OnPlayerReset;
    }

    void OnPlayerReset()
    {
        panOffset = Vector3.zero;
        zoomAmount = 0f;
        locked = startLocked;
    }

    void Start()
    {
        if (player != null)
        {
            lastPlayerPosition = player.transform.position;
            headingYaw = player.transform.eulerAngles.y;
        }
    }

    // Remembers the camera's current pose as the overview. Call this if you move the camera yourself.
    public void CaptureOverview()
    {
        overviewPosition = transform.position;
        overviewRotation = transform.rotation;
        basePosition = overviewPosition;
        baseRotation = overviewRotation;

        // The spot on the ground the overview is aimed at: panning moves this point around.
        float groundY = grid != null ? grid.CellToWorld(grid.startCell).y : 0f;
        var ground = new Plane(Vector3.up, new Vector3(0f, groundY, 0f));
        var ray = new Ray(overviewPosition, overviewRotation * Vector3.forward);
        focusStart = ground.Raycast(ray, out float distance) ? ray.GetPoint(distance) : overviewPosition;
        focusDistance = ground.Raycast(ray, out float d2) ? d2 : 10f;
        panOffset = Vector3.zero;
        zoomAmount = 0f;
    }

    // Moves the overview around: edge scrolling, WASD, Space to centre, Y to lock.
    void UpdatePan(float dt)
    {
        panningNow = false;
        if (!freeCamera) { panOffset = Vector3.zero; return; }

        if (Input.GetKeyDown(lockKey)) locked = !locked;

        if (locked || Input.GetKey(centerKey))
        {
            Vector3 p = player.transform.position;
            panOffset = ClampPan(new Vector3(p.x - focusStart.x, 0f, p.z - focusStart.z));
            panningNow = true;
            return;
        }

        Vector2 dir = Vector2.zero;

        if (keyboardPan)
        {
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) dir.x += 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) dir.x -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) dir.y += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) dir.y -= 1f;
        }

        if (edgeScroll && Application.isFocused)
        {
            Vector3 m = Input.mousePosition;
            bool inside = m.x >= 0f && m.x <= Screen.width - 1f && m.y >= 0f && m.y <= Screen.height - 1f;
            if (inside)
            {
                if (m.x < edgeSize) dir.x -= 1f;
                else if (m.x > Screen.width - edgeSize) dir.x += 1f;
                if (m.y < edgeSize) dir.y -= 1f;
                else if (m.y > Screen.height - edgeSize) dir.y += 1f;
            }
        }

        if (dir == Vector2.zero) return;
        dir = Vector2.ClampMagnitude(dir, 1f);

        // "Up" on screen = away from the camera along the ground (works for a tilted or a straight-down camera).
        Vector3 forward = overviewRotation * Vector3.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) { forward = overviewRotation * Vector3.up; forward.y = 0f; }
        forward.Normalize();
        Vector3 right = overviewRotation * Vector3.right; right.y = 0f;
        right.Normalize();

        panOffset = ClampPan(panOffset + (right * dir.x + forward * dir.y) * panSpeed * dt);
        panningNow = true;
    }

    // Mouse wheel: slide the camera toward or away from the board.
    void UpdateZoom()
    {
        if (!scrollZoom) { zoomAmount = 0f; return; }

        float scroll = Input.mouseScrollDelta.y;
        if (Mathf.Approximately(scroll, 0f)) return;

        zoomAmount += scroll * zoomStep * focusDistance;
        zoomAmount = Mathf.Clamp(zoomAmount, -maxZoomOut * focusDistance, maxZoomIn * focusDistance);
        panningNow = true; // use the snappy smoothing so the zoom feels responsive
    }

    // Keeps the camera's focus point on (or just past) the board.
    Vector3 ClampPan(Vector3 offset)
    {
        offset.y = 0f;
        if (grid == null) return offset;

        Vector3 a = grid.CellToWorld(Vector2Int.zero);
        Vector3 b = grid.CellToWorld(new Vector2Int(grid.width - 1, grid.height - 1));
        float minX = Mathf.Min(a.x, b.x) - panMargin, maxX = Mathf.Max(a.x, b.x) + panMargin;
        float minZ = Mathf.Min(a.z, b.z) - panMargin, maxZ = Mathf.Max(a.z, b.z) + panMargin;

        Vector3 focus = focusStart + offset;
        focus.x = Mathf.Clamp(focus.x, minX, maxX);
        focus.z = Mathf.Clamp(focus.z, minZ, maxZ);
        return new Vector3(focus.x - focusStart.x, 0f, focus.z - focusStart.z);
    }

    void LateUpdate()
    {
        if (player == null) return;

        float dt = Time.deltaTime;
        Vector3 playerPosition = player.transform.position;

        // Work out which way the player is travelling from how far it moved this frame.
        Vector3 moved = playerPosition - lastPlayerPosition;
        moved.y = 0f;
        lastPlayerPosition = playerPosition;

        if (player.IsMoving && moved.sqrMagnitude > 0.000001f)
        {
            float targetYaw = Mathf.Atan2(moved.x, moved.z) * Mathf.Rad2Deg;
            if (needsHeading)
            {
                headingYaw = targetYaw;
                needsHeading = false;
            }
            else
            {
                headingYaw = Mathf.LerpAngle(headingYaw, targetYaw, 1f - Mathf.Exp(-turnSpeed * dt));
            }
        }

        if (Input.GetKeyDown(viewToggleKey)) ToggleView();

        UpdateMode(dt);
        UpdatePan(dt);
        UpdateZoom();

        // Where the camera wants to be.
        Vector3 targetPosition;
        Quaternion targetRotation;
        switch (mode)
        {
            case Mode.Chase:
            {
                Vector3 heading = Quaternion.Euler(0f, headingYaw, 0f) * Vector3.forward;
                targetPosition = playerPosition - heading * distanceBehind + Vector3.up * height;

                // Aim from where the camera really is, so it always keeps the player in view while catching up.
                Vector3 look = playerPosition + Vector3.up * lookAtHeight - basePosition;
                targetRotation = look.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(look) : baseRotation;
                break;
            }
            case Mode.Overview:
                targetPosition = OverviewBase() + panOffset + OverviewRot() * Vector3.forward * zoomAmount;
                targetRotation = OverviewRot();
                break;
            default: // Hold
                targetPosition = basePosition;
                targetRotation = baseRotation;
                break;
        }

        float smooth = (mode == Mode.Overview && panningNow) ? panSmoothTime : followSmoothTime;
        basePosition = Vector3.SmoothDamp(basePosition, targetPosition, ref velocity, Mathf.Max(0.01f, smooth));
        baseRotation = Quaternion.Slerp(baseRotation, targetRotation, 1f - Mathf.Exp(-6f * dt));

        // CameraThump hands us its shake as an offset, so a thump never fights the camera movement.
        if (thump == null) thump = GetComponent<CameraThump>();
        Vector3 shake = thump != null ? thump.CurrentOffset : Vector3.zero;

        transform.SetPositionAndRotation(basePosition + shake, baseRotation);
    }

    void UpdateMode(float dt)
    {
        if (player.IsMoving)
        {
            if (mode != Mode.Chase) needsHeading = true;
            mode = Mode.Chase;
            idleTime = 0f;
        }
        else if (mode == Mode.Chase)
        {
            idleTime += dt;
            if (idleTime >= returnDelay) mode = returnToOverview ? Mode.Overview : Mode.Hold;
        }
    }
}