using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Only samples the live pointer. The marker is a non-interactive graphic.
internal sealed class DesktopCursorTrail
{
    private struct Sample
    {
        public float time;
        public Vector2 position;
    }

    private const float SampleInterval = 0.1f;
    private const float ReplayDuration = 8f;
    private readonly Queue<Sample> samples = new Queue<Sample>(84);
    private readonly Queue<Sample> presses = new Queue<Sample>(48);
    // Keep the raw press log intact; only accepted left clicks produce replay feedback.
    private readonly Queue<float> acceptedClicks = new(48);
    private float[] recordedClicks = System.Array.Empty<float>();
    private int nextClick;
    private float lastPressSinceWake = -1f;
    public event System.Action ReplayedClick;
    private Sample[] previousPresses = System.Array.Empty<Sample>();
    private int previousLoop;
    private float previousStartOffset;
    private readonly RectTransform screen;
    private readonly Camera eventCamera;
    private readonly Image marker;
    private Sample[] history = System.Array.Empty<Sample>();
    private float started;
    private float nextSample;
    private int index;
    private float previousRunOffset;
    private bool hasRecordedRun;
    public Image Marker => marker;
    public bool HasPreviousRun => hasRecordedRun;

    public DesktopCursorTrail(Canvas canvas)
    {
        screen = (RectTransform)canvas.transform;
        eventCamera = canvas.worldCamera;
        var visual = new GameObject("Recorded Cursor", typeof(RectTransform), typeof(Image), typeof(Outline));
        marker = visual.GetComponent<Image>();
        marker.raycastTarget = false;
        marker.rectTransform.SetParent(screen, false);
        marker.rectTransform.sizeDelta = new Vector2(18f, 18f);
        marker.rectTransform.localRotation = Quaternion.Euler(0, 0, 45);
        visual.GetComponent<Outline>().effectDistance = new Vector2(2, -2);
        marker.enabled = false;
    }

    public void Begin(float now)
    {
        samples.Clear();
        acceptedClicks.Clear();
        nextClick = 0;
        started = now;
        nextSample = now;
        index = 0;
        marker.enabled = false;
    }

    public void Tick(float now, bool replay, bool paused)
    {
        if (now >= nextSample)
        {
            Capture(now);
            nextSample = now + SampleInterval;
        }

        if (replay && !paused)
        {
            float elapsed = now - started;
            if (history.Length > 0)
                Draw(elapsed);
            float end = history.Length > 0 ? history[history.Length - 1].time : previousRunOffset;
            float tail = Mathf.Max(0f, end - ReplayDuration);
            float begin = history.Length > 0 ? Mathf.Max(tail, history[0].time) : tail;
            while (nextClick < recordedClicks.Length && recordedClicks[nextClick] <= begin + elapsed)
            {
                if (recordedClicks[nextClick] >= tail)
                    ReplayedClick?.Invoke();
                nextClick++;
            }
        }
    }

    public void Finish(float now, int loopId = 0, float wakeTime = 0f)
    {
        Capture(now);
        history = samples.ToArray();
        previousPresses = presses.ToArray();
        recordedClicks = acceptedClicks.ToArray();
        lastPressSinceWake = -1f;
        presses.Clear();
        previousLoop = loopId;
        previousStartOffset = started - wakeTime;
        // Finish is called only by an accepted live Run Project, never by the historical marker.
        previousRunOffset = now - started;
        hasRecordedRun = true;
        marker.enabled = false;
    }

    public bool TickConflict(float now, bool showTrail)
    {
        Tick(now, false, false);
        if (!hasRecordedRun)
            return false;

        float time = Mathf.Max(0f, previousRunOffset - ReplayDuration) + (now - started);
        if (showTrail && history.Length > 0 && time >= history[0].time &&
            time <= history[history.Length - 1].time + 0.12f)
            DrawAt(time);
        else
            marker.enabled = false;

        return time >= previousRunOffset;
    }

    internal Vector2[] SnapshotCurrentPointer()
    {
        // samples belongs to the just-completed desk visit; history belongs to an older Run.
        return System.Array.ConvertAll(samples.ToArray(), sample => sample.position);
    }

    public void Hide()
    {
        marker.enabled = false;
    }

    internal void AcceptLeftClick(float now, float wakeTime)
    {
        float press = lastPressSinceWake >= 0f ? wakeTime + lastPressSinceWake : now;
        if (acceptedClicks.Count == 48)
            acceptedClicks.Dequeue();
        acceptedClicks.Enqueue(Mathf.Max(0f, press - started));
        lastPressSinceWake = -1f;
    }

    public void RecordPress(float secondsSinceWake, Vector2 pointer)
    {
        if (!TryNormalize(pointer, out Vector2 position))
            return;
        lastPressSinceWake = secondsSinceWake;
        if (presses.Count == 48)
            presses.Dequeue();
        presses.Enqueue(new Sample { time = secondsSinceWake, position = position });
    }

    public string DescribePreviousInput()
    {
        if (!hasRecordedRun)
            return "No historical input available.";
        var text = new StringBuilder($"Loop {previousLoop}   /   LiveInput\nSeconds since waking   /   Canvas coordinates (0–1)\n");
        if (history.Length == 0 && previousPresses.Length == 0)
            return text.Append("No pointer samples or presses captured.").ToString();
        int move = 0, press = 0;
        while (move < history.Length || press < previousPresses.Length)
        {
            bool isPress = press < previousPresses.Length && (move == history.Length ||
                previousPresses[press].time <= previousStartOffset + history[move].time);
            Sample sample = isPress ? previousPresses[press++] : history[move++];
            float seconds = isPress ? sample.time : sample.time + previousStartOffset;
            text.AppendFormat("\n{0,6:0.00}s   {1}   ({2:0.000}, {3:0.000})", seconds,
                isPress ? "Left press" : "Position", sample.position.x, sample.position.y);
        }
        return text.ToString();
    }

    private bool TryNormalize(Vector2 pointer, out Vector2 position)
    {
        position = Vector2.zero;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(screen, pointer, eventCamera, out Vector2 local)
            || !screen.rect.Contains(local))
            return false;
        position = Rect.PointToNormalized(screen.rect, local);
        return true;
    }

    private void Capture(float now)
    {
#if ENABLE_INPUT_SYSTEM
        if (Mouse.current == null)
            return;
        Vector2 pointer = Mouse.current.position.ReadValue();
#else
        Vector2 pointer = Input.mousePosition;
#endif
        if (!TryNormalize(pointer, out Vector2 position))
            return;

        // Keep one extra interpolation sample on either side of an eight-second tail.
        while (samples.Count >= 84)
            samples.Dequeue();
        samples.Enqueue(new Sample { time = now - started, position = position });
    }

    private void Draw(float elapsed)
    {
        float end = history[history.Length - 1].time;
        float begin = Mathf.Max(history[0].time, end - ReplayDuration);
        float time = Mathf.Min(begin + elapsed, end);
        DrawAt(time);
    }

    private void DrawAt(float time)
    {
        while (index + 1 < history.Length && history[index + 1].time <= time)
            index++;

        Sample current = history[index];
        Vector2 position = current.position;
        bool visible = true;
        if (index + 1 < history.Length)
        {
            Sample next = history[index + 1];
            if (next.time - current.time <= 0.3f)
                position = Vector2.Lerp(position, next.position, Mathf.InverseLerp(current.time, next.time, time));
            else
                visible = time - current.time < 0.12f;
        }
        marker.rectTransform.anchorMin = marker.rectTransform.anchorMax = position;
        marker.rectTransform.anchoredPosition = Vector2.zero;
        marker.enabled = visible;
    }
}
