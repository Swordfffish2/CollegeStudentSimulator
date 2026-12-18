using System.Text;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Presents the four authored windows. ProjectSession owns all puzzle state.
public sealed class DesktopApplications : MonoBehaviour
{
    public enum App { None, Unity, Files, Replay, Camera }
    [System.Serializable]
    private class Window
    {
        public Button icon;
        public GameObject panel;
        public Button close;
    }

    [SerializeField] private Window unity, files, replay, cameraApp;
    [SerializeField] private Button openProject;
    [SerializeField] private GameObject projectName;
    [SerializeField] private RectTransform bedroomPreview;
    internal RectTransform FeedRect => cameraFeed.rectTransform;
    internal RectTransform BedroomPreview => bedroomPreview;
    [SerializeField] private Button run, cancel, disconnect;
    [SerializeField] private Button pause, recorded, live, automatic;
    [SerializeField] private TMP_Text replayStatus, automaticLabel;
    [SerializeField] private Button sessionFile, historyFile, inputFile, back;
    [SerializeField] private GameObject fileList;
    [SerializeField] private RectTransform viewer;
    [SerializeField] private TMP_Text fileTitle, content;
    [SerializeField] private Camera virtualWebcam;
    [SerializeField] private RawImage cameraFeed;
    [SerializeField] private GameObject placeholder;

    private DesktopUI owner;
    private ScrollRect scroll;
    private CanvasGroup input;
    public App Current { get; private set; }
    private bool readingSession;
    private bool projectOpen;
    private RectTransform pendingPreview, upperLid, lowerLid;
    private Button desktopCancel;
    private float pendingSince;
    private readonly System.Collections.Generic.List<(Button, UnityAction)> listeners = new();

    internal void Bind(DesktopUI desktop)
    {
        owner = desktop;
        input = gameObject.AddComponent<CanvasGroup>();
        SetInput(false);
        BindWindow(unity, App.Unity);
        BindWindow(files, App.Files);
        BindWindow(replay, App.Replay);
        BindWindow(cameraApp, App.Camera);
        Listen(openProject, () => {
            if (!owner.CanOperate || Current != App.Unity || projectOpen)
                return;
            projectOpen = true;
            owner.LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, "Open Project");
            Refresh();
        });
        Listen(run, owner.LaunchProject);
        Listen(cancel, owner.CancelPending);
        ConfigurePendingPreview();
        Listen(disconnect, owner.CloseProject);
        Listen(pause, owner.PauseFromController);
        Listen(recorded, () => owner.SelectSource(DesktopInputSource.Recorded));
        Listen(live, () => owner.SelectSource(DesktopInputSource.Live));
        Listen(automatic, owner.ToggleAutomatic);
        Listen(sessionFile, () => OpenFile("session.txt"));
        Listen(historyFile, () => OpenFile("history.log"));
        Listen(inputFile, () => OpenFile("recorded_input"));
        Listen(back, () => {
            if (owner.CanOperate && Current == App.Files && viewer.gameObject.activeSelf)
            {
                owner.DesktopClick();
                FileList();
            }
        });
        // Keep the monitor surface out of the feed rendered into that same surface.
        virtualWebcam.cullingMask &= ~(1 << cameraFeed.gameObject.layer);
        placeholder.SetActive(false);
        ConfigureReader();
        ResetWindows();
    }

    private void Listen(Button button, UnityAction action)
    {
        button.onClick.AddListener(action);
        listeners.Add((button, action));
    }

    private void BindWindow(Window window, App app)
    {
        Listen(window.icon, () => { if (owner.CanOperate) SwitchTo(app, BehaviorSource.LiveInput); });
        Listen(window.close, () => {
            if (owner.CanOperate && Current == app)
                SwitchTo(App.None, BehaviorSource.LiveInput);
        });
    }

    private void OnDestroy()
    {
        foreach (var (button, action) in listeners)
            if (button)
                button.onClick.RemoveListener(action);
    }

    public void SetInput(bool enabled)
    {
        if (input.interactable == enabled && input.blocksRaycasts == enabled)
            return;
        input.interactable = input.blocksRaycasts = enabled;
    }

    internal void ResetWindows()
    {
        Current = App.None;
        projectOpen = false;
        ApplyWindows();
        FileList();
        Refresh();
    }

    internal void SwitchTo(App app, BehaviorSource source)
    {
        // A queued historical Run can reveal the preview even from the Unity landing page.
        if (app == App.Unity && owner.Session.RecordedRunPending)
            projectOpen = true;
        else if (Current != app)
            projectOpen = false;
        if (Current == app)
            return;
        if (Current != App.None)
            owner.LogDesktop(BedroomAction.AppClosed, source, Current.ToString());
        if (app != App.None && source == BehaviorSource.LiveInput)
            owner.BeginDesktopSession();
        if (source == BehaviorSource.LiveInput)
            owner.DesktopClick();
        Current = app;
        ApplyWindows();
        FileList();
        if (app != App.None)
            owner.LogDesktop(BedroomAction.AppOpened, source, app.ToString());
        Refresh();
    }

    private void ApplyWindows()
    {
        unity.panel.SetActive(Current == App.Unity);
        files.panel.SetActive(Current == App.Files);
        replay.panel.SetActive(Current == App.Replay);
        cameraApp.panel.SetActive(Current == App.Camera);
        virtualWebcam.enabled = Current == App.Camera;
    }

    // The authored render target is the default when returning to the virtual feed.
    public void SetCameraFeed(Texture texture) =>
        cameraFeed.texture = texture ? texture : virtualWebcam.targetTexture;

    internal void Refresh()
    {
        var s = owner.Session;
        bool pending = s.RecordedRunPending;
        if (pending && !pendingPreview.gameObject.activeSelf)
        {
            pendingSince = Time.time;
            AnimatePending();
        }
        pendingPreview.gameObject.SetActive(pending);
        desktopCancel.gameObject.SetActive(pending && Current != App.Unity);
        openProject.gameObject.SetActive(!projectOpen);
        projectName.SetActive(!projectOpen);
        bedroomPreview.gameObject.SetActive(projectOpen);
        run.gameObject.SetActive(projectOpen && !pending && !s.CanCloseProject && s.Stage != StoryStage.Final);
        cancel.gameObject.SetActive(projectOpen && pending);
        disconnect.gameObject.SetActive(projectOpen && s.CanCloseProject);
        run.interactable = !s.IsEntering;
        pause.interactable = s.CanPauseFromController;
        recorded.interactable = live.interactable = automatic.interactable = s.CanUseReplayController;
        automaticLabel.text = s.AutoReplay ? "ON" : "OFF";
        Tint(recorded, s.InputSource == DesktopInputSource.Recorded);
        Tint(live, s.InputSource == DesktopInputSource.Live);
        Tint(automatic, s.AutoReplay);
        replayStatus.text = ReplayDescription(s);
        if (Current == App.Files && readingSession)
            ShowContent(SessionText());
    }

    private void ConfigurePendingPreview()
    {
        pendingPreview = new GameObject("Pending run preview", typeof(RectTransform)).GetComponent<RectTransform>();
        pendingPreview.SetParent(bedroomPreview, false);
        pendingPreview.anchorMin = Vector2.zero;
        pendingPreview.anchorMax = Vector2.one;
        pendingPreview.offsetMin = pendingPreview.offsetMax = Vector2.zero;
        upperLid = Lid("Upper lid");
        lowerLid = Lid("Lower lid");
        var status = new GameObject("Pending status", typeof(RectTransform)).AddComponent<TextMeshProUGUI>();
        status.rectTransform.SetParent(pendingPreview, false);
        status.rectTransform.anchorMin = Vector2.zero;
        status.rectTransform.anchorMax = new Vector2(1f, 0f);
        status.rectTransform.pivot = new Vector2(0.5f, 0f);
        status.rectTransform.sizeDelta = new Vector2(0f, 30f);
        status.fontSize = 17f;
        status.alignment = TextAlignmentOptions.Center;
        status.text = "Run pending";
        status.raycastTarget = false;
        pendingPreview.gameObject.SetActive(false);

        // Keep the existing cancellation available even if the player switches away from Unity.
        desktopCancel = Instantiate(cancel, transform);
        desktopCancel.name = "Cancel pending run";
        var rect = (RectTransform)desktopCancel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 0f);
        rect.sizeDelta = new Vector2(180f, 38f);
        rect.anchoredPosition = new Vector2(-10f, 5f);
        Listen(desktopCancel, owner.CancelPending);
    }

    private RectTransform Lid(string label)
    {
        var image = new GameObject(label, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(pendingPreview, false);
        image.color = Color.black;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    private void Update()
    {
        if (pendingPreview && pendingPreview.gameObject.activeInHierarchy)
            AnimatePending();
    }

    private void AnimatePending()
    {
        float phase = (Time.time - pendingSince) % 4.8f;
        float open = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 1.8f, phase)) *
                     (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3.7f, 4.8f, phase)));
        float height = 0.5f - open * 0.48f;
        upperLid.anchorMin = new Vector2(0f, 1f - height);
        upperLid.anchorMax = Vector2.one;
        lowerLid.anchorMin = Vector2.zero;
        lowerLid.anchorMax = new Vector2(1f, height);
        upperLid.offsetMin = upperLid.offsetMax = lowerLid.offsetMin = lowerLid.offsetMax = Vector2.zero;
    }

    private static void Tint(Button button, bool selected)
    {
        Color normal = selected ? new Color(0.53f, 0.68f, 0.78f) : new Color(0.91f, 0.93f, 0.94f);
        var colors = button.colors;
        colors.normalColor = colors.selectedColor = normal;
        colors.highlightedColor = Color.Lerp(normal, Color.white, 0.15f);
        colors.disabledColor = new Color(0.72f, 0.74f, 0.76f, 0.65f);
        button.colors = colors;
    }

    private static string ReplayDescription(ProjectSession s)
    {
        switch (s.Stage)
        {
            case StoryStage.Prologue: return "Recording";
            case StoryStage.Stage1: return s.ReplayPaused ? "Paused" : "Independent replay";
            case StoryStage.Stage2:
                if (s.RecordedRunPending) return "Run pending";
                if (!s.AutoReplay) return "Off";
                return s.InputSource == DesktopInputSource.Live ? "Trail only" : "Recorded input";
            default: return "Disconnected";
        }
    }

    private void ConfigureReader()
    {
        viewer.gameObject.AddComponent<RectMask2D>();
        scroll = viewer.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewer;
        scroll.content = content.rectTransform;
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 28f;
        viewer.GetComponent<Image>().raycastTarget = true;
        content.richText = false;
        content.alignment = TextAlignmentOptions.TopLeft;
        var rect = content.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
    }

    private void FileList()
    {
        readingSession = false;
        fileTitle.text = "File Explorer";
        fileList.SetActive(true);
        viewer.gameObject.SetActive(false);
        back.gameObject.SetActive(false);
    }

    private void OpenFile(string name)
    {
        if (!owner.CanOperate || Current != App.Files || !fileList.activeSelf)
            return;
        owner.LogDesktop(BedroomAction.DesktopCommand, BehaviorSource.LiveInput, name);
        readingSession = name == "session.txt";
        if (readingSession)
            owner.Session.InspectFile();
        fileList.SetActive(false);
        viewer.gameObject.SetActive(true);
        back.gameObject.SetActive(true);
        fileTitle.text = name;
        bool narrative = readingSession || name == "history.log";
        content.lineSpacing = narrative ? 16f : 0f;
        content.margin = narrative ? new Vector4(8f, 12f, 8f, 8f) : Vector4.zero;
        ShowContent(readingSession ? SessionText() : name == "history.log"
            ? HistoryText(owner.History) : owner.Trail.DescribePreviousInput());
    }

    private void ShowContent(string value)
    {
        content.text = value;
        var rect = content.rectTransform;
        float height = content.GetPreferredValues(value, rect.rect.width, Mathf.Infinity).y;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Mathf.Max(viewer.rect.height, height + 24f));
        scroll.StopMovement();
        rect.anchoredPosition = Vector2.zero;
    }

    private string SessionText()
    {
        var s = owner.Session;
        string heading = $"SESSION / LAYER {s.Layer:00}\n\n";
        switch (s.Stage)
        {
            case StoryStage.Stage1:
                return heading + (s.ReplayPaused
                    ? "Replay: Paused\n\nThe previous session has fallen silent."
                    : "Replay: Active\n\nThe previous session is still running.\nStarting another project will not terminate it.");
            case StoryStage.Stage2:
                string state = $"Input Source: {s.InputSource}\nAuto Replay: {(s.AutoReplay ? "Enabled" : "Disabled")}";
                string clue = s.InputSource == DesktopInputSource.Recorded && s.AutoReplay
                    ? "Multiple input sources detected.\nYour actions may not be your own."
                    : s.CanCloseProject ? "Only your input remains." : "A trace of the previous session remains.";
                return heading + state + "\n\n" + clue;
            case StoryStage.Prologue:
                return heading + "Recording\n\nThis is the first session.";
            default:
                return heading + "Disconnected";
        }
    }

    internal static string HistoryText(BedroomHistory history)
    {
        if (history.Previous == null)
            return "No historical data available.";

        // Each stored loop starts at wakeTime. Reserve its first line for that real boundary.
        var text = new StringBuilder("PREVIOUS SESSION\n\n00:00 — Woke up.");
        var highlights = history.Previous.Events
            .Select((entry, index) => (entry, index, line: DescribeEvent(entry)))
            .Where(item => item.line.text != null)
            .GroupBy(item => item.line.text)
            .Select(group => group.First())
            .OrderBy(item => item.line.priority)
            .ThenBy(item => item.index)
            .Take(7)
            .OrderBy(item => item.index);
        foreach (var item in highlights)
        {
            int seconds = Mathf.Max(0, Mathf.FloorToInt(item.entry.Seconds));
            text.Append($"\n{seconds / 60:00}:{seconds % 60:00} — {item.line.text}");
        }
        return text.ToString();
    }

    private static (int priority, string text) DescribeEvent(BedroomEvent entry)
    {
        switch (entry.Action)
        {
            case BedroomAction.PhoneNotification: return (2, "Received a message.");
            case BedroomAction.PhoneReply: return (0, (entry.Source == BehaviorSource.HistoricalReplay ? "The phone replied: " : "Replied: ") + entry.Detail);
            case BedroomAction.PhoneIgnored: return (0, "Read the message without replying.");
            case BedroomAction.PhoneNotViewed: return (0, "Left the message unread.");
            case BedroomAction.Knock: return (2, "Heard a knock.");
            case BedroomAction.KnockIgnored: return (1, "Ignored the knock.");
            case BedroomAction.DoorSkipped: return (1, "Left the door closed.");
            case BedroomAction.DoorOpened: return (1, entry.Source == BehaviorSource.HistoricalReplay ? "The door opened on its own." : "Opened the door.");
            case BedroomAction.DialogueReply: return (0, "Told my roommate: " + entry.Detail);
            case BedroomAction.DialogueSkipped: return (0, "Ended the conversation early.");
            case BedroomAction.MovementStarted when entry.Target == "Desk_Sitting":
                return (2, "Walked to the desk.");
            case BedroomAction.AppOpened when entry.Source == BehaviorSource.LiveInput:
                return (entry.Detail == "Unity" ? 2 : 3, "Opened " + entry.Detail + ".");
            case BedroomAction.DesktopCommand:
                switch (entry.Detail)
                {
                    case "Run Project": return (0, "Ran the project.");
                    case "Run requested": return (1, "The previous session requested a run.");
                    case "Cancel Run": return (1, "Cancelled the run.");
                    case "Pause Replay": return (1, "Paused the replay.");
                    case "Close Project": return (0, "Closed the project.");
                    case "Open Project": return (3, "Opened the project.");
                    case "history.log": case "session.txt": case "recorded_input":
                        return (3, "Read " + entry.Detail + ".");
                }
                break;
        }
        return (0, null);
    }
}
