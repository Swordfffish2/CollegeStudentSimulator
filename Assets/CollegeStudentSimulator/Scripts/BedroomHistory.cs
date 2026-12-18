using System.Collections.Generic;
using UnityEngine;

public enum BehaviorSource { LiveInput, HistoricalReplay, ScriptedSystem, SystemAnomaly }

public enum BedroomAction
{
    MovementChosen, MovementStarted, Footstep, PhoneNotification, PhoneOpened, PhoneReply, PhoneIgnored,
    PhoneNotViewed, PhoneClosed, Knock, DoorApproached, KnockIgnored, DoorSkipped, DoorOpened,
    DoorClosed, DialogueStarted, VoicePlayed, DialogueReply, DialogueSkipped, DialogueEnded,
    AppOpened, AppClosed, DesktopCommand, Anomaly
}

public readonly struct BedroomEvent
{
    public readonly float Seconds;
    public readonly BedroomAction Action;
    public readonly BehaviorSource Source;
    public readonly string Target;
    public readonly string Detail;
    public readonly Vector3 Position;
    public bool IsLivePhoneDecision => Source == BehaviorSource.LiveInput &&
        (Action == BedroomAction.PhoneIgnored || Action == BedroomAction.PhoneNotViewed || Action == BedroomAction.PhoneReply);

    public BedroomEvent(float seconds, BedroomAction action, BehaviorSource source, string target,
        string detail, Vector3 position)
    {
        Seconds = seconds;
        Action = action;
        Source = source;
        Target = target;
        Detail = detail;
        Position = position;
    }
}

public sealed class BedroomHistory
{
    public readonly struct Decision
    {
        public readonly int LoopId;
        public readonly StoryStage Stage;
        public readonly BedroomEvent Event;

        internal Decision(Loop loop, BedroomEvent entry)
        {
            LoopId = loop.Id;
            Stage = loop.Stage;
            Event = entry;
        }
    }

    public sealed class Loop
    {
        private readonly List<BedroomEvent> events = new List<BedroomEvent>();
        private int anomalyCount;
        public int Id { get; }
        public StoryStage Stage { get; }
        public IReadOnlyList<BedroomEvent> Events { get; }
        public BedroomEvent? PhoneDecision { get; private set; }

        internal BedroomEvent? LiveDoorOpened { get; private set; }
        internal BedroomEvent? LiveDialogueChoice { get; private set; }

        internal Loop(int id, StoryStage stage)
        {
            Id = id;
            Stage = stage;
            Events = events.AsReadOnly();
        }

        internal void Add(BedroomEvent entry)
        {
            if (entry.Action == BedroomAction.DoorOpened && entry.Source == BehaviorSource.LiveInput)
                LiveDoorOpened = entry;
            if (entry.Source == BehaviorSource.LiveInput && (entry.Action == BedroomAction.DialogueSkipped ||
                (entry.Action == BedroomAction.DialogueReply && DoorInteraction.IsReplyText(entry.Detail))))
                LiveDialogueChoice = entry;
            if (entry.IsLivePhoneDecision)
                PhoneDecision = entry;
            // Allow three auxiliary markers plus Phone and Door without displacing normal history.
            if (entry.Action == BedroomAction.Anomaly)
            {
                if (anomalyCount >= 5)
                    return;
                anomalyCount++;
            }
            else if (events.Count - anomalyCount >= 96)
                return;
            events.Add(entry);
        }
    }

    public Loop First { get; private set; }
    public Loop Previous { get; private set; }
    public Loop Current { get; private set; }
    private readonly List<Decision> decisions = new List<Decision>(48);
    public IReadOnlyList<Decision> RecentDecisions { get; }

    public BedroomHistory()
    {
        RecentDecisions = decisions.AsReadOnly();
    }

    internal void Begin(int id, StoryStage stage)
    {
        if (Current != null && id <= Current.Id)
            return;
        Previous = Current;
        Current = new Loop(id, stage);
        if (First == null)
            First = Current;
    }

    internal void Record(BedroomEvent entry)
    {
        if (Current == null || (entry.IsLivePhoneDecision && Current.PhoneDecision.HasValue))
            return;
        Current.Add(entry);
        if (entry.Source != BehaviorSource.LiveInput)
            return;
        switch (entry.Action)
        {
            case BedroomAction.PhoneReply:
            case BedroomAction.PhoneIgnored:
            case BedroomAction.PhoneNotViewed:
            case BedroomAction.KnockIgnored:
            case BedroomAction.DoorSkipped:
            case BedroomAction.DialogueReply:
            case BedroomAction.DialogueSkipped:
                if (decisions.Count == 48)
                    decisions.RemoveAt(0);
                decisions.Add(new Decision(Current, entry));
                break;
        }
    }
}
