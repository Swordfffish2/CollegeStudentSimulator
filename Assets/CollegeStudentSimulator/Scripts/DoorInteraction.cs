using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class DoorInteraction : MonoBehaviour
{
    [SerializeField] private Transform pivot;
    [SerializeField] private AudioSource doorAudio;
    [SerializeField] private AudioClip openSound, closeSound;
    [SerializeField] private AudioSource voice;
    [SerializeField] private AudioClip greeting, goodbye;
    [SerializeField] private GameObject dialogueCanvas, panel;
    [SerializeField] private TMP_Text speaker, subtitle;
    [SerializeField] private Button good, busy, skip;
    [SerializeField, Range(-35f, -15f)] private float openAngle = -30f;

    private Quaternion closed;
    private CameraSequence sequence;
    private bool inDialogue, answered, skipped;
    internal Canvas InteractionCanvas => dialogueCanvas.GetComponentInChildren<Canvas>(true);
    internal AudioClip KnockClip => doorAudio.clip;
    internal AudioClip VoiceClip(string clipName) =>
        greeting.name == clipName ? greeting : goodbye.name == clipName ? goodbye : null;
    internal bool CanOpen => Knocked && !inDialogue && Quaternion.Angle(closed, pivot.localRotation) < 0.1f;
    public bool Knocked { get; private set; }
    internal static bool IsReplyText(string text) => text == "Yeah, I'm good." || text == "I'm a little busy.";

    private void Awake()
    {
        closed = pivot.localRotation;
        good.onClick.AddListener(ReplyGood);
        busy.onClick.AddListener(ReplyBusy);
        skip.onClick.AddListener(Skip);
    }

    private void OnDestroy()
    {
        good.onClick.RemoveListener(ReplyGood);
        busy.onClick.RemoveListener(ReplyBusy);
        skip.onClick.RemoveListener(Skip);
    }

    public bool IsDoor(Collider hit) => hit && hit.transform.IsChildOf(pivot);

    public void ResetDoor()
    {
        inDialogue = answered = skipped = Knocked = false;
        pivot.localRotation = closed;
        doorAudio.Stop();
        voice.Stop();
        dialogueCanvas.SetActive(false);
        panel.SetActive(false);
    }

    public void Knock(CameraSequence owner)
    {
        if (Knocked)
            return;
        sequence = owner;
        Knocked = true;
        doorAudio.PlayOneShot(doorAudio.clip);
        sequence.Record(BedroomAction.Knock, BehaviorSource.ScriptedSystem, doorAudio.transform, doorAudio.clip.name);
    }

    public IEnumerator Visit() => Visit(null);

    internal IEnumerator VisitFromHistory() => Visit(null, BehaviorSource.HistoricalReplay);

    internal IEnumerator Visit(FinalReplay replay) => Visit(replay, replay == null ? BehaviorSource.LiveInput : BehaviorSource.HistoricalReplay);

    private IEnumerator Visit(FinalReplay replay, BehaviorSource openingSource)
    {
        //if (openingSource != BehaviorSource.LiveInput)
            //sequence.Clicks.Play();
        doorAudio.PlayOneShot(openSound);
        sequence.Record(BedroomAction.DoorOpened, openingSource, pivot, openSound.name);
        yield return Turn(closed * Quaternion.Euler(0f, openAngle, 0f));
        inDialogue = replay == null;
        speaker.text = "Roommate";
        subtitle.text = "Hey, just checking if you're up.";
        good.gameObject.SetActive(true);
        busy.gameObject.SetActive(true);
        skip.gameObject.SetActive(true);
        speaker.gameObject.SetActive(true);
        panel.SetActive(true);
        dialogueCanvas.SetActive(true);
        sequence.Record(BedroomAction.DialogueStarted, BehaviorSource.ScriptedSystem, voice.transform);
        Speak(greeting);
        if (replay == null)
        {
            var past = sequence.Anomalies.BeginDialogue();
            float elapsed = 0f;
            while (!answered && !skipped)
            {
                // Resume after EventSystem has dispatched this frame's player click.
                yield return null;
                if (!past.HasValue || answered || skipped || voice.isPlaying || !Application.isFocused ||
                    !sequence.Anomalies.DialogueReplayEnabled)
                    continue;
                var choice = past.Value;
                var button = choice.Action == BedroomAction.DialogueSkipped ? skip :
                    choice.Detail == "Yeah, I'm good." ? good : busy;
                if (!button.isActiveAndEnabled || !button.IsInteractable())
                    continue;
                elapsed += Time.deltaTime;
                if (elapsed < 1.5f)
                    continue;
                // A press on a reply button belongs to the player until its release.
                var pressed = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                if (Mouse.current != null && Mouse.current.leftButton.isPressed &&
                    (pressed == good.gameObject || pressed == busy.gameObject || pressed == skip.gameObject))
                    continue;
                if (choice.Action == BedroomAction.DialogueSkipped)
                    ApplySkip(BehaviorSource.HistoricalReplay);
                else
                    ApplyReply(choice.Detail, BehaviorSource.HistoricalReplay);
                sequence.Anomalies.FinishDialogue(false);
                past = null;
            }
            if (past.HasValue)
                sequence.Anomalies.FinishDialogue(true);
        }
        else
        {
            var reply = replay.Find(BedroomAction.DialogueReply);
            var skippedEvent = replay.Find(BedroomAction.DialogueSkipped);
            yield return new WaitForSeconds(Mathf.Clamp(greeting.length, 0.8f, 3f));
            if (IsReplyText(reply?.Detail))
                ApplyReply(reply.Value.Detail, BehaviorSource.HistoricalReplay);
            else
                ApplySkip(FinalReplay.Origin(skippedEvent.HasValue));
        }
        if (answered)
        {
            yield return null;
            while (voice.isPlaying)
                yield return null;
        }
        inDialogue = false;
        voice.Stop();
        dialogueCanvas.SetActive(false);
        panel.SetActive(false);
        sequence.Record(BedroomAction.DialogueEnded, BehaviorSource.ScriptedSystem, voice.transform);
        doorAudio.PlayOneShot(closeSound);
        yield return Turn(closed);
        sequence.Record(BedroomAction.DoorClosed, BehaviorSource.ScriptedSystem, pivot, closeSound.name);
    }

    private void Speak(AudioClip clip)
    {
        voice.clip = clip;
        voice.Play();
        sequence.Record(BedroomAction.VoicePlayed, BehaviorSource.ScriptedSystem, voice.transform, clip.name);
    }

    private void ReplyGood() => Reply("Yeah, I'm good.");
    private void ReplyBusy() => Reply("I'm a little busy.");

    private void Reply(string text)
    {
        if (!inDialogue || answered || skipped)
            return;
        ApplyReply(text, BehaviorSource.LiveInput);
    }

    private void ApplyReply(string text, BehaviorSource source)
    {
        //sequence.Clicks.Choice(source);
        answered = true;
        sequence.Record(BedroomAction.DialogueReply, source, voice.transform, text);
        good.gameObject.SetActive(false);
        busy.gameObject.SetActive(false);
        skip.gameObject.SetActive(false);
        speaker.gameObject.SetActive(false);
        voice.Stop();
        subtitle.text = "Alright, see you later.";
        Speak(goodbye);
    }

    private void Skip()
    {
        if (!inDialogue || answered || skipped)
            return;
        ApplySkip(BehaviorSource.LiveInput);
    }

    private void ApplySkip(BehaviorSource source)
    {
        sequence.Clicks.Choice(source);
        skipped = true;
        voice.Stop();
        sequence.Record(BedroomAction.DialogueSkipped, source, voice.transform);
    }

    private IEnumerator Turn(Quaternion target)
    {
        Quaternion start = pivot.localRotation;
        const float duration = 0.5f;
        for (float elapsed = 0f; elapsed < duration; elapsed += Time.deltaTime)
        {
            pivot.localRotation = Quaternion.Slerp(start, target, Mathf.SmoothStep(0f, 1f, elapsed / duration));
            yield return null;
        }
        pivot.localRotation = target;
    }
}
