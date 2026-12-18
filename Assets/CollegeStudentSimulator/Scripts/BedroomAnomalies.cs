using System.Collections.Generic;
using UnityEngine;

// Keep only the newest valid evidence of each kind from completed loops.
internal sealed class BedroomAnomalies
{
    internal enum Kind { Phone, Door, Steps, Knock, Voice, Inversion, Poster, Light }
    private static readonly Kind[] Presence = { Kind.Phone, Kind.Steps, Kind.Knock, Kind.Voice, Kind.Poster, Kind.Light };
    private static readonly Kind[] Supplements = { Kind.Steps, Kind.Inversion, Kind.Poster, Kind.Light };
    private readonly Dictionary<Kind, (int loop, BedroomEvent entry)> evidence = new();
    private readonly HashSet<Kind> available = new();
    private readonly CameraSequence room;
    private readonly AudioClip[] steps;
    private readonly DoorInteraction door;
    private readonly AudioSource echo;
    private ProjectSession session;
    private int loop;
    private BedroomHistory.Decision? dialogue;
    private bool visitedDialogue;
    internal bool DialogueReplayEnabled => session?.Stage == StoryStage.Stage2 && session.LoopCount == loop &&
        !session.IsEntering && session.AutoReplay && session.InputSource == DesktopInputSource.Recorded;
    private float invertedUntil;
    private readonly Renderer wallPrint;
    private readonly Light roomLight;
    private readonly MaterialPropertyBlock originalPrint = new();
    private readonly MaterialPropertyBlock tintedPrint = new();
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private Kind? environment;
    private bool originalLightEnabled;
    private int remainingLightToggles;
    private float restoreAt;

    internal BedroomAnomalies(CameraSequence room, AudioClip[] steps, DoorInteraction door, Renderer wallPrint, Light roomLight)
    {
        this.room = room;
        this.steps = steps;
        this.door = door;
        this.wallPrint = wallPrint;
        this.roomLight = roomLight;
        var emitter = new GameObject("Historical room audio");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(emitter, room.gameObject.scene);
        echo = emitter.AddComponent<AudioSource>();
        echo.playOnAwake = false;
        echo.spatialBlend = 1f;
        echo.dopplerLevel = 0f;
        echo.minDistance = 0.9f;
        echo.maxDistance = 9f;
        echo.volume = 0.42f;
    }

    internal void Begin(ProjectSession value, BedroomHistory.Loop previous)
    {
        if (session == value && loop == value.LoopCount)
            return;
        Clear();
        if (previous == null || (value.Stage != StoryStage.Stage1 && value.Stage != StoryStage.Stage2))
        {
            evidence.Clear();
            dialogue = null;
        }
        if (value.Stage != StoryStage.Stage1 && value.Stage != StoryStage.Stage2)
            return;
        session = value;
        loop = value.LoopCount;
        visitedDialogue = false;
        if (previous != null)
        {
            foreach (var e in previous.Events)
            {
                if (e.Action == BedroomAction.Footstep && e.Source == BehaviorSource.ScriptedSystem && StepClip(e.Detail))
                    evidence[Kind.Steps] = (previous.Id, e);
                if (e.Action == BedroomAction.Knock && e.Source == BehaviorSource.ScriptedSystem && door.KnockClip.name == e.Detail)
                    evidence[Kind.Knock] = (previous.Id, e);
                if (e.Action == BedroomAction.VoicePlayed && e.Source == BehaviorSource.ScriptedSystem && door.VoiceClip(e.Detail))
                    evidence[Kind.Voice] = (previous.Id, e);
            }
            if (previous.LiveDoorOpened is BedroomEvent opened)
                evidence[Kind.Door] = (previous.Id, opened);
            if (previous.LiveDialogueChoice is BedroomEvent choice)
                dialogue = new BedroomHistory.Decision(previous, choice);
            if (previous.PhoneDecision is BedroomEvent phone && phone.Action == BedroomAction.PhoneReply &&
                PhoneInteraction.IsReplyText(phone.Detail))
                evidence[Kind.Phone] = (previous.Id, phone);
        }
        var order = value.Stage == StoryStage.Stage1 ? Presence : Supplements;
        if (evidence.ContainsKey(Kind.Phone))
            available.Add(Kind.Phone);
        if (value.Stage == StoryStage.Stage2 && evidence.ContainsKey(Kind.Door))
            available.Add(Kind.Door);
        // Keep the original attempt rotation. Re-visiting Phone in Presence costs no slot.
        if ((value.Stage == StoryStage.Stage1 ||value.Stage == StoryStage.Stage2) &&roomLight && roomLight.enabled)
            available.Add(Kind.Light);

        int limit = available.Count + Mathf.Clamp(value.Attempt, 1, 3);
        for (int i = 0; i < order.Length && available.Count < limit; i++)
        {
            var kind = order[(value.Attempt - 1 + i) % order.Length];
            bool environmental = value.Attempt >= 3 &&
                ((kind == Kind.Poster && wallPrint && wallPrint.sharedMaterial && wallPrint.sharedMaterial.HasProperty(BaseColor)) ||
                (kind == Kind.Light && roomLight && roomLight.enabled));
            if (kind == Kind.Inversion || environmental || evidence.ContainsKey(kind))
                available.Add(kind);
        }
        Trace($"{value.Stage}; previous Loop {previous?.Id.ToString() ?? "none"}; Phone={Source(Kind.Phone)}; " +
            $"Door={Source(Kind.Door)}; Dialogue={DialogueSource()}; selected=[{string.Join(", ", available)}].");
    }

    private string Source(Kind kind) => evidence.TryGetValue(kind, out var item)
        ? $"{item.entry.Detail} (Loop {item.loop})" : "no matching live record";

    private void Trace(string message) =>
        Debug.Log($"[Anomaly] Loop {loop}, Attempt {session.Attempt}: {message}", room);

    private string DialogueSource() => dialogue is BedroomHistory.Decision d
        ? $"{(d.Event.Action == BedroomAction.DialogueSkipped ? "Skip" : d.Event.Detail)} (Loop {d.LoopId})"
        : "no matching live record";

    internal BedroomEvent? BeginDialogue()
    {
        if (session?.Stage != StoryStage.Stage2)
            return null;
        visitedDialogue = true;
        if (!dialogue.HasValue || !DialogueReplayEnabled)
        {
            Trace("Dialogue skipped: " + (!dialogue.HasValue ? "no matching live record." : "recorded replay inactive."));
            return null;
        }
        Trace($"Dialogue queued: {DialogueSource()}; waiting for greeting and reply buttons.");
        return dialogue.Value.Event;
    }

    internal void FinishDialogue(bool manual)
    {
        if (session?.Stage == StoryStage.Stage2)
            Trace(manual ? "Dialogue skipped: player answered first." :
                $"Dialogue triggered: {DialogueSource()}.");
    }

    internal void LeftBed(bool viewed, bool allowsKnock)
    {
        if (session?.Stage != StoryStage.Stage2)
            return;
        if (available.Remove(Kind.Phone))
            Trace(viewed ? "Phone skipped: player answered first." : "Phone skipped: player left without viewing.");
        if (!allowsKnock && available.Remove(Kind.Door))
            Trace("Door skipped: phone choice suppressed the knock.");
    }

    internal void ReachedDesk(bool knocked, bool approached)
    {
        if (session?.Stage != StoryStage.Stage2)
            return;
        if (!visitedDialogue)
            Trace("Dialogue skipped: " + (!knocked ? "no knock this loop." :
                !approached ? "player did not visit the door." : "door remained closed."));
        if (!available.Remove(Kind.Door))
            return;
        Trace(!knocked ? "Door skipped: phone choice suppressed the knock." :
            !approached ? "Door skipped: player went directly to desk." :
            room.History.Current.LiveDoorOpened.HasValue ? "Door skipped: player opened it first." :
            "Door skipped: player left before the takeover delay elapsed.");
    }

    internal void LeaveNode()
    {
        invertedUntil = 0f;
        if (echo.isPlaying)
            echo.Stop();
        RestoreEnvironment();
    }

    internal void Clear()
    {
        LeaveNode();
        session = null;
        available.Clear();
    }

    internal void Dispose()
    {
        RestoreEnvironment();
        if (echo)
            UnityEngine.Object.Destroy(echo.gameObject);
    }

    private bool Ready(Kind kind)
    {
        if (session == null || session.LoopCount != loop || session.IsEntering || !available.Contains(kind))
            return false;
        if (session.Stage == StoryStage.Stage1)
            return !session.ReplayPaused;
        bool authored = kind == Kind.Inversion || kind == Kind.Light || kind == Kind.Poster;
        return session.Stage == StoryStage.Stage2 && (authored ||
            session.AutoReplay && session.InputSource == DesktopInputSource.Recorded);
    }

    internal void ObserveEnvironment(bool lying, bool seated, float nodeTime)
    {
        if (environment.HasValue)
        {
            if (Time.time < restoreAt)
                return;
            if (environment == Kind.Light && roomLight && remainingLightToggles > 0)
            {
                roomLight.enabled = !roomLight.enabled;
                remainingLightToggles--;
                restoreAt = Time.time + (roomLight.enabled ? 0.20f : 0.14f);
            }
            else
                RestoreEnvironment();
            return;
        }
        if (!seated && (nodeTime < 2.8f || echo.isPlaying))
            return;
        if (lying && Take(Kind.Poster))
        {
            wallPrint.GetPropertyBlock(originalPrint);
            wallPrint.GetPropertyBlock(tintedPrint);
            var color = originalPrint.HasColor(BaseColor) ? originalPrint.GetColor(BaseColor) :
                wallPrint.sharedMaterial.GetColor(BaseColor);
            tintedPrint.SetColor(BaseColor, Color.Lerp(color, new Color(color.grayscale, color.grayscale, color.grayscale, color.a), 0.55f));
            wallPrint.SetPropertyBlock(tintedPrint);
            environment = Kind.Poster;
            restoreAt = Time.time + 1.2f;
            room.Record(BedroomAction.Anomaly, BehaviorSource.SystemAnomaly, wallPrint.transform, "Poster faded");
        }
        else if (seated && roomLight && roomLight.enabled && Take(Kind.Light))
        {
            bool flicker = session.Stage == StoryStage.Stage1;
            originalLightEnabled = roomLight.enabled;
            roomLight.enabled = false;
            remainingLightToggles = flicker ? 2 : 0;
            restoreAt = Time.time + (flicker ? 0.14f : 2f);
            environment = Kind.Light;
            room.Record(BedroomAction.Anomaly, BehaviorSource.SystemAnomaly, roomLight.transform,
                flicker ? "Room light flickered" : "Room light switched off");
        }
    }

    private void RestoreEnvironment()
    {
        if (environment == Kind.Light && roomLight)
            roomLight.enabled = originalLightEnabled;
        if (environment == Kind.Poster && wallPrint)
            wallPrint.SetPropertyBlock(originalPrint.isEmpty ? null : originalPrint);
        environment = null;
    }

    private bool Take(Kind kind)
    {
        if (!Ready(kind))
            return false;
        available.Remove(kind);
        return true;
    }

    internal bool TryPhone(StoryStage stage, out string text)
    {
        text = null;
        if (session?.Stage != stage || !Take(Kind.Phone))
            return false;
        var phone = evidence[Kind.Phone].entry;
        text = phone.Detail;
        Mark(Kind.Phone, phone);
        return true;
    }

    internal bool TryOpenDoor(bool actionable)
    {
        if (!actionable || session?.Stage != StoryStage.Stage2 || !Take(Kind.Door))
            return false;
        Mark(Kind.Door, evidence[Kind.Door].entry);
        return true;
    }

    private AudioClip StepClip(string name)
    {
        foreach (var clip in steps)
            if (clip.name == name)
                return clip;
        return null;
    }

    internal void TryEcho(Kind kind, StoryStage stage)
    {
        if (session?.Stage != stage || echo.isPlaying || !Take(kind))
            return;
        var e = evidence[kind].entry;
        echo.transform.position = e.Position;
        echo.clip = kind == Kind.Steps ? StepClip(e.Detail) : kind == Kind.Knock ? door.KnockClip : door.VoiceClip(e.Detail);
        echo.volume = kind == Kind.Steps && stage == StoryStage.Stage2 ? 0.30f : 0.55f;
        echo.Play();
        Mark(kind, e);
    }

    internal float HorizontalSign(float nodeTime, float horizontalDelta)
    {
        if (nodeTime >= 1.0f && Mathf.Abs(horizontalDelta) > 0.001f && Take(Kind.Inversion))
        {
            invertedUntil = Time.time + 1.5f;
            room.Record(BedroomAction.Anomaly, BehaviorSource.SystemAnomaly, room.transform, "Horizontal look inversion");
        }
        return Time.time < invertedUntil ? -1f : 1f;
    }

    private void Mark(Kind kind, BedroomEvent e)
    {
        if (kind == Kind.Phone || kind == Kind.Door)
            Trace($"{kind} triggered from Loop {evidence[kind].loop}.");
        room.History.Record(new BedroomEvent(Time.time - room.WakeTime, BedroomAction.Anomaly,
            BehaviorSource.HistoricalReplay, e.Target, kind + " / " + e.Detail, e.Position));
    }
}
