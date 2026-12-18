using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Screen-space presentation only. The monitor canvas keeps its own event camera and input.
internal sealed class BedroomOverlay
{
    private readonly GameObject root;
    private readonly Image blackout;
    private readonly Image aimPoint;
    private readonly TextMeshProUGUI hint;

    public BedroomOverlay()
    {
        root = new GameObject("Bedroom Overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Canvas canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        aimPoint = AddGraphic<Image>("Aim Point");
        aimPoint.rectTransform.sizeDelta = new Vector2(4f, 4f);
        aimPoint.color = new Color(1f, 1f, 1f, 0.85f);
        var outline = aimPoint.gameObject.AddComponent<Outline>();
        outline.effectDistance = new Vector2(1f, -1f);

        hint = AddGraphic<TextMeshProUGUI>("Room Action");
        RectTransform rect = hint.rectTransform;
        rect.anchorMin = new Vector2(0.05f, 0.06f);
        rect.anchorMax = new Vector2(0.95f, 0.06f);
        rect.sizeDelta = new Vector2(0f, 56f);
        rect.anchoredPosition = Vector2.zero;
        hint.fontSize = 23f;
        hint.alignment = TextAlignmentOptions.Center;
        hint.outlineWidth = 0.18f;
        hint.outlineColor = new Color32(37, 41, 46, 255);
        HideAction();

        blackout = AddGraphic<Image>("Wake Fade");
        blackout.rectTransform.anchorMin = Vector2.zero;
        blackout.rectTransform.anchorMax = Vector2.one;
        blackout.rectTransform.offsetMin = Vector2.zero;
        blackout.rectTransform.offsetMax = Vector2.zero;
        SetBlack(1f);
    }

    private T AddGraphic<T>(string name) where T : Graphic
    {
        var obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(root.transform, false);
        T graphic = obj.AddComponent<T>();
        graphic.raycastTarget = false;
        return graphic;
    }

    public void ShowAction(string text, bool showAimPoint)
    {
        if (hint.text != text)
            hint.text = text;
        hint.enabled = true;
        aimPoint.enabled = showAimPoint;
    }

    public void HideAction()
    {
        hint.enabled = false;
        aimPoint.enabled = false;
    }

    public void SetBlack(float opacity)
    {
        blackout.color = new Color(0f, 0f, 0f, opacity);
        blackout.enabled = opacity > 0f;
    }

    public void Dispose()
    {
        Object.Destroy(root);
    }
}
