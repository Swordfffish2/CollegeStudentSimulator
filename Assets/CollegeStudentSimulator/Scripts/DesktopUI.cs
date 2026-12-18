using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.InputSystem;

public class DesktopUI : MonoBehaviour
{
    [Header("Scene references")]
    [SerializeField] private CameraSequence cameraSequence;
    [SerializeField] private Canvas monitorCanvas;
    [SerializeField] private Renderer ceiling;
    [SerializeField] private Material loopTwoCeiling;

    [Header("Desktop V2")]
    [SerializeField] private DesktopApplications apps;
    [SerializeField] private Sprite recordedArrow;
    private FinalEnding ending;
    private bool recordingApps;
    private int lastPressFrame = -1;
    internal ProjectSession Session => session;
    internal BedroomHistory History => cameraSequence.History;
    internal DesktopCursorTrail Trail => cursorTrail;
    internal bool CanOperate => cameraSequence.IsAtDesk && !session.IsEntering && session.Stage != StoryStage.Final;

    [Header("Original desktop")]

    [SerializeField] private GameObject desktopPanel;
    [SerializeField] private Button projectButton;
    [SerializeField] private GameObject editorPanel;
    [SerializeField] private Button playButton;
    [SerializeField] private TMP_Text playLabel;
    [SerializeField] private RectTransform gamePreview;
    [SerializeField] private TMP_Text editorTitle;

    [Header("Project file")]
    [SerializeField] private Button fileButton;
    [SerializeField] private TMP_Text fileButtonLabel;
    [SerializeField] private TMP_Text fileContents;
    [SerializeField] private Button pauseReplayButton;
    [SerializeField] private TMP_Text pauseLabel;

    [Header("Stage 2 Replay Controller")]
    [SerializeField] private GameObject replayControllerPanel;
    [SerializeField] private Button sourceButton;
    [SerializeField] private TMP_Text sourceLabel;
    [SerializeField] private Button autoReplayButton;
    [SerializeField] private TMP_Text autoReplayLabel;
    [SerializeField] private Button closeProjectButton;
    [SerializeField] private TMP_Text controllerStatus;

    private readonly ProjectSession session = new ProjectSession();
    private DesktopCursorTrail cursorTrail;
    private float loopStarted;
    private int replayLoop;
    private Vector2 previewSize;
    private Vector2 previewPosition;
    private bool HasController => replayControllerPanel && sourceButton && sourceLabel && autoReplayButton &&
        autoReplayLabel && closeProjectButton && controllerStatus;
    private bool CanUseEditor => cameraSequence.IsAtDesk && editorPanel.activeSelf &&
        !session.IsEntering && session.Stage != StoryStage.Final;

    private void Awake()
    {
        if (!cameraSequence || !monitorCanvas || !monitorCanvas.worldCamera || !ceiling || !loopTwoCeiling)
        {
            Debug.LogError("DesktopUI: Check the Bedroom scene references.", this);
            enabled = false;
            return;
        }
        cameraSequence.BindSession(session);
        cursorTrail = new DesktopCursorTrail(monitorCanvas);
        cursorTrail.ReplayedClick += () => cameraSequence.Clicks.Play();
        if (apps)
        {
            desktopPanel.SetActive(false);
            editorPanel.SetActive(false);
            apps.Bind(this);
            ending = gameObject.AddComponent<FinalEnding>();
            ending.Initialize(cameraSequence.StartupCanvas, recordedArrow);
            var marker = cursorTrail.Marker;
            marker.sprite = recordedArrow;
            marker.rectTransform.localRotation = Quaternion.identity;
            marker.rectTransform.pivot = new Vector2(0.08f, 0.96f);
            marker.rectTransform.sizeDelta = new Vector2(18f, 22f);
            apps.gameObject.SetActive(false);
            return;
        }
        previewSize = gamePreview.sizeDelta;
        previewPosition = gamePreview.anchoredPosition;
        projectButton.onClick.AddListener(OpenProject);
        playButton.onClick.AddListener(LaunchProject);
        fileButton.onClick.AddListener(ToggleFile);
        pauseReplayButton.onClick.AddListener(PauseReplay);
        if (HasController)
        {
            sourceButton.onClick.AddListener(SwitchSource);
            autoReplayButton.onClick.AddListener(SwitchAutoReplay);
            closeProjectButton.onClick.AddListener(CloseProject);
            replayControllerPanel.SetActive(false);
        }
        ResetDesktop();
    }

    private void OnDestroy()
    {
        if (cursorTrail == null || apps)
            return;
        projectButton.onClick.RemoveListener(OpenProject);
        playButton.onClick.RemoveListener(LaunchProject);
        fileButton.onClick.RemoveListener(ToggleFile);
        pauseReplayButton.onClick.RemoveListener(PauseReplay);
        if (HasController)
        {
            sourceButton.onClick.RemoveListener(SwitchSource);
            autoReplayButton.onClick.RemoveListener(SwitchAutoReplay);
            closeProjectButton.onClick.RemoveListener(CloseProject);
        }
    }

    private void ResetDesktop()
    {
        loopStarted = Time.time;
        if (apps)
        {
            recordingApps = false;
            apps.ResetWindows();
            apps.SetInput(false);
            return;
        }
        desktopPanel.SetActive(true);
        editorPanel.SetActive(false);
        gamePreview.gameObject.SetActive(true);
        fileContents.gameObject.SetActive(false);
        fileButtonLabel.text = "session.txt";
        playLabel.text = "Run Project";
        pauseLabel.text = "Pause Replay";
        playButton.interactable = true;
        fileButton.interactable = true;
        pauseReplayButton.gameObject.SetActive(false);
        pauseReplayButton.interactable = true;
        editorTitle.text = "Unity Editor";
        if (replayControllerPanel)
            replayControllerPanel.SetActive(false);
    }

    private void OpenProject()
    {
        if (!cameraSequence.IsAtDesk || session.IsEntering || !desktopPanel.activeSelf)
            return;
        desktopPanel.SetActive(false);
        editorPanel.SetActive(true);
        cursorTrail.Begin(Time.time);
        if (session.Stage == StoryStage.Stage2)
        {
            if (!HasController)
            {
                Debug.LogError("DesktopUI: Assign the Stage 2 Replay Controller references on MonitorCanvas.", this);
                return;
            }
            replayLoop = session.LoopCount;
            replayControllerPanel.SetActive(true);
            // Make room for the always-accessible controller below the preview.
            gamePreview.sizeDelta = new Vector2(320f, 180f);
            gamePreview.anchoredPosition = new Vector2(0f, 27f);
            fileContents.rectTransform.sizeDelta = new Vector2(836f, 184f);
            fileContents.rectTransform.anchoredPosition = new Vector2(0f, 27f);
            RefreshController();
        }
    }

    private void Update()
    {
        if (apps)
        {
            if (!apps.gameObject.activeSelf && History.Current != null && session.Stage != StoryStage.Final)
                apps.gameObject.SetActive(true);
            apps.SetInput(CanOperate);
            if (CanOperate)
            {
                CapturePress();
                if (recordingApps && session.Stage != StoryStage.Stage2)
                    cursorTrail.Tick(Time.time, session.Stage == StoryStage.Stage1, session.ReplayPaused);
            }
            return;
        }
        if (CanUseEditor && session.Stage != StoryStage.Stage2)
            cursorTrail.Tick(Time.time, session.Stage == StoryStage.Stage1, session.ReplayPaused);
    }

    private void LateUpdate()
    {
        // Live UI gets the frame first, including source changes and the explicit close.
        if (session.Stage != StoryStage.Stage2 || (apps ? !CanOperate || !recordingApps : !CanUseEditor || !HasController))
            return;
        if (!cursorTrail.TickConflict(Time.time, session.AutoReplay) || !session.TryReplayRun(replayLoop))
            return;

        cameraSequence.Clicks.Play();
        if (apps)
        {
            apps.SwitchTo(DesktopApplications.App.Unity, BehaviorSource.HistoricalReplay);
            LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.HistoricalReplay, "Run requested");
            apps.Refresh();
            return;
        }
        // The recorded Run requests focus and queues a launch. It cannot commit the transition.
        fileContents.gameObject.SetActive(false);
        gamePreview.gameObject.SetActive(true);
        fileButtonLabel.text = "session.txt";
        RefreshController();
    }

    private void CapturePress()
    {
        var mouse = Mouse.current;
        if (lastPressFrame == Time.frameCount || mouse == null || !mouse.leftButton.wasPressedThisFrame)
            return;
        lastPressFrame = Time.frameCount;
        cursorTrail.RecordPress(Time.time - cameraSequence.WakeTime, mouse.position.ReadValue());
    }

    internal void BeginDesktopSession()
    {
        if (recordingApps)
            return;
        recordingApps = true;
        replayLoop = session.LoopCount;
        cursorTrail.Begin(Time.time);
    }

    internal void DesktopClick()
    {
        if (cameraSequence.Clicks.LiveButton())
            cursorTrail.AcceptLeftClick(Time.time, cameraSequence.WakeTime);
    }

    internal void LogDesktop(BedroomAction action, BehaviorSource source, string detail)
    {
        if (action == BedroomAction.DesktopCommand && source == BehaviorSource.LiveInput)
            DesktopClick();
        cameraSequence.Record(action, source, monitorCanvas.transform, detail);
    }

    internal void PauseFromController()
    {
        if (CanOperate && apps.Current == DesktopApplications.App.Replay && session.TryPauseFromController())
        {
            LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Pause Replay");
            apps.Refresh();
        }
    }

    internal void SelectSource(DesktopInputSource source)
    {
        if (!CanOperate || apps.Current != DesktopApplications.App.Replay || !session.CanUseReplayController)
            return;
        session.SetInputSource(source);
        LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, source + " Input");
        apps.Refresh();
    }

    internal void ToggleAutomatic()
    {
        if (!CanOperate || apps.Current != DesktopApplications.App.Replay || !session.CanUseReplayController)
            return;
        session.SetAutoReplay(!session.AutoReplay);
        LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Auto Replay " + (session.AutoReplay ? "ON" : "OFF"));
        apps.Refresh();
    }

    internal void CancelPending()
    {
        if (CanOperate && session.CancelRecordedRun())
        {
            LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Cancel Run");
            apps.Refresh();
        }
    }

    private bool CanUseUnity => apps ? CanOperate && apps.Current == DesktopApplications.App.Unity &&
        apps.BedroomPreview.gameObject.activeSelf : CanUseEditor;

    private void SwitchSource()
    {
        if (!CanUseEditor || !session.CanUseReplayController)
            return;
        session.SetInputSource(session.InputSource == DesktopInputSource.Recorded
            ? DesktopInputSource.Live : DesktopInputSource.Recorded);
        RefreshController();
    }

    private void SwitchAutoReplay()
    {
        if (!CanUseEditor || !session.CanUseReplayController)
            return;
        session.SetAutoReplay(!session.AutoReplay);
        RefreshController();
    }

    private void RefreshController()
    {
        bool live = session.InputSource == DesktopInputSource.Live;
        sourceLabel.text = live ? "Input Source\nLive Input" : "Input Source\nRecorded Input";
        autoReplayLabel.text = session.AutoReplay ? "Auto Replay\nOn" : "Auto Replay\nOff";
        playButton.interactable = !session.RecordedRunPending;
        pauseReplayButton.gameObject.SetActive(session.RecordedRunPending);
        if (session.RecordedRunPending)
            pauseLabel.text = "Cancel Run";
        closeProjectButton.interactable = session.CanCloseProject;
        if (session.RecordedRunPending)
            controllerStatus.text = "Recorded Run requested. Cancel it or change the input settings.";
        else if (session.CanCloseProject)
            controllerStatus.text = "Live input only. Close Project to disconnect.";
        else if (live)
            controllerStatus.text = "Live input selected. Turn Auto Replay off to disconnect.";
        else if (!session.AutoReplay)
            controllerStatus.text = "Replay is off. Select Live Input to disconnect.";
        else
            controllerStatus.text = "To disconnect, select Live Input and turn Auto Replay off.";
    }

    internal void CloseProject()
    {
        if (!CanUseUnity || !session.TryCloseProject())
            return;
        cursorTrail.Hide();
        if (apps)
        {
            LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Close Project");
            apps.SwitchTo(DesktopApplications.App.None, BehaviorSource.ScriptedSystem);
            apps.SetInput(false);
            StartCoroutine(EnterFinal(new FinalReplay(History.Current), cursorTrail.SnapshotCurrentPointer()));
            return;
        }
        playButton.interactable = false;
        fileButton.interactable = false;
        sourceButton.interactable = false;
        autoReplayButton.interactable = false;
        closeProjectButton.interactable = false;
        playLabel.text = "Closed";
        controllerStatus.text = "Project closed. Host session is still active.";
        StartCoroutine(EnterFinal());
    }

    private IEnumerator EnterFinal(FinalReplay replay = null, Vector2[] pointer = null)
    {
        cameraSequence.SetObservationInput(false);
        Cursor.visible = false;
        cameraSequence.StopRoomAudio();
        yield return new WaitForSeconds(0.8f);
        yield return cameraSequence.Blackout();
        if (apps)
            apps.gameObject.SetActive(false);
        else
        {
            replayControllerPanel.SetActive(false);
            editorPanel.SetActive(false);
            desktopPanel.SetActive(false);
        }
        cameraSequence.HoldAtBed();
        Debug.Log($"[Flow] Final, loop {session.LoopCount}, attempt {session.Attempt} (Close Project)", this);
        if (!apps)
        {
            yield return cameraSequence.OpenEyes();
            yield break;
        }
        apps.ResetWindows();
        apps.gameObject.SetActive(true);
        yield return cameraSequence.ReplayBedroom(replay);
        yield return new WaitForSeconds(0.7f);
        cameraSequence.Clicks.Play();
        apps.SwitchTo(DesktopApplications.App.Camera, BehaviorSource.ScriptedSystem);
        yield return new WaitForSeconds(2.4f);
        yield return cameraSequence.ApproachFeed(apps.FeedRect);
        // Bind on the same frame that ShowEnding enables Exit and starts the recorded cursor.
        var presentation = ending.ShowEnding(pointer);
        while (presentation.MoveNext())
            yield return presentation.Current;
        cameraSequence.Clicks.BindEnding();

    }

    private void ToggleFile()
    {
        if (!CanUseEditor)
            return;
        bool opening = !fileContents.gameObject.activeSelf;
        gamePreview.gameObject.SetActive(!opening);
        fileContents.gameObject.SetActive(opening);
        fileButtonLabel.text = opening ? "Close File" : "session.txt";
        if (opening)
        {
            session.InspectFile();
            RefreshFile();
        }
        if (session.Stage != StoryStage.Stage2)
            pauseReplayButton.gameObject.SetActive(session.ReadHistory);
    }

    private void RefreshFile()
    {
        if (session.Stage == StoryStage.Stage2)
        {
            fileContents.text = $"session.txt   /   Layer {session.Layer:00}\n\n" +
                $"Previous session   /   Run Project   +{session.PreviousRunTime:0.0}s";
            return;
        }
        string content = $"session.txt\n\nLayer {session.Layer:00}";
        if (session.Stage != StoryStage.Prologue)
            content += $"\n\nPrevious session\nUnity Editor / Run Project   +{session.PreviousRunTime:0.0}s";
        if (session.Stage == StoryStage.Stage1)
            content += session.ReplayPaused ? "\nReplay   Paused" : "\nReplay   Active";
        fileContents.text = content;
    }

    private void PauseReplay()
    {
        // The same secondary button dismisses a historical launch only on Layer 02.
        if (CanUseEditor && session.CancelRecordedRun())
        {
            RefreshController();
            return;
        }
        if (!CanUseEditor || !session.TryPauseReplay())
            return;
        pauseLabel.text = "Paused";
        pauseReplayButton.interactable = false;
        RefreshFile();
    }

    internal void LaunchProject()
    {
        if (!CanUseUnity || !session.TryRun())
            return;

        float now = Time.time;
        if (apps)
        {
            CapturePress();
            LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Run Project");
            cursorTrail.Finish(now, session.LoopCount, cameraSequence.WakeTime);
            apps.SetInput(false);
            StartCoroutine(EnterBedroom(session.LoopCount, now - cameraSequence.WakeTime));
            return;
        }
        cursorTrail.Finish(now);
        playLabel.text = "Launching...";
        playButton.interactable = false;
        fileButton.interactable = false;
        pauseReplayButton.gameObject.SetActive(false);
        if (replayControllerPanel)
            replayControllerPanel.SetActive(false);
        fileContents.gameObject.SetActive(false);
        gamePreview.gameObject.SetActive(true);
        if (session.Stage == StoryStage.Stage2)
        {
            gamePreview.sizeDelta = previewSize;
            gamePreview.anchoredPosition = previewPosition;
        }
        StartCoroutine(EnterBedroom(session.LoopCount, now - loopStarted));
    }

    private IEnumerator EnterBedroom(int departingLoop, float liveRunTime)
    {
        yield return cameraSequence.EnterMonitor(apps ? apps.BedroomPreview : null);
        if (!session.Arrive(departingLoop, liveRunTime))
            yield break;

        ceiling.sharedMaterial = loopTwoCeiling;
        if (apps)
            apps.SwitchTo(DesktopApplications.App.None, BehaviorSource.ScriptedSystem);
        ResetDesktop();
        Debug.Log($"[Flow] {session.Stage}, loop {session.LoopCount}, attempt {session.Attempt}", this);
        yield return cameraSequence.WakeFromBed();
    }
}
