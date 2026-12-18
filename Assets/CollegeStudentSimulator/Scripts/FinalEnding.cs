using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class FinalEnding : MonoBehaviour
{
    private readonly EndingWebcam webcam = new();
    private Canvas startup;
    private CanvasGroup startupInput;
    private RectTransform overlay, backdrop, videoFrame;
    private RawImage video;
    private Sprite arrow;
    private bool presenting, exiting;
    internal void Initialize(Canvas startupCanvas, Sprite recordedArrow)
    {
        startup = startupCanvas;
        arrow = recordedArrow;
        startupInput = startup.gameObject.AddComponent<CanvasGroup>();
        startupInput.interactable = startupInput.blocksRaycasts = true;

        overlay = Rect("Ending Overlay", null);
        var canvas = overlay.gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 180;
        var scaler = overlay.gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(960, 540);
        scaler.matchWidthOrHeight = 0.5f;
        overlay.gameObject.AddComponent<GraphicRaycaster>();

        overlay.gameObject.SetActive(false);
    }

    internal IEnumerator ShowEnding(Vector2[] recordedPointer)
    {
        webcam.Consent(true);
        yield return webcam.Connect();
        overlay.gameObject.SetActive(true);
        backdrop = Background();
        videoFrame = Rect("Live frame", backdrop);
        Stretch(videoFrame);
        var rect = Rect("Live camera", videoFrame);
        video = rect.gameObject.AddComponent<RawImage>();
        video.raycastTarget = false;
        presenting = webcam.Present(video, videoFrame);
        if (!presenting)
            ShowUnavailable();
        yield return new WaitForSecondsRealtime(1.8f);

        var run = Surface(backdrop, "Run Project", new Vector2(-110, -120));
        var exit = ButtonAt(backdrop, "Exit", 110, -120, Exit);
        // Both controls stay within the viewport when resizing, including portrait windows.
        Bottom(run.rectTransform);
        Bottom(exit.GetComponent<RectTransform>());
        ClearSelection();
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        StartCoroutine(RecordedCursor(run, recordedPointer));
    }

    private void Update()
    {
        if (presenting && !webcam.Present(video, videoFrame))
            ShowUnavailable();
    }

    private void ShowUnavailable()
    {
        presenting = false;
        video.texture = null;
        video.enabled = false;
        webcam.Release();
        Label(backdrop, "External input unavailable.", Vector2.zero, new Vector2(420, 70), 22);
    }

    private IEnumerator RecordedCursor(Image run, Vector2[] samples)
    {
        var cursor = Rect("Historical cursor", backdrop);
        cursor.pivot = new Vector2(0.08f, 0.96f);
        cursor.sizeDelta = new Vector2(20, 26);
        var image = cursor.gameObject.AddComponent<Image>();
        image.sprite = arrow;
        image.raycastTarget = false;
        var normal = run.color;
        while (true)
        {
            const float duration = 1.5f;
            // Follow the last real desk trajectory, then aim the presentation at Run.
            for (float t = 0; t < duration; t += Time.unscaledDeltaTime)
            {
                var progress = t / duration;
                var position = new Vector2(0.72f, 0.66f);
                if (samples.Length > 0)
                {
                    float index = progress * (samples.Length - 1);
                    int left = Mathf.FloorToInt(index);
                    position = Vector2.Lerp(samples[left], samples[Mathf.Min(left + 1, samples.Length - 1)], index - left);
                }
                Vector2 target = backdrop.InverseTransformPoint(run.rectTransform.position);
                cursor.anchoredPosition = Vector2.Lerp(UnityEngine.Rect.NormalizedToPoint(backdrop.rect, position), target,
                    Mathf.SmoothStep(0, 1, progress));
                yield return null;
            }
            cursor.position = run.rectTransform.position;
            run.color = Color.gray;
            yield return new WaitForSecondsRealtime(0.16f);
            run.color = normal;
            yield return new WaitForSecondsRealtime(1.1f);
        }
    }

    private void Exit()
    {
        if (exiting)
            return;
        exiting = true;
        presenting = false;
        video.texture = null;
        webcam.Release();
        StopAllCoroutines();
        StartCoroutine(ExitSequence());
    }

    private IEnumerator ExitSequence()
    {
        ClearSelection();
        Cursor.visible = false;
        backdrop.gameObject.SetActive(false);
        startupInput.interactable = startupInput.blocksRaycasts = false;
        startup.gameObject.SetActive(true);
        yield return new WaitForSecondsRealtime(0.9f);
        Background();
        yield return new WaitForSecondsRealtime(0.45f);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnDisable() { presenting = false; webcam.Release(); }
    private void OnApplicationQuit() => webcam.Release();
    private void OnDestroy()
    {
        webcam.Release();
        if (overlay)
            Destroy(overlay.gameObject);
    }

    private RectTransform Background()
    {
        var root = Rect("Screen", overlay);
        Stretch(root);
        var image = root.gameObject.AddComponent<Image>();
        image.color = new Color(0.012f, 0.016f, 0.021f);
        return root;
    }

    private static void ClearSelection()
    {
        if (EventSystem.current)
            EventSystem.current.SetSelectedGameObject(null);
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Bottom(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 55f);
    }

    private static TMP_Text Label(Transform parent, string text, Vector2 position, Vector2 size, int font)
    {
        var rect = Rect(text, parent);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.text = text;
        label.fontSize = font;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        return label;
    }

    private static Image Surface(Transform parent, string text, Vector2 position)
    {
        var rect = Rect(text, parent);
        rect.sizeDelta = new Vector2(192f, 50f);
        rect.anchoredPosition = position;
        var image = rect.gameObject.AddComponent<Image>();
        image.color = new Color(0.18f, 0.22f, 0.26f);
        image.raycastTarget = false;
        Label(rect, text, Vector2.zero, rect.sizeDelta, 20);
        return image;
    }

    private static Button ButtonAt(Transform parent, string text, float x, float y, UnityEngine.Events.UnityAction action)
    {
        var image = Surface(parent, text, new Vector2(x, y));
        image.raycastTarget = true;
        var button = image.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);
        return button;
    }
}
