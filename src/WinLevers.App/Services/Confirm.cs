using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace WinLevers.App.Services;

/// <summary>The question asked before an action that changes something and is not a previewed batch.</summary>
/// <remarks>
/// Cancel is the default button, so Enter or a stray click does not start
/// it; the action's own name, not "OK", is on the other button, so the
/// question can be answered without reading it twice.
/// </remarks>
internal static class Confirm
{
    /// <summary>Asks, and says whether the action was chosen.</summary>
    public static async Task<bool> AskAsync(XamlRoot root, string title, string text, string action)
    {
        var dialog = new ContentDialog
        {
            Title = title,
            Content = new ScrollViewer
            {
                MaxHeight = 360,
                Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 },
            },
            PrimaryButtonText = action,
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        }.In(root);

        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }
}
