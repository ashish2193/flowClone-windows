using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using FlowClone.Insertion;
using Brush = System.Windows.Media.Brush;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace FlowClone.UI;

public partial class FallbackWindow : Window
{
    private readonly TextInsertionService _insertion;

    public FallbackWindow(TextInsertionService insertion)
    {
        _insertion = insertion;
        InitializeComponent();
    }

    public void Present(string text, string reason)
    {
        TranscriptBox.Text = text;
        ReasonText.Text = reason + " The text is shown below so you can copy it manually.";
        StatusText.Text = string.Empty;

        if (!IsVisible)
        {
            Show();
        }

        Activate();
        TranscriptBox.Focus();
        TranscriptBox.CaretIndex = 0;
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Hide();
            e.Handled = true;
            return;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            try
            {
                DragMove();
            }
            catch
            {
                // Ignore drag interruption.
            }
        }
    }

    private async void OnCopyClick(object sender, RoutedEventArgs e)
    {
        CopyButton.IsEnabled = false;
        try
        {
            var copied = await _insertion.CopyToClipboardAsync(TranscriptBox.Text);
            StatusText.Text = copied ? "Copied to clipboard." : "The clipboard is busy. Try again.";
            StatusText.Foreground = (Brush)FindResource(copied ? "SuccessBrush" : "DangerBrush");
        }
        finally
        {
            CopyButton.IsEnabled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Hide();
}
