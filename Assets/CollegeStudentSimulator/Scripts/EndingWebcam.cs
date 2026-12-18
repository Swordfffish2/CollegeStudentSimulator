using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

internal sealed class EndingWebcam
{
    private WebCamTexture device;
    private bool front;
    private bool allowed;
    private float lastFrame;

#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
    // AVFoundation statuses: undetermined, restricted, denied, authorized.
    [System.Runtime.InteropServices.DllImport("CSSCameraPermission")]
    private static extern int CSSCameraAuthorization();
    [System.Runtime.InteropServices.DllImport("CSSCameraPermission")]
    private static extern void CSSRequestCameraAuthorization();
#else
    private AsyncOperation permissionRequest;
#endif

    internal void Consent(bool consent)
    {
        allowed = consent;
        if (!allowed)
            return;
        try
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            CSSRequestCameraAuthorization();
#else
            permissionRequest = Application.RequestUserAuthorization(UserAuthorization.WebCam);
#endif
        }
        catch (Exception) { allowed = false; }
    }

    private int Permission()
    {
        try
        {
#if UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX
            return CSSCameraAuthorization();
#else
            return permissionRequest != null && !permissionRequest.isDone ? 0 :
                Application.HasUserAuthorization(UserAuthorization.WebCam) ? 3 : 2;
#endif
        }
        catch (Exception) { return 2; }
    }

    internal IEnumerator Connect()
    {
        if (!allowed)
            yield break;
        float deadline = Time.realtimeSinceStartup + 8f;
        while (Permission() == 0 && Time.realtimeSinceStartup < deadline)
            yield return null;
        if (Permission() != 3 || !StartDevice())
            yield break;

        deadline = Time.realtimeSinceStartup + 6f;
        while (Time.realtimeSinceStartup < deadline)
        {
            if (NewFrame())
            {
                lastFrame = Time.realtimeSinceStartup;
                yield break;
            }
            yield return null;
        }
        Release();
    }

    private bool StartDevice()
    {
        try
        {
            var cameras = WebCamTexture.devices;
            if (cameras.Length == 0)
                return false;
            int index = Array.FindIndex(cameras, d => d.isFrontFacing);
            if (index < 0)
                index = 0;
            front = cameras[index].isFrontFacing;
            device = new WebCamTexture(cameras[index].name, 1280, 720, 30);
            device.Play();
            return true;
        }
        catch (Exception) { Release(); return false; }
    }

    private bool NewFrame()
    {
        try { return device && device.didUpdateThisFrame && device.width > 16 && device.height > 16; }
        catch (Exception) { return false; }
    }

    internal bool Present(RawImage screen, RectTransform frame)
    {
        if (!device)
            return false;
        try
        {
            if (NewFrame())
                lastFrame = Time.realtimeSinceStartup;
            if (!device.isPlaying || Time.realtimeSinceStartup - lastFrame > 4f)
                return false;
            int angle = device.videoRotationAngle;
            bool turn = angle % 180 != 0;
            var size = frame.rect.size;
            float scale = Mathf.Max(size.x / (turn ? device.height : device.width),
                size.y / (turn ? device.width : device.height));
            screen.rectTransform.sizeDelta = new Vector2(device.width, device.height) * scale;
            screen.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -angle);
            frame.localScale = new Vector3(front ? -1f : 1f, 1f, 1f);
            screen.uvRect = device.videoVerticallyMirrored ? new Rect(0, 1, 1, -1) : new Rect(0, 0, 1, 1);
            screen.texture = device;
            return true;
        }
        catch (Exception) { return false; }
    }

    internal void Release()
    {
        var active = device;
        device = null;
        if (!active)
            return;
        try { active.Stop(); }
        catch (Exception) { /* Device may already have disconnected. */ }
        finally { UnityEngine.Object.Destroy(active); }
    }
}
