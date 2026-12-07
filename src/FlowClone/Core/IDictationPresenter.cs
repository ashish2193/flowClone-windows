namespace FlowClone.Core;

/// <summary>UI surface used by the dictation controller (implemented by the overlay).</summary>
public interface IDictationPresenter
{
    void ShowRecording(string microphoneName);

    /// <summary>Updates the device name shown in the recording pill.</summary>
    void UpdateMicrophone(string microphoneName);

    void UpdateLevel(float level);

    void UpdateElapsed(TimeSpan elapsed);

    void ShowProcessing();

    void ShowSuccess(string text);

    void ShowError(string message, bool canRetry, bool showSettings);

    void Hide();

    void ShowFallback(string text, string reason);
}
