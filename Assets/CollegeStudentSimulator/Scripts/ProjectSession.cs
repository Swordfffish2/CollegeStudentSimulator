public enum StoryStage
{
    Prologue = 0,
    Stage1 = 1,
    Stage2 = 2,
    Final = 3
}

public enum DesktopInputSource
{
    Recorded,
    Live
}

// Each new bedroom gets a fresh entry ID, including retries of the same layer.
public sealed class ProjectSession
{
    public StoryStage Stage { get; private set; } = StoryStage.Prologue;
    // In the file, Layer measures puzzle progress. It stays the same on retry.
    public int Layer => (int)Stage;
    public int LoopCount { get; private set; } = 1;
    public int Attempt { get; private set; } = 1;
    public bool ReadHistory { get; private set; }
    public bool ReplayPaused { get; private set; }
    public bool IsEntering { get; private set; }
    public float PreviousRunTime { get; private set; }

    public DesktopInputSource InputSource { get; private set; } = DesktopInputSource.Live;
    public bool AutoReplay { get; private set; }
    public bool RecordedRunPending { get; private set; }
    private bool recordedRunConsumed;
    public bool CanUseReplayController => Stage == StoryStage.Stage2 && !IsEntering;
    public bool CanCloseProject => CanUseReplayController && InputSource == DesktopInputSource.Live && !AutoReplay;

    public void InspectFile()
    {
        if (Stage == StoryStage.Stage1 && !IsEntering)
            ReadHistory = true;
    }

    public bool TryPauseReplay()
    {
        return ReadHistory && TryPauseFromController();
    }

    public bool CanPauseFromController => Stage == StoryStage.Stage1 && !ReplayPaused && !IsEntering;

    public bool TryPauseFromController()
    {
        if (!CanPauseFromController)
            return false;

        ReplayPaused = true;
        return true;
    }

    public bool TryRun()
    {
        if (IsEntering || Stage == StoryStage.Final || RecordedRunPending)
            return false;

        IsEntering = true;
        return true;
    }

    public bool Arrive(int departingLoop, float liveRunTime)
    {
        if (!IsEntering || departingLoop != LoopCount)
            return false;

        StoryStage destination = Stage;
        if (Stage == StoryStage.Prologue)
            destination = StoryStage.Stage1;
        else if (Stage == StoryStage.Stage1 && ReplayPaused)
            destination = StoryStage.Stage2;

        Attempt = destination == Stage ? Attempt + 1 : 1;
        Stage = destination;
        LoopCount++;
        PreviousRunTime = liveRunTime;
        ReadHistory = false;
        ReplayPaused = false;
        if (destination == StoryStage.Stage2)
        {
            InputSource = DesktopInputSource.Recorded;
            AutoReplay = true;
            recordedRunConsumed = false;
            RecordedRunPending = false;
        }
        IsEntering = false;
        return true;
    }

    public void SetInputSource(DesktopInputSource source)
    {
        if (!CanUseReplayController)
            return;
        InputSource = source;
        if (source == DesktopInputSource.Live)
            RecordedRunPending = false;
    }

    public void SetAutoReplay(bool enabled)
    {
        if (!CanUseReplayController)
            return;
        AutoReplay = enabled;
        if (!enabled)
            RecordedRunPending = false;
    }

    public bool TryReplayRun(int replayLoop)
    {
        if (!CanUseReplayController || LoopCount != replayLoop || recordedRunConsumed)
            return false;

        // Consume the timestamp even when blocked. Changing settings cannot revive an old click.
        recordedRunConsumed = true;
        RecordedRunPending = AutoReplay && InputSource == DesktopInputSource.Recorded;
        return RecordedRunPending;
    }

    public bool CancelRecordedRun()
    {
        if (!CanUseReplayController || !RecordedRunPending)
            return false;
        RecordedRunPending = false;
        return true;
    }

    public bool TryCloseProject()
    {
        if (!CanCloseProject)
            return false;
        Stage = StoryStage.Final;
        LoopCount++;
        Attempt = 1;
        return true;
    }
}
