using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

public class CameraSequence : MonoBehaviour
{
    [Header("First launch")]
    [SerializeField] private Canvas startupCanvas;
    [SerializeField] private UnityEngine.UI.Button startGameButton;
    private bool waitingForStart;
    internal float WakeTime => wakeTime;
    [Header("Camera anchors")]
    [SerializeField] private Transform bedLying;
    [SerializeField] private Transform bedSitting;
    [SerializeField] private Transform aisleStanding;
    [SerializeField] private Transform deskSitting;
    [SerializeField] private Transform monitorCloseup;

    [Header("Optional bedroom interactions")]
    [SerializeField] private PhoneInteraction phone;
    [SerializeField] private DoorInteraction door;
    [SerializeField] private Transform doorStanding;

    [Header("Environmental anomalies")]
    [SerializeField] private Renderer wallPrint;
    [SerializeField] private Light roomLight;

    [Header("Room observation")]
    [SerializeField] private Collider[] deskTargets;
    [SerializeField, Range(0.03f, 0.5f)] private float lookSensitivity = 0.14f;

    [Header("Room audio")]
    [SerializeField] private AudioClip mouseClick;
    internal MouseClickAudio Clicks { get; private set; }
    [SerializeField] private AudioSource ambient;
    [SerializeField] private AudioSource footsteps;
    [SerializeField] private AudioClip[] stepClips;

    // Seconds since waking, world position and the actual sound played.
    public event Action<float, Vector3, AudioClip> FootstepPlayed;
    public bool IsAtDesk { get; private set; }
    private BedroomOverlay overlay;
    private float wakeTime;
    private int stepIndex;
    private bool observationInput;
    private ProjectSession session;
    private Camera viewer;
    private Transform lastAnchor;
    private RoomAction selected;
    private bool historicalDoor;
    internal BedroomAnomalies Anomalies { get; private set; }
    public BedroomHistory History { get; } = new BedroomHistory();

    private enum RoomAction { None, SitUp, StandUp, Phone, VisitDoor, OpenDoor, Desk }

    internal void BindSession(ProjectSession value) => session = value;

    internal void Record(BedroomAction action, BehaviorSource source, Transform target, string detail = "")
    {
        History.Record(new BedroomEvent(Time.time - wakeTime, action, source, target.name, detail, target.position));
    }

    private void RecordStep(float seconds, Vector3 position, AudioClip sound)
    {
        History.Record(new BedroomEvent(seconds, BedroomAction.Footstep, BehaviorSource.ScriptedSystem,
            lastAnchor.name, sound.name, position));
    }

    [ContextMenu("Print Bedroom History")]
    private void PrintHistory()
    {
        // One searchable Console entry per retained phone choice, including older loops.
        var first = History.First;
        if (first?.PhoneDecision is BedroomEvent firstPhone)
            PrintPhoneDecision(first.Id, firstPhone);
        foreach (var decision in History.RecentDecisions)
            if (decision.LoopId != first?.Id && decision.Event.IsLivePhoneDecision)
                PrintPhoneDecision(decision.LoopId, decision.Event);
        foreach (var loop in new[] { History.Previous, History.Current })
        {
            if (loop == null)
                continue;
            var output = new System.Text.StringBuilder($"[Bedroom] {loop.Stage}, loop {loop.Id}");
            foreach (var e in loop.Events)
                output.AppendLine().Append($"{e.Seconds:F2}s  {e.Source}  {e.Action}  {e.Target}  {e.Detail}  {e.Position}");
            Debug.Log(output.ToString(), this);
        }
    }

    private void PrintPhoneDecision(int loopId, BedroomEvent entry)
    {
        Debug.Log($"[Bedroom Phone] loop {loopId} | {entry.Action} | {entry.Seconds:F2}s | {entry.Source} {entry.Detail}", this);
    }

    private void Awake()
    {
        if (!bedLying || !bedSitting || !aisleStanding || !deskSitting || !monitorCloseup)
        {
            Debug.LogError("CameraSequence: Assign all five camera anchors.", this);
            enabled = false;
            return;
        }

        if (!ambient || !ambient.clip || !footsteps || stepClips == null || stepClips.Length == 0 ||
            Array.Exists(stepClips, clip => !clip) || deskTargets == null || deskTargets.Length == 0 ||
            Array.Exists(deskTargets, target => !target))
        {
            Debug.LogError("CameraSequence: Check the Bedroom audio and desk target references.", this);
            enabled = false;
            return;
        }

        viewer = GetComponent<Camera>();
        FootstepPlayed += RecordStep;
        Clicks = new MouseClickAudio(gameObject, mouseClick);
        Anomalies = new BedroomAnomalies(this, stepClips, door, wallPrint, roomLight);
        overlay = new BedroomOverlay();
        transform.SetPositionAndRotation(bedLying.position, bedLying.rotation);
    }

    private void Start()
    {
        waitingForStart = true;
        SetObservationInput(false);
        overlay.SetBlack(0f);
        startupCanvas.gameObject.SetActive(true);
        startGameButton.onClick.AddListener(StartPrologue);
        ambient.Play();
    }

    internal Canvas StartupCanvas => startupCanvas;

    private void StartPrologue()
    {
        if (!waitingForStart)
            return;
        waitingForStart = false;
        Clicks.LiveButton();
        startGameButton.interactable = false;
        overlay.SetBlack(1f);
        startupCanvas.gameObject.SetActive(false);
        StartCoroutine(FirstWake());
    }

    private IEnumerator FirstWake()
    {
        yield return Blackout();
        yield return WakeFromBed(restartAmbient: false);
    }

    public IEnumerator WakeFromBed(bool restartAmbient = true)
    {
        HoldAtBed(restartAmbient);
        yield return OpenEyes();
        yield return Observe(bedLying, 50f, 25f, 25f);
        yield return MoveTo(bedSitting, 1.4f);
        // The authored phone sits below the original seated downward limit.
        yield return Observe(bedSitting, 80f, 40f, 65f);
        yield return MoveTo(aisleStanding, 1.1f, 2);
        if (phone.AllowsKnock)
            door.Knock(this);
        yield return Observe(aisleStanding, 90f, 45f, 45f);
        if (selected == RoomAction.VisitDoor)
        {
            Record(BedroomAction.DoorApproached, BehaviorSource.LiveInput, doorStanding);
            yield return MoveTo(doorStanding, 2.1f, 4);
            yield return Observe(doorStanding, 60f, 35f, 35f);
            if (selected == RoomAction.OpenDoor)
            {
                SetObservationInput(false);
                var faceDoor = LookTowards(doorStanding.rotation, 0.24f);
                if (historicalDoor)
                    StartCoroutine(faceDoor); // Turn while the door starts to open.
                else
                    yield return faceDoor;
                yield return historicalDoor ? door.VisitFromHistory() : door.Visit();
                yield return Observe(doorStanding, 60f, 35f, 35f, true);
            }
            else
                Record(BedroomAction.DoorSkipped, BehaviorSource.LiveInput, doorStanding);
        }
        else if (door.Knocked)
            Record(BedroomAction.KnockIgnored, BehaviorSource.LiveInput, door.transform);
        Anomalies.ReachedDesk(door.Knocked, selected == RoomAction.OpenDoor || lastAnchor == doorStanding);
        yield return MoveTo(deskSitting, 2.2f, 4);
        SetObservationInput(false);
        IsAtDesk = true;
    }

    internal IEnumerator ReplayBedroom(FinalReplay replay)
    {
        SetObservationInput(false);
        Cursor.visible = false;
        foreach (Canvas canvas in new[] { phone.InteractionCanvas, door.InteractionCanvas })
        {
            if (canvas && canvas.TryGetComponent<UnityEngine.UI.GraphicRaycaster>(out var raycaster))
                raycaster.enabled = false;
        }
        yield return OpenEyes();
        yield return LookTowards(bedLying.rotation * Quaternion.Euler(3f, 13f, 0f), 1.3f);
        yield return new WaitForSeconds(0.6f);

        yield return MoveTo(bedSitting, 1.4f);
        yield return new WaitForSeconds(0.7f);
        if (replay.ViewedPhone)
        {
            yield return LookTowards(Quaternion.LookRotation(phone.transform.position - transform.position), 0.65f);
            yield return phone.View(viewer, replay);
        }
        phone.LeaveBed(FinalReplay.Origin(replay.PhoneDecision?.Action == BedroomAction.PhoneNotViewed));
        yield return MoveTo(aisleStanding, 1.1f, 2);
        if (phone.AllowsKnock)
        {
            door.Knock(this);
            yield return new WaitForSeconds(0.8f);
            bool opened = replay.Find(BedroomAction.DoorOpened).HasValue;
            bool approached = replay.Find(BedroomAction.DoorApproached).HasValue;
            if (approached || opened)
            {
                Record(BedroomAction.DoorApproached, FinalReplay.Origin(approached), doorStanding);
                yield return MoveTo(doorStanding, 2.1f, 4);
                if (opened)
                    yield return door.Visit(replay);
                else
                    Record(BedroomAction.DoorSkipped,
                        FinalReplay.Origin(replay.Find(BedroomAction.DoorSkipped).HasValue), doorStanding);
            }
            else
                Record(BedroomAction.KnockIgnored,
                    FinalReplay.Origin(replay.Find(BedroomAction.KnockIgnored).HasValue), door.transform);
        }
        yield return MoveTo(deskSitting, 2.2f, 4);
        IsAtDesk = true;
    }

    private IEnumerator LookTowards(Quaternion rotation, float duration)
    {
        Quaternion from = transform.rotation;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            transform.rotation = Quaternion.Slerp(from, rotation, Mathf.SmoothStep(0f, 1f, t / duration));
            yield return null;
        }
        transform.rotation = rotation;
    }

    internal IEnumerator ApproachFeed(RectTransform feed) => MoveTo(monitorCloseup, 3.2f, preview: feed);

    private IEnumerator Observe(Transform anchor, float yawLimit, float upLimit, float downLimit, bool leavingDoor = false)
    {
        float nodeTime = 0f;
        float doorWait = 0f;
        historicalDoor = false;
        float yaw = 0f;
        float pitch = 0f;
        SetObservationInput(true);

        // Ignore the delta and click that entered this observation point.
        yield return null;
        while (true)
        {
            var mouse = Mouse.current;
            if (observationInput && Application.isFocused && mouse != null && Time.timeScale > 0f)
            {
                if (Cursor.lockState != CursorLockMode.Locked)
                {
                    Anomalies.LeaveNode();
                    nodeTime = 0f;
                    overlay.ShowAction("Click to look around", false);
                    if (mouse.leftButton.wasPressedThisFrame)
                    {
                        SetObservationInput(true);
                    }
                }
                else
                {
                    nodeTime += Time.deltaTime;
                    Anomalies.ObserveEnvironment(anchor == bedLying, anchor == bedSitting, nodeTime);
                    Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
                    yaw = Mathf.Clamp(yaw + delta.x * Anomalies.HorizontalSign(nodeTime, delta.x), -yawLimit, yawLimit);
                    pitch = Mathf.Clamp(pitch - delta.y, -upLimit, downLimit);
                    transform.rotation = Quaternion.AngleAxis(yaw, Vector3.up) * anchor.rotation *
                        Quaternion.AngleAxis(pitch, Vector3.right);

                    RoomAction action = GetAction(anchor, leavingDoor);
                    overlay.ShowAction(Hint(action), anchor != bedLying);
                    if (action != RoomAction.None && mouse.leftButton.wasPressedThisFrame)
                    {
                        if (action == RoomAction.Phone)
                        {
                            SetObservationInput(false);
                            yield return phone.View(viewer);
                            nodeTime = 0f;
                            SetObservationInput(true);
                            yield return null;
                        }
                        else
                        {
                            selected = action;
                            if (action == RoomAction.StandUp)
                            {
                                Anomalies.LeftBed(phone.Viewed, phone.AllowsKnock);
                                phone.LeaveBed();
                            }
                            if (action == RoomAction.SitUp || action == RoomAction.StandUp || action == RoomAction.Desk)
                                Record(BedroomAction.MovementChosen, BehaviorSource.LiveInput, anchor, action.ToString());
                            break;
                        }
                    }
                    else
                    {
                        if (TryHistoricalDoor(anchor, leavingDoor, ref doorWait))
                            break;
                        if (anchor == bedLying && nodeTime >= 1.2f)
                            Anomalies.TryEcho(BedroomAnomalies.Kind.Steps, StoryStage.Stage1);
                        else if (anchor == bedSitting && nodeTime >= 1.2f)
                            Anomalies.TryEcho(BedroomAnomalies.Kind.Knock, StoryStage.Stage1);
                        else if (anchor == aisleStanding && nodeTime >= 2.5f)
                            Anomalies.TryEcho(BedroomAnomalies.Kind.Voice, StoryStage.Stage1);
                    }
                }
            }
            else
            {
                Anomalies.LeaveNode();
                nodeTime = 0f;
            }
            yield return null;
        }
        Anomalies.LeaveNode();
        overlay.HideAction();
    }

    private bool TryHistoricalDoor(Transform anchor, bool leavingDoor, ref float elapsed)
    {
        if (anchor != doorStanding || leavingDoor || !door.CanOpen)
            return false;
        elapsed += Time.deltaTime;
        if (elapsed < 1.2f || !Anomalies.TryOpenDoor(true))
            return false;
        historicalDoor = true;
        selected = RoomAction.OpenDoor;
        return true;
    }

    private RoomAction GetAction(Transform anchor, bool leavingDoor)
    {
        if (anchor == bedLying)
            return RoomAction.SitUp;
        if (leavingDoor)
            return RoomAction.Desk;

        Physics.Raycast(transform.position, transform.forward, out RaycastHit hit, 6f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        Collider target = hit.collider;
        if (anchor == bedSitting)
            return phone.CanView && target && target.transform.IsChildOf(phone.transform) ? RoomAction.Phone : RoomAction.StandUp;
        if (anchor == doorStanding)
            return door.IsDoor(target) ? RoomAction.OpenDoor : RoomAction.Desk;
        if (door.Knocked && door.IsDoor(target))
            return RoomAction.VisitDoor;
        return target && Array.IndexOf(deskTargets, target) >= 0 ? RoomAction.Desk : RoomAction.None;
    }

    private string Hint(RoomAction action)
    {
        switch (action)
        {
            case RoomAction.SitUp: return "Look around   /   Click to sit up";
            case RoomAction.StandUp: return phone.CanView ? "Look down to your right for the phone   /   Click to stand up" : "Click to stand up";
            case RoomAction.Phone: return "Click to check your phone";
            case RoomAction.VisitDoor: return "Click to walk to the door";
            case RoomAction.OpenDoor: return "Click to open the door";
            case RoomAction.Desk: return "Click to walk to the desk";
            default: return door.Knocked ? "Look at the door or the desk" : "Look at the desk or monitor";
        }
    }

    // A focused UI can borrow the pointer and return to the same observation angle.
    public void SetObservationInput(bool observing)
    {
        observationInput = observing;
        if (!observing)
        {
            Anomalies.LeaveNode();
            overlay.HideAction();
        }
        if (observing && !Application.isFocused)
            return;
        Cursor.lockState = observing ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !observing;
    }

    public IEnumerator EnterMonitor(RectTransform preview = null)
    {
        IsAtDesk = false;
        StopRoomAudio();
        yield return MoveTo(monitorCloseup, 2.2f, preview: preview);
        yield return Blackout();
    }

    public void StopRoomAudio()
    {
        Anomalies.Clear();
        ambient.Stop();
        footsteps.Stop();
    }

    public IEnumerator Blackout()
    {
        overlay.SetBlack(1f);
        yield return new WaitForSeconds(0.3f);
    }

    public void HoldAtBed(bool restartAmbient = true)
    {
        IsAtDesk = false;
        transform.SetPositionAndRotation(bedLying.position, bedLying.rotation);
        wakeTime = Time.time;
        stepIndex = 0;
        lastAnchor = bedLying;
        History.Begin(session.LoopCount, session.Stage);
        Anomalies.Begin(session, History.Previous);
        phone.ResetPhone();
        door.ResetDoor();
        if (restartAmbient)
        {
            ambient.time = 0f;
            ambient.Play();
        }
    }

    public IEnumerator OpenEyes()
    {
        const float duration = 0.65f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            overlay.SetBlack(1f - Mathf.SmoothStep(0f, 1f, elapsed / duration));
            yield return null;
        }
        overlay.SetBlack(0f);
    }

    private IEnumerator MoveTo(Transform target, float duration, int stepCount = 0, RectTransform preview = null)
    {
        Vector3 startPosition = transform.position;
        Quaternion startRotation = transform.rotation;
        Vector3 destination = target.position;
        Quaternion facing = target.rotation;
        if (preview)
        {
            // Finish with the screenshot filling the camera, including at wider game aspects.
            float height = preview.TransformVector(Vector3.up * preview.rect.height).magnitude;
            float width = preview.TransformVector(Vector3.right * preview.rect.width).magnitude;
            float distance = Mathf.Min(height, width / viewer.aspect) * 0.5f /
                Mathf.Tan(viewer.fieldOfView * 0.5f * Mathf.Deg2Rad);
            facing = preview.rotation;
            destination = preview.TransformPoint(preview.rect.center) -
                preview.forward * Mathf.Max(viewer.nearClipPlane + 0.001f, distance);
        }
        float elapsed = 0f;
        int played = 0;
        History.Record(new BedroomEvent(Time.time - wakeTime, BedroomAction.MovementStarted,
            BehaviorSource.ScriptedSystem, target.name, lastAnchor.name, startPosition));
        lastAnchor = target;
        bool notifyWhileSittingUp = target == bedSitting;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float blend = Mathf.SmoothStep(0f, 1f, elapsed / duration);
            transform.SetPositionAndRotation(
                Vector3.Lerp(startPosition, destination, blend),
                Quaternion.Slerp(startRotation, facing, blend));
            if (notifyWhileSittingUp && blend >= 0.45f)
            {
                notifyWhileSittingUp = false;
                phone.Notify(this);
            }
            // Footfalls follow distance along the path, including its eased start and stop.
            if (played < stepCount && blend >= (played + 0.5f) / stepCount)
            {
                PlayFootstep();
                played++;
            }
            yield return null;
        }

        transform.SetPositionAndRotation(destination, facing);
    }

    private void PlayFootstep()
    {
        Vector3 position = transform.position;
        position.y = 0.08f;
        footsteps.transform.position = position;
        AudioClip clip = stepClips[stepIndex];
        stepIndex = (stepIndex + 1) % stepClips.Length;
        footsteps.PlayOneShot(clip);
        FootstepPlayed?.Invoke(Time.time - wakeTime, position, clip);
        Anomalies.TryEcho(BedroomAnomalies.Kind.Steps, StoryStage.Stage2);
    }

    private void OnDestroy()
    {
        if (startGameButton)
            startGameButton.onClick.RemoveListener(StartPrologue);
        Anomalies?.Dispose();
        FootstepPlayed -= RecordStep;
        if (overlay != null)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            overlay.Dispose();
        }
    }
}
