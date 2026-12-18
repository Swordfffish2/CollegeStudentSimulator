using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Room/semantic callbacks own feedback. Sampling the raw pointer never emits sound.
internal sealed class MouseClickAudio
{
    private readonly AudioSource source;
    private readonly AudioClip clip;

    internal MouseClickAudio(GameObject host, AudioClip clip)
    {
        this.clip = clip;
        source = host.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.volume = 0.35f;
    }

    internal void Play()
    {
        if (clip)
            source.PlayOneShot(clip);
    }

    internal bool LiveButton()
    {
        if (Mouse.current == null || !Mouse.current.leftButton.wasReleasedThisFrame)
            return false;
        Play();
        return true;
    }

    internal void Choice(BehaviorSource source)
    {
        if (source == BehaviorSource.LiveInput)
            LiveButton();
        else
            Play();
    }

    internal void BindEnding()
    {
        // The authored Run is a non-interactive graphic. Its pressed edge is the actual visual click.
        var screen = GameObject.Find("Ending Overlay/Screen");
        var run = screen ? screen.transform.Find("Run Project")?.GetComponent<Image>() : null;
        var exit = screen ? screen.transform.Find("Exit")?.GetComponent<Button>() : null;
        if (!run || !exit)
        {
            Debug.LogWarning("Ending click audio could not find Run Project and Exit.");
            return;
        }
        bool pressed = false;
        run.RegisterDirtyVerticesCallback(() => {
            bool next = run.color == Color.gray;
            if (next && !pressed)
                Play();
            pressed = next;
        });
        exit.onClick.AddListener(() => LiveButton());
    }
}
