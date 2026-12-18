using System.Linq;

// Copied before HoldAtBed starts the Final history. Never consult First or older decisions.
internal sealed class FinalReplay
{
    private readonly BedroomEvent[] events;
    internal readonly BedroomEvent? PhoneDecision;

    internal FinalReplay(BedroomHistory.Loop loop)
    {
        events = loop?.Events.ToArray() ?? System.Array.Empty<BedroomEvent>();
        PhoneDecision = loop?.PhoneDecision ?? Find(BedroomAction.PhoneReply);
    }

    internal BedroomEvent? Find(BedroomAction action)
    {
        foreach (var entry in events)
            if (entry.Action == action && (entry.Source == BehaviorSource.LiveInput ||
                entry.Source == BehaviorSource.HistoricalReplay &&
                (action == BedroomAction.PhoneReply || action == BedroomAction.DoorOpened)))
                return entry;
        return null;
    }

    internal bool ViewedPhone => PhoneDecision?.Action != BedroomAction.PhoneNotViewed &&
        (Find(BedroomAction.PhoneOpened).HasValue || PhoneDecision.HasValue);

    internal static BehaviorSource Origin(bool recorded) =>
        recorded ? BehaviorSource.HistoricalReplay : BehaviorSource.ScriptedSystem;
}
