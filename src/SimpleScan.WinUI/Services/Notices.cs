using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace SimpleScan.WinUI.Services;

/// <summary>
/// One place that raises a notice, so a page can report something without holding a reference to
/// the window. The window shows it in its own InfoBar.
/// </summary>
public static class Notices
{
    public static event Action<string, InfoBarSeverity>? Raised;

    public static void Show(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
        => Raised?.Invoke(message, severity);

    public static void Success(string message) => Show(message, InfoBarSeverity.Success);

    public static void Warning(string message) => Show(message, InfoBarSeverity.Warning);

    public static void Error(string message) => Show(message, InfoBarSeverity.Error);
}

/// <summary>
/// Message and confirmation dialogs. A ContentDialog cannot open while another one is open, so the
/// guard lives here instead of in every caller.
/// </summary>
public static class DialogHost
{
    private static bool _open;

    public static async Task ShowAsync(XamlRoot? root, string title, string message, string closeText)
    {
        if (root == null || _open) return;
        _open = true;
        try
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    FlowDirection = Loc.Direction
                },
                CloseButtonText = closeText,
                DefaultButton = ContentDialogButton.Close,
                FlowDirection = Loc.Direction,
                XamlRoot = root
            };

            await dialog.ShowAsync();
        }
        finally
        {
            _open = false;
        }
    }

    public static async Task<bool> ConfirmAsync(XamlRoot? root, string title, string message, string primaryText, string closeText)
    {
        if (root == null || _open) return false;
        _open = true;
        try
        {
            var dialog = new ContentDialog
            {
                Title = title,
                Content = new TextBlock
                {
                    Text = message,
                    TextWrapping = TextWrapping.Wrap,
                    FlowDirection = Loc.Direction
                },
                PrimaryButtonText = primaryText,
                CloseButtonText = closeText,
                DefaultButton = ContentDialogButton.Close,
                FlowDirection = Loc.Direction,
                XamlRoot = root
            };

            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        finally
        {
            _open = false;
        }
    }
}
