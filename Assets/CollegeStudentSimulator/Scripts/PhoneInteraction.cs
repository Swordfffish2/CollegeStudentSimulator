using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class PhoneInteraction : MonoBehaviour
{
    [SerializeField] private RectTransform phoneCanvas;
    [SerializeField] private AudioSource notification;
    [SerializeField] private GameObject options;
    [SerializeField] private GameObject replyBubble;
    [SerializeField] private TMP_Text replyText;
    [SerializeField] private Button yes, wait, no, ignore;

    private enum Reply { None, Yes, Wait, No, Ignore }
    private Reply choice;
    private bool accepting;
    private bool notified;
    private bool leftBed;
    internal Canvas InteractionCanvas => phoneCanvas.GetComponentInParent<Canvas>(true);
    public bool Viewed { get; private set; }
    public bool CanView => notified && !Viewed && !leftBed;
    public bool AllowsKnock => choice != Reply.No;
    private Vector3 homePosition;
    private Quaternion homeRotation;
    private CameraSequence sequence;

    private void Awake()
    {
        homePosition = transform.localPosition;
        homeRotation = transform.localRotation;
        yes.onClick.AddListener(ChooseYes);
        wait.onClick.AddListener(ChooseWait);
        no.onClick.AddListener(ChooseNo);
        ignore.onClick.AddListener(ChooseIgnore);
    }

    private void OnDestroy()
    {
        yes.onClick.RemoveListener(ChooseYes);
        wait.onClick.RemoveListener(ChooseWait);
        no.onClick.RemoveListener(ChooseNo);
        ignore.onClick.RemoveListener(ChooseIgnore);
    }

    public void ResetPhone()
    {
        notification.Stop();
        transform.SetLocalPositionAndRotation(homePosition, homeRotation);
        choice = Reply.None;
        Viewed = notified = accepting = leftBed = false;
        replyBubble.SetActive(false);
        options.SetActive(false);
        phoneCanvas.gameObject.SetActive(false);
    }

    public void Notify(CameraSequence owner)
    {
        if (notified)
            return;
        sequence = owner;
        notified = true;
        phoneCanvas.gameObject.SetActive(true);
        notification.Play();
        sequence.Record(BedroomAction.PhoneNotification, BehaviorSource.ScriptedSystem, transform, notification.clip.name);
    }

    public IEnumerator View(Camera viewer) => View(viewer, null);

    internal IEnumerator View(Camera viewer, FinalReplay replay)
    {
        if (!CanView)
            yield break;
        Viewed = true;
        sequence.Record(BedroomAction.PhoneOpened, replay == null ? BehaviorSource.LiveInput : BehaviorSource.HistoricalReplay, transform);
        // Align the authored canvas face and center, fitting both tall and narrow Game views.
        Quaternion turn = viewer.transform.rotation * Quaternion.Inverse(phoneCanvas.rotation);
        Quaternion rotation = turn * transform.rotation;
        Vector3 center = phoneCanvas.TransformPoint(phoneCanvas.rect.center);
        float height = phoneCanvas.rect.height * phoneCanvas.lossyScale.y;
        float width = phoneCanvas.rect.width * phoneCanvas.lossyScale.x;
        float halfFov = Mathf.Tan(viewer.fieldOfView * Mathf.Deg2Rad * 0.5f);
        float distance = Mathf.Max(height, width / viewer.aspect) / (1.52f * halfFov);
        Vector3 position = viewer.transform.position + viewer.transform.forward * distance - turn * (center - transform.position);
        Vector3 start = transform.position;
        Quaternion rest = transform.rotation;
        yield return Move(position, rotation);
        options.SetActive(true);
        if (replay == null)
        {
            accepting = true;
            bool showingPast = sequence.Anomalies.TryPhone(StoryStage.Stage1, out var previous);
            if (showingPast)
            {
                replyText.text = previous;
                replyBubble.SetActive(true);
            }
            float elapsed = 0f;
            while (accepting)
            {
                yield return null; // EventSystem processes a live click before this continuation.
                if (!accepting)
                    break;
                if (!Application.isFocused)
                    continue;
                elapsed += Time.deltaTime;
                if (showingPast && elapsed >= 0.9f)
                {
                    replyBubble.SetActive(false);
                    showingPast = false;
                }
                if (elapsed >= 1.35f &&
                    sequence.Anomalies.TryPhone(StoryStage.Stage2, out previous))
                    Apply(TextChoice(previous), previous, BehaviorSource.HistoricalReplay);
            }
        }
        else
        {
            yield return new WaitForSeconds(1.3f);
            var decision = replay.PhoneDecision;
            if (decision?.Action == BedroomAction.PhoneReply)
            {
                var selected = TextChoice(decision.Value.Detail);
                if (selected == Reply.None)
                    Apply(Reply.Ignore, "Ignore", BehaviorSource.ScriptedSystem);
                else
                    Apply(selected, decision.Value.Detail, BehaviorSource.HistoricalReplay);
            }
            else
                Apply(Reply.Ignore, "Ignore", FinalReplay.Origin(decision?.Action == BedroomAction.PhoneIgnored));
        }
        if (choice != Reply.Ignore)
            yield return new WaitForSeconds(0.8f);
        yield return Move(start, rest);
        sequence.Record(BedroomAction.PhoneClosed, BehaviorSource.ScriptedSystem, transform);
    }

    public void LeaveBed(BehaviorSource source = BehaviorSource.LiveInput)
    {
        if (CanView)
            sequence.Record(BedroomAction.PhoneNotViewed, source, transform);
        leftBed = true;
    }

    private IEnumerator Move(Vector3 end, Quaternion rotation)
    {
        Vector3 start = transform.position;
        Quaternion from = transform.rotation;
        const float duration = 0.35f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float blend = Mathf.SmoothStep(0f, 1f, t / duration);
            transform.SetPositionAndRotation(Vector3.Lerp(start, end, blend), Quaternion.Slerp(from, rotation, blend));
            yield return null;
        }
        transform.SetPositionAndRotation(end, rotation);
    }

    private static Reply TextChoice(string text) => text switch
    {
        "Yeah, sure." => Reply.Yes,
        "Give me a minute." => Reply.Wait,
        "Not right now." => Reply.No,
        _ => Reply.None
    };

    internal static bool IsReplyText(string text) => TextChoice(text) != Reply.None;

    private void ChooseYes() => Submit(Reply.Yes, "Yeah, sure.");
    private void ChooseWait() => Submit(Reply.Wait, "Give me a minute.");
    private void ChooseNo() => Submit(Reply.No, "Not right now.");
    private void ChooseIgnore() => Submit(Reply.Ignore, "Ignore");

    private void Submit(Reply reply, string text)
    {
        if (!accepting)
            return;
        Apply(reply, text, BehaviorSource.LiveInput);
    }

    private void Apply(Reply reply, string text, BehaviorSource source)
    {
        //sequence.Clicks.Choice(source);
        accepting = false;
        choice = reply;
        options.SetActive(false);
        replyBubble.SetActive(reply != Reply.Ignore);
        if (reply != Reply.Ignore)
        {
            replyText.text = text;
        }
        sequence.Record(reply == Reply.Ignore ? BedroomAction.PhoneIgnored : BedroomAction.PhoneReply,
            source, transform, text);
    }
}
