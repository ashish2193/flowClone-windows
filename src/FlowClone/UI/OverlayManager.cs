using FlowClone.Core;
using FlowClone.Insertion;

namespace FlowClone.UI;

public sealed class OverlayManager : IDictationPresenter, IDisposable
{
    private readonly TextInsertionService _insertion;
    private OverlayWindow? _overlay;
    private FallbackWindow? _fallback;
    private nint _anchor;

    public OverlayManager(TextInsertionService insertion)
    {
        _insertion = insertion;
    }

    /// <summary>Parses the overlay XAML at startup so the first dictation is not delayed.</summary>
    public void Preload()
    {
        EnsureOverlay();
    }

    public event Action? CancelRequested;

    public event Action? RetryRequested;

    public event Action? SettingsRequested;

    public event Action? DismissRequested;

    public void ShowRecording(string microphoneName)
    {
        EnsureOverlay();
        _fallback?.Hide();
        _anchor = FlowClone.Insertion.ForegroundTarget.Capture()?.WindowHandle ?? _anchor;
        _overlay!.ShowRecording(microphoneName, _anchor);
    }

    public void UpdateMicrophone(string microphoneName) => _overlay?.SetMicrophone(microphoneName);

    public void UpdateLevel(float level) => _overlay?.SetLevel(level);

    public void UpdateElapsed(TimeSpan elapsed) => _overlay?.SetElapsed(elapsed);

    public void ShowProcessing()
    {
        EnsureOverlay();
        _overlay!.ShowProcessing(CurrentAnchor());
    }

    public void ShowSuccess(string text)
    {
        EnsureOverlay();
        _overlay!.ShowSuccess(text, CurrentAnchor());
    }

    public void ShowError(string message, bool canRetry, bool showSettings)
    {
        EnsureOverlay();
        _overlay!.ShowError(message, canRetry, showSettings, CurrentAnchor());
    }

    public void Hide() => _overlay?.HideOverlay();

    public void ShowFallback(string text, string reason)
    {
        _overlay?.HideOverlay();
        _fallback ??= new FallbackWindow(_insertion);
        _fallback.Present(text, reason);
    }

    private nint CurrentAnchor()
    {
        if (_anchor != nint.Zero)
        {
            return _anchor;
        }

        _anchor = FlowClone.Insertion.ForegroundTarget.Capture()?.WindowHandle ?? nint.Zero;
        return _anchor;
    }

    private void EnsureOverlay()
    {
        if (_overlay is not null)
        {
            return;
        }

        _overlay = new OverlayWindow();
        _overlay.CancelClicked += (_, _) => CancelRequested?.Invoke();
        _overlay.RetryClicked += (_, _) => RetryRequested?.Invoke();
        _overlay.SettingsClicked += (_, _) => SettingsRequested?.Invoke();
        _overlay.CloseClicked += (_, _) => DismissRequested?.Invoke();
    }

    public void Dispose()
    {
        _overlay?.Close();
        _fallback?.Close();
    }
}
