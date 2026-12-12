using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using FlowClone.Audio;
using FlowClone.Interop;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace FlowClone.UI;

public partial class OverlayWindow : Window
{
    private readonly DispatcherTimer _animationTimer;
    private readonly Rectangle[] _bars;
    private double _targetLevel;
    private double _displayLevel;
    private double _phase;
    private bool _reducedMotion;
    private nint _anchor;

    public OverlayWindow()
    {
        InitializeComponent();

        _bars = [Bar0, Bar1, Bar2, Bar3, Bar4];
        _reducedMotion = !SystemParameters.ClientAreaAnimation;

        _animationTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(50) };
        _animationTimer.Tick += (_, _) => AnimateBars();

        if (!_reducedMotion)
        {
            var animation = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(900))
            {
                RepeatBehavior = RepeatBehavior.Forever,
            };
            SpinnerRotate.BeginAnimation(RotateTransform.AngleProperty, animation);
        }
    }

    public event EventHandler? CancelClicked;

    public event EventHandler? RetryClicked;

    public event EventHandler? SettingsClicked;

    public event EventHandler? CloseClicked;

    public void ShowRecording(string microphoneName, nint anchor)
    {
        _anchor = anchor;
        MicText.Text = microphoneName;
        TimerText.Text = "0:00";
        SetPanel(RecordingPanel);
        _targetLevel = 0;
        _displayLevel = 0;
        _animationTimer.Start();
        Present();
    }

    public void SetMicrophone(string microphoneName) => MicText.Text = microphoneName;

    public void SetLevel(float level) => _targetLevel = AudioConversion.ToMeterLevel(level);

    public void SetElapsed(TimeSpan elapsed) =>
        TimerText.Text = $"{(int)elapsed.TotalMinutes}:{elapsed.Seconds:00}";

    public void ShowProcessing(nint anchor)
    {
        _anchor = anchor;
        _animationTimer.Stop();
        SetPanel(ProcessingPanel);
        Spinner.Visibility = _reducedMotion ? Visibility.Collapsed : Visibility.Visible;
        Present();
    }

    public void ShowSuccess(string text, nint anchor)
    {
        _anchor = anchor;
        _animationTimer.Stop();
        SetPanel(SuccessPanel);
        var preview = text.Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (preview.Length > 70)
        {
            preview = preview[..69] + "…";
        }

        SuccessPreview.Text = preview;
        Present();
    }

    public void ShowError(string message, bool canRetry, bool showSettings, nint anchor)
    {
        _anchor = anchor;
        _animationTimer.Stop();
        SetPanel(ErrorPanel);
        ErrorText.Text = message;
        RetryButton.Visibility = canRetry ? Visibility.Visible : Visibility.Collapsed;
        SettingsButton.Visibility = showSettings ? Visibility.Visible : Visibility.Collapsed;
        Present();
    }

    public void HideOverlay()
    {
        _animationTimer.Stop();
        Hide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var handle = new WindowInteropHelper(this).Handle;
        var styles = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE);
        var updated = (nint)((long)styles | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);
        NativeMethods.SetWindowLongPtr(handle, NativeMethods.GWL_EXSTYLE, updated);
    }

    private void Present()
    {
        if (!IsVisible)
        {
            Show();
        }

        UpdateLayout();
        PositionNearAnchor();

        var handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(
            handle,
            NativeMethods.HwndTopmost,
            0,
            0,
            0,
            0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);
    }

    private void PositionNearAnchor()
    {
        var screen = _anchor != nint.Zero
            ? System.Windows.Forms.Screen.FromHandle(_anchor)
            : System.Windows.Forms.Screen.PrimaryScreen;
        if (screen is null)
        {
            return;
        }

        var source = PresentationSource.FromVisual(this);
        var scale = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        var area = screen.WorkingArea;

        var left = (area.Left * scale) + ((area.Width * scale) - ActualWidth) / 2;
        var top = (area.Bottom * scale) - ActualHeight - (52 * scale);

        Left = left;
        Top = top;
    }

    private void AnimateBars()
    {
        _phase += 0.55;
        _displayLevel = Math.Max(_targetLevel, _displayLevel * 0.72);

        for (var index = 0; index < _bars.Length; index++)
        {
            var wave = 0.5 + (0.5 * Math.Sin(_phase + (index * 0.85)));
            var height = 4 + (_displayLevel * 20 * (0.55 + (0.45 * wave)));
            _bars[index].Height = Math.Clamp(height, 4, 22);
        }
    }

    private void SetPanel(UIElement panel)
    {
        RecordingPanel.Visibility = ReferenceEquals(panel, RecordingPanel) ? Visibility.Visible : Visibility.Collapsed;
        ProcessingPanel.Visibility = ReferenceEquals(panel, ProcessingPanel) ? Visibility.Visible : Visibility.Collapsed;
        SuccessPanel.Visibility = ReferenceEquals(panel, SuccessPanel) ? Visibility.Visible : Visibility.Collapsed;
        ErrorPanel.Visibility = ReferenceEquals(panel, ErrorPanel) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e) => CancelClicked?.Invoke(this, EventArgs.Empty);

    private void OnRetryClick(object sender, RoutedEventArgs e) => RetryClicked?.Invoke(this, EventArgs.Empty);

    private void OnSettingsClick(object sender, RoutedEventArgs e) => SettingsClicked?.Invoke(this, EventArgs.Empty);

    private void OnCloseClick(object sender, RoutedEventArgs e) => CloseClicked?.Invoke(this, EventArgs.Empty);
}
